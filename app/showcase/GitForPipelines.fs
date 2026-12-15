module Fuaran.Showcase.GitForPipelines

// ============================================================================
//  Git for Pipelines — lift a `Transform list` into a typed `PipelineTree`,
//  edit it through structural `SkeletonOp`s (`UpdateNode`, `insertAfter`,
//  `ReorderChildren`, `RemoveNode`, atomic `Batch` / `applyScript`), refuse
//  broken column reads before evaluation via the static schema walk
//  (`PipelineEditRefusal.UnknownColumn`), derive structural diffs between
//  branches (`PipelineTree.derive`), inspect read/write footprints
//  (`PipelineTree.footprint`), and replay the whole history from empty over a
//  SHA-256 hash-chained `OpStream` (`PipelineTree.streamWitness`).
// ============================================================================

open System
open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── inline dataset & closed schema context ──────────────────────────────────

/// Twelve deterministic orders inline in the module: order id, region, product,
/// units ordered, unit price, and discount fraction. Zero network egress.
let orderRows: (string * string * string * int * float * float) list =
  [ "S-101", "North", "Tea", 24, 3.50, 0.00
    "S-102", "North", "Coffee", 12, 4.25, 0.10
    "S-103", "North", "Cocoa", 6, 5.00, 0.00
    "S-104", "South", "Tea", 18, 3.50, 0.05
    "S-105", "South", "Coffee", 30, 4.25, 0.10
    "S-106", "South", "Cocoa", 8, 5.00, 0.00
    "S-107", "East", "Tea", 40, 3.50, 0.15
    "S-108", "East", "Coffee", 22, 4.25, 0.05
    "S-109", "East", "Cocoa", 15, 5.00, 0.10
    "S-110", "West", "Tea", 9, 3.50, 0.00
    "S-111", "West", "Coffee", 16, 4.25, 0.00
    "S-112", "West", "Cocoa", 20, 5.00, 0.10 ]

let orders: Fuaran.Core.Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "order" StringType
        Field.create "region" StringType
        Field.create "product" StringType
        Field.create "units" IntType
        Field.create "price" FloatType
        Field.create "discount" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "order" [ for o, _, _, _, _, _ in orderRows -> o ]
        col Fuaran.Core.Column.ofStrs "region" [ for _, r, _, _, _, _ in orderRows -> r ]
        col Fuaran.Core.Column.ofStrs "product" [ for _, _, p, _, _, _ in orderRows -> p ]
        col Fuaran.Core.Column.ofInts "units" [ for _, _, _, u, _, _ in orderRows -> u ]
        col Fuaran.Core.Column.ofFloats "price" [ for _, _, _, _, pr, _ in orderRows -> pr ]
        col Fuaran.Core.Column.ofFloats "discount" [ for _, _, _, _, _, d in orderRows -> d ] ] }

/// Closed static schema context checked by every `PipelineTree.apply` edit.
let context: PipelineContext = PipelineContext.ofSchema orders.Schema

// ─── base multi-step pipeline (Filter -> Derive -> GroupBy -> Sort) ──────────

let baseMinUnits: int = 10

let unitsFilterStep (minUnits: int) : Transform =
  Filter(Binary(Ge, Col "units", Lit(Cell.Int minUnits)))

let netRevenueDeriveStep: Transform =
  Derive(
    "net_revenue",
    Binary(
      Mul,
      Binary(Mul, Cast(FloatType, Col "units"), Col "price"),
      Binary(Sub, Lit(Cell.Float 1.0), Col "discount")
    )
  )

let regionGroupByStep: Transform =
  GroupBy(
    [ "region" ],
    [ { Name = "total_net"
        Fn = AggFn.Sum
        Of = "net_revenue"
        Weight = None }
      { Name = "order_count"
        Fn = AggFn.Count
        Of = "order"
        Weight = None } ]
  )

let sortTotalNetDescStep: Transform = Sort [ Slot.Lit "total_net", Desc ]

let basePipeline: Transform list =
  [ unitsFilterStep baseMinUnits
    netRevenueDeriveStep
    regionGroupByStep
    sortTotalNetDescStep ]

let baseTree: PipelineNode = PipelineTree.lift basePipeline

let witness: StreamWitness<PipelineOp, PipelineNode, PipelineEditRefusal> =
  PipelineTree.streamWitness context

let stream: Stream<PipelineOp, PipelineNode, PipelineEditRefusal> =
  OpStream.canonical OpStream.sha256Hash witness

let visitorActor: Actor = Actor.Human "visitor"

// ─── formatting helpers ──────────────────────────────────────────────────────

let shortHex (s: string) : string =
  if s.Length > 16 then s.Substring(0, 16) + "…" else s

let private formatBinOp (op: BinOp) : string =
  match op with
  | Add -> "+"
  | Sub -> "-"
  | Mul -> "*"
  | Div -> "/"
  | Mod -> "%"
  | Eq -> "="
  | Ne -> "!="
  | Lt -> "<"
  | Le -> "<="
  | Gt -> ">"
  | Ge -> ">="
  | And -> "AND"
  | Or -> "OR"
  | Contains -> "contains"
  | StartsWith -> "startsWith"
  | EndsWith -> "endsWith"

let rec formatExpr (e: ColExpr) : string =
  match e with
  | Col name -> name
  | Lit c -> DataFrame.cellString c
  | Param p -> "$" + p
  | Cast(ty, inner) -> sprintf "%s(%s)" (ColumnType.tag ty) (formatExpr inner)
  | Binary(op, a, b) -> sprintf "(%s %s %s)" (formatExpr a) (formatBinOp op) (formatExpr b)
  | Not inner -> sprintf "not(%s)" (formatExpr inner)
  | IsNull inner -> sprintf "isNull(%s)" (formatExpr inner)
  | _ -> sprintf "%A" e

let formatTransform (t: Transform) : string =
  match t with
  | Filter p -> sprintf "Filter: %s" (formatExpr p)
  | Derive(name, e) -> sprintf "Derive %s = %s" name (formatExpr e)
  | GroupBy(keys, aggs) ->
    let ks = String.concat ", " keys

    let ag =
      aggs
      |> List.map (fun a -> sprintf "%s = %A(%s)" a.Name a.Fn a.Of)
      |> String.concat ", "

    sprintf "GroupBy [%s] -> [%s]" ks ag
  | Sort keys ->
    let ks =
      keys
      |> List.map (fun (slot, dir) ->
        let col =
          match slot with
          | Slot.Lit c -> c
          | Slot.Param p -> "$" + p

        let d = if dir = Desc then "DESC" else "ASC"
        col + " " + d)
      |> String.concat ", "

    sprintf "Sort [%s]" ks
  | Limit(n, off) ->
    let show s =
      match s with
      | Slot.Lit v -> string v
      | Slot.Param p -> "$" + p

    sprintf "Limit %s (offset %s)" (show n) (show off)
  | Project pairs ->
    pairs
    |> List.map (fun (src, dst) -> if src = dst then src else src + " as " + dst)
    |> String.concat ", "
    |> sprintf "Project [%s]"
  | Distinct -> "Distinct"
  | other -> Canonical.write Rendering.CrossHost (DataFrameCodec.encodeTransform other)

let rec formatOp (op: PipelineOp) : string =
  match op with
  | InsertChild(parent, node) ->
    match node.Content with
    | PipelineNodeContent.Step t -> sprintf "InsertChild(%s, %s: %s)" parent node.Id (formatTransform t)
    | PipelineNodeContent.Pipeline -> sprintf "InsertChild(%s, pipeline %s)" parent node.Id
  | RemoveNode target -> sprintf "RemoveNode(%s)" target
  | MoveNode(target, newParent) -> sprintf "MoveNode(%s -> %s)" target newParent
  | ReorderChildren(parent, order) -> sprintf "ReorderChildren(%s, [%s])" parent (String.concat ", " order)
  | UpdateNode node ->
    match node.Content with
    | PipelineNodeContent.Step t -> sprintf "UpdateNode(%s: %s)" node.Id (formatTransform t)
    | PipelineNodeContent.Pipeline -> sprintf "UpdateNode(pipeline %s)" node.Id
  | Batch ops -> ops |> List.map formatOp |> String.concat "; " |> sprintf "Batch [%s]"

let formatRefusal (r: PipelineEditRefusal) : string =
  match r with
  | PipelineEditRefusal.UnknownColumn(stepId, col, available) ->
    sprintf "UnknownColumn(step=%s, column=%s, available=[%s])" stepId col (String.concat ", " available)
  | PipelineEditRefusal.IllShaped(nodeId, reason) -> sprintf "IllShaped(node=%s, reason=%s)" nodeId reason
  | PipelineEditRefusal.Rejected rej -> sprintf "Rejected(%s)" (Rejection.code rej)

let private formatCell (c: Cell) : string =
  match c with
  | Cell.Float f -> sprintf "%.3f" f
  | _ -> DataFrame.cellString c

// ─── pipeline session & pure structural edits ────────────────────────────────

type PipelineSession =
  { BaseTree: PipelineNode
    Tree: PipelineNode
    Records: OpRecord<PipelineOp> list
    SeedCount: int
    Cursor: int
    LastRefusal: PipelineEditRefusal option
    LastActionNote: string option }

let initialSession () : PipelineSession =
  match OpStream.appendMany stream visitorActor (PipelineTree.script baseTree) PipelineTree.empty OpStream.empty with
  | Ok(tree, recs) ->
    let n = recs.Length

    { BaseTree = baseTree
      Tree = tree
      Records = recs
      SeedCount = n
      Cursor = n
      LastRefusal = None
      LastActionNote = Some "Lifted 4-step pipeline (Filter -> Derive -> GroupBy -> Sort) onto SHA-256 OpStream." }
  | Error(_, refusal) ->
    { BaseTree = baseTree
      Tree = PipelineTree.empty
      Records = OpStream.empty
      SeedCount = 0
      Cursor = 0
      LastRefusal = Some refusal
      LastActionNote = Some "Seed failed." }

let viewedRecords (s: PipelineSession) : OpRecord<PipelineOp> list = s.Records |> List.truncate s.Cursor

let viewedTree (s: PipelineSession) : PipelineNode =
  if s.Cursor >= s.Records.Length then
    s.Tree
  else
    match OpStream.replay witness PipelineTree.empty (viewedRecords s) with
    | Ok tree -> tree
    | Error _ -> PipelineTree.empty

let seekCursor (pos: int) (s: PipelineSession) : PipelineSession =
  let clamped = Math.Max(0, Math.Min(s.Records.Length, pos))
  { s with Cursor = clamped }

let stepBack (s: PipelineSession) : PipelineSession = seekCursor (s.Cursor - 1) s
let stepForward (s: PipelineSession) : PipelineSession = seekCursor (s.Cursor + 1) s
let jumpToBase (s: PipelineSession) : PipelineSession = seekCursor s.SeedCount s
let jumpToTip (s: PipelineSession) : PipelineSession = seekCursor s.Records.Length s

/// Apply one structural `PipelineOp` onto the live tip through `OpStream.append`
/// (which runs `PipelineTree.apply context`). Refusals leave the tree and stream untouched.
let appendOp (note: string) (op: PipelineOp) (s: PipelineSession) : PipelineSession =
  match OpStream.append stream visitorActor op s.Tree s.Records with
  | Ok(tree', recs') ->
    { s with
        Tree = tree'
        Records = recs'
        Cursor = recs'.Length
        LastRefusal = None
        LastActionNote = Some note }
  | Error refusal ->
    { s with
        LastRefusal = Some refusal
        LastActionNote = Some note }

/// Apply an op script atomically (`PipelineTree.applyScript`) and record it as one `Batch`
/// on the hash-chained op stream.
let appendScript (note: string) (ops: PipelineOp list) (s: PipelineSession) : PipelineSession =
  match PipelineTree.applyScript context ops s.Tree with
  | Error refusal ->
    { s with
        LastRefusal = Some refusal
        LastActionNote = Some note }
  | Ok _ -> appendOp note (Batch ops) s

let private tryUnitsFilterNode (tree: PipelineNode) : (PipelineNode * int) option =
  tree.Children
  |> List.tryPick (fun n ->
    match n.Content with
    | PipelineNodeContent.Step(Filter(Binary(Ge, Col "units", Lit(Cell.Int threshold)))) -> Some(n, threshold)
    | _ -> None)

let private tryDeriveNode (tree: PipelineNode) : (PipelineNode * string) option =
  tree.Children
  |> List.tryPick (fun n ->
    match n.Content with
    | PipelineNodeContent.Step(Derive(colName, _)) -> Some(n, colName)
    | _ -> None)

let private stepReadsColumn (colName: string) (t: Transform) : bool =
  let rec exprHas (e: ColExpr) : bool =
    match e with
    | Col n -> n = colName
    | Binary(_, a, b)
    | Quotient(a, b, _) -> exprHas a || exprHas b
    | Not x
    | Cast(_, x)
    | IsNull x
    | InParam(x, _)
    | Rounded(x, _)
    | Convert(x, _)
    | Interpolate(x, _, _, _)
    | InterpolateParam(x, _, _, _)
    | InterpolateBound(x, _, _, _, _) -> exprHas x
    | Coalesce xs
    | ApplyFn(_, xs)
    | Call(_, xs) -> xs |> List.exists exprHas
    | Case(cases, els) -> (cases |> List.exists (fun (w, th) -> exprHas w || exprHas th)) || exprHas els
    | InList(x, items) -> exprHas x || (items |> List.exists exprHas)
    | Lit _
    | Param _
    | Now _
    | Arg _ -> false

  match t with
  | Filter p -> exprHas p
  | Derive(_, e) -> exprHas e
  | Project pairs -> pairs |> List.exists (fun (src, _) -> src = colName)
  | GroupBy(keys, aggs) -> List.contains colName keys || (aggs |> List.exists (fun a -> a.Of = colName))
  | Sort by -> by |> List.exists (fun (slot, _) -> Slot.tryLit slot = Some colName)
  | _ -> false

/// Adjust the `Filter(units >= k)` step in place via `UpdateNode`.
let adjustFilterThreshold (delta: int) (s: PipelineSession) : PipelineSession =
  match tryUnitsFilterNode s.Tree with
  | Some(node, current) ->
    let next = Math.Max(0, Math.Min(35, current + delta))
    let updated = PipelineTree.step node.Id (unitsFilterStep next)
    appendOp (sprintf "UpdateNode %s: units >= %d" node.Id next) (UpdateNode updated) s
  | None ->
    let fresh = PipelineTree.freshId s.Tree
    let next = Math.Max(0, baseMinUnits + delta)

    let op =
      PipelineTree.insertAfter s.Tree None (PipelineTree.step fresh (unitsFilterStep next))

    appendOp (sprintf "insertAfter(head): Filter units >= %d" next) op s

/// Insert `Filter(net_revenue >= minRev)` immediately after the `Derive` step via `PipelineTree.insertAfter`.
let insertNetRevenueFilter (minRev: float) (s: PipelineSession) : PipelineSession =
  let fresh = PipelineTree.freshId s.Tree

  let stepNode =
    PipelineTree.step fresh (Filter(Binary(Ge, Col "net_revenue", Lit(Cell.Float minRev))))

  match tryDeriveNode s.Tree with
  | Some(deriveNode, _) ->
    let op = PipelineTree.insertAfter s.Tree (Some deriveNode.Id) stepNode
    appendOp (sprintf "insertAfter(%s): Filter net_revenue >= %.0f" deriveNode.Id minRev) op s
  | None ->
    let op = PipelineTree.insertAfter s.Tree None stepNode
    appendOp (sprintf "insertAfter(head): Filter net_revenue >= %.0f" minRev) op s

/// Insert `Limit(n, 0)` after the last step via `PipelineTree.insertAfter`.
let insertLimitTail (limitCount: int) (s: PipelineSession) : PipelineSession =
  let fresh = PipelineTree.freshId s.Tree
  let stepNode = PipelineTree.step fresh (Limit(Slot.Lit limitCount, Slot.Lit 0))
  let afterId = s.Tree.Children |> List.tryLast |> Option.map _.Id
  let op = PipelineTree.insertAfter s.Tree afterId stepNode
  appendOp (sprintf "insertAfter(tail): Limit %d" limitCount) op s

/// Swap a step at `index` with `index + delta` using `ReorderChildren`.
let moveStep (index: int) (delta: int) (s: PipelineSession) : PipelineSession =
  let ids = s.Tree.Children |> List.map _.Id |> Array.ofList
  let target = index + delta

  if index < 0 || index >= ids.Length || target < 0 || target >= ids.Length then
    s
  else
    let reordered =
      ids
      |> Array.mapi (fun i id ->
        if i = index then ids.[target]
        elif i = target then ids.[index]
        else id)
      |> Array.toList

    let movedId = ids.[index]
    let dirLabel = if delta < 0 then "up" else "down"

    appendOp
      (sprintf "ReorderChildren: move %s %s" movedId dirLabel)
      (ReorderChildren(PipelineTree.rootId, reordered))
      s

/// Remove a step by id using `RemoveNode`.
let removeStep (stepId: string) (s: PipelineSession) : PipelineSession =
  appendOp (sprintf "RemoveNode(%s)" stepId) (RemoveNode stepId) s

/// Reorder `Filter(units >= ...)` and `Derive(net_revenue)` relative to each other.
let swapFilterAndDerive (s: PipelineSession) : PipelineSession =
  match tryUnitsFilterNode s.Tree, tryDeriveNode s.Tree with
  | Some(filterNode, _), Some(deriveNode, _) ->
    let reordered =
      s.Tree.Children
      |> List.map (fun n ->
        if n.Id = filterNode.Id then deriveNode.Id
        elif n.Id = deriveNode.Id then filterNode.Id
        else n.Id)

    appendOp
      (sprintf "ReorderChildren: swap %s and %s" filterNode.Id deriveNode.Id)
      (ReorderChildren(PipelineTree.rootId, reordered))
      s
  | _ -> s

/// Atomic two-op `PipelineTree.applyScript` edit: tighten the units filter to >= 20
/// and append `Limit 2` in one all-or-nothing transaction.
let applyAtomicTightenAndCap (s: PipelineSession) : PipelineSession =
  let fresh = PipelineTree.freshId s.Tree
  let limitNode = PipelineTree.step fresh (Limit(Slot.Lit 2, Slot.Lit 0))
  let afterId = s.Tree.Children |> List.tryLast |> Option.map _.Id
  let insertLimit = PipelineTree.insertAfter s.Tree afterId limitNode

  match tryUnitsFilterNode s.Tree with
  | Some(filterNode, _) ->
    let updateFilter = UpdateNode(PipelineTree.step filterNode.Id (unitsFilterStep 20))
    appendScript "applyScript: tighten units >= 20 + insertAfter Limit 2" [ updateFilter; insertLimit ] s
  | None -> appendScript "applyScript: insertAfter Limit 2" [ insertLimit ] s

/// One-click sabotage: attempt to move the `Derive` step AFTER the first downstream step
/// that reads its derived column, triggering `PipelineEditRefusal.UnknownColumn` while
/// leaving the pipeline tree and op stream completely untouched.
let sabotageDeriveAfterConsumer (s: PipelineSession) : PipelineSession =
  let steps = s.Tree.Children

  let maybeReorder =
    steps
    |> List.tryFindIndex (fun n ->
      match n.Content with
      | PipelineNodeContent.Step(Derive _) -> true
      | _ -> false)
    |> Option.bind (fun deriveIdx ->
      let deriveNode = steps.[deriveIdx]

      match deriveNode.Content with
      | PipelineNodeContent.Step(Derive(colName, _)) ->
        steps
        |> List.indexed
        |> List.tryFind (fun (i, n) ->
          i > deriveIdx
          && match n.Content with
             | PipelineNodeContent.Step t -> stepReadsColumn colName t
             | _ -> false)
        |> Option.map (fun (_, consumerNode) ->
          let ids = steps |> List.map _.Id
          let withoutDerive = ids |> List.filter (fun id -> id <> deriveNode.Id)

          let placed =
            withoutDerive
            |> List.collect (fun id ->
              if id = consumerNode.Id then
                [ id; deriveNode.Id ]
              else
                [ id ])

          deriveNode.Id, consumerNode.Id, colName, placed)
      | _ -> None)

  match maybeReorder with
  | Some(deriveId, consumerId, colName, order) ->
    appendOp
      (sprintf "Sabotage: move Derive(%s) %s after reader %s" colName deriveId consumerId)
      (ReorderChildren(PipelineTree.rootId, order))
      s
  | None ->
    // Fallback if the user removed the downstream consumer: try inserting a Filter
    // referencing a column absent from the schema so sabotage always demonstrates UnknownColumn.
    let fresh = PipelineTree.freshId s.Tree

    let badStep =
      PipelineTree.step fresh (Filter(Binary(Gt, Col "ghost_margin", Lit(Cell.Float 0.0))))

    let op = InsertChild(PipelineTree.rootId, badStep)
    appendOp "Sabotage: insert step reading absent column ghost_margin" op s

// ─── evaluation, diff, footprint & replay verification ─────────────────────────

let evaluateTree (tree: PipelineNode) : Result<Fuaran.Core.Table, EvalError> =
  DataFrame.evalPipeline (PipelineTree.lower tree) orders

let deriveFromBase (tree: PipelineNode) : Result<PipelineOp list, Rejection<string>> = PipelineTree.derive baseTree tree

/// Verify the SHA-256 chain integrity (`OpStream.verifyChain`), replay from `PipelineTree.empty`
/// (`OpStream.replay`), and confirm replay reproduces the exact tip `contentAddress` and `pipelineHash`.
let verifySession (s: PipelineSession) : bool * bool * bool * string =
  let chainOk = OpStream.verifyChain stream s.Records

  let replayOk, replayMatchesTip =
    match OpStream.replay witness PipelineTree.empty s.Records with
    | Ok replayed ->
      let matches =
        PipelineTree.contentAddress replayed = PipelineTree.contentAddress s.Tree
        && PipelineTree.pipelineHash replayed = PipelineTree.pipelineHash s.Tree

      true, matches
    | Error _ -> false, false

  let headHash =
    match viewedRecords s |> List.tryLast with
    | Some r -> r.Hash
    | None -> StreamConfig.canonical.Genesis

  chainOk, replayOk, replayMatchesTip, headHash

/// Live two-branch footprint independence demonstration over `baseTree`:
///   - Disjoint in-place `UpdateNode` edits on two distinct steps (`Filter` vs `Sort`) -> independent (`true`).
///   - Two structural edits writing the root child list (`ReorderChildren` vs `RemoveNode`) -> dependent (`false`).
let branchFootprintCheck () : bool * bool * Footprint * Footprint =
  let filterId = baseTree.Children.[0].Id
  let deriveId = baseTree.Children.[1].Id
  let groupId = baseTree.Children.[2].Id
  let sortId = baseTree.Children.[3].Id

  let editFilter = UpdateNode(PipelineTree.step filterId (unitsFilterStep 15))

  let editSort =
    UpdateNode(PipelineTree.step sortId (Sort [ Slot.Lit "total_net", Asc ]))

  let fpFilter = PipelineTree.footprint baseTree [ editFilter ]
  let fpSort = PipelineTree.footprint baseTree [ editSort ]
  let disjointIndependent = Ops.independent fpFilter fpSort

  let reorderOp =
    ReorderChildren(PipelineTree.rootId, [ deriveId; filterId; groupId; sortId ])

  let removeSortOp = RemoveNode sortId
  let fpReorder = PipelineTree.footprint baseTree [ reorderOp ]
  let fpRemove = PipelineTree.footprint baseTree [ removeSortOp ]
  let structuralIndependent = Ops.independent fpReorder fpRemove

  disjointIndependent, structuralIndependent, fpFilter, fpReorder

// ─── pure Fuaran.UI composition helpers ──────────────────────────────────────

let private uiButton
  (id: string)
  (label: string)
  (ctor: string -> ButtonSpec<'msg> -> Node<'msg>)
  (disabled: bool)
  (msg: 'msg)
  : Node<'msg> =
  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        Disabled = if disabled then Some(Binding.Static(Some true)) else None
        OnClick = Action.dispatch msg }

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCard (id: string) (heading: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private uiCallout (id: string) (tone: ToneVariant) (heading: string option) (body: string) : Node<'msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = heading |> Option.map TextSource.Literal
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private uiBadge (id: string) (tone: ToneVariant) (label: string) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiFact (id: string) (label: string) (value: string) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  let esc (s: string) = s.Replace("|", "\\|")
  let hdrLine = "| " + String.concat " | " (headers |> List.map esc) + " |"

  let sepLine =
    "| " + String.concat " | " (headers |> List.map (fun _ -> "---")) + " |"

  let bodyLines =
    match rows with
    | [] -> [ "| " + String.concat " | " (headers |> List.map (fun _ -> "—")) + " |" ]
    | _ ->
      rows
      |> List.map (fun r -> "| " + String.concat " | " (r |> List.map esc) + " |")

  Fuaran.markdown id (String.concat "\n" (hdrLine :: sepLine :: bodyLines))

/// Build the canonical pure-`Fuaran.UI` readout tree for `tree` (identity facts +
/// evaluated output table) — rendered on screen AND inspectable via `CJson.encodeNode`.
let readoutNode (tree: PipelineNode) : Node<obj> =
  let pHash = PipelineTree.pipelineHash tree
  let cAddr = PipelineTree.contentAddress tree
  let lowered = PipelineTree.lower tree
  let outSchema = SchemaWalk.ofPipeline orders.Schema lowered |> SchemaWalk.names

  let identityRow =
    uiRow
      "gfp-identity-row"
      12
      [ uiFact "gfp-pipeline-hash" "pipelineHash (semantic)" (shortHex pHash) true
        uiFact "gfp-content-address" "contentAddress (with step ids)" (shortHex cAddr) false
        uiFact "gfp-step-count" "Steps" (string lowered.Length) false
        uiFact "gfp-out-schema" "Output columns (static walk)" (String.concat ", " outSchema) false ]

  let tableNodes =
    match evaluateTree tree with
    | Error err ->
      [ uiCallout "gfp-eval-err" ToneVariant.Critical (Some "DataFrame.evalPipeline error") (DataFrame.errorString err) ]
    | Ok tbl ->
      let names = Fuaran.Core.Table.columnNames tbl
      let cols = names |> List.choose (fun n -> Fuaran.Core.Table.tryColumn n tbl)
      let rowCount = Fuaran.Core.Table.rowCount tbl

      let rows =
        [ for i in 0 .. rowCount - 1 -> [ for c in cols -> formatCell (Fuaran.Core.Column.cell i c) ] ]

      [ uiRow
          "gfp-eval-meta"
          8
          [ uiBadge "gfp-row-badge" ToneVariant.Info (sprintf "%d output rows · %d columns" rowCount names.Length)
            uiBadge
              "gfp-source-badge"
              ToneVariant.Default
              (sprintf "Source: %d inline orders" (Fuaran.Core.Table.rowCount orders)) ]
        uiTable "gfp-eval-table" names rows ]

  uiStack "gfp-readout-root" 12 (identityRow :: tableNodes)

// ─── pure Fuaran.UI page ─────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | JumpToBase
  | StepBack
  | StepForward
  | JumpToTip
  | Reset
  | TightenFilter
  | RelaxFilter
  | InsertRevenueFilter
  | InsertLimit2
  | SwapFilterDerive
  | AtomicTightenAndCap
  | Sabotage
  | MoveStepUp of int
  | MoveStepDown of int
  | RemoveStep of string
  | NoOp

// Opened here, after the pipeline algebra's own names are bound above.
open Fuaran.MVU
open Fuaran.UI.MVU

let private init (_flags: string) : PipelineSession * Step<Msg, NoEffect> list = initialSession (), []

/// Every edit and every move of the replay cursor is the same evaluation the
/// session functions above perform, folded here as a pure update.
let private update (msg: Msg) (session: PipelineSession) : PipelineSession * Step<Msg, NoEffect> list =
  let next =
    match msg with
    | Msg.JumpToBase -> jumpToBase session
    | Msg.StepBack -> stepBack session
    | Msg.StepForward -> stepForward session
    | Msg.JumpToTip -> jumpToTip session
    | Msg.Reset -> initialSession ()
    | Msg.TightenFilter -> adjustFilterThreshold 5 session
    | Msg.RelaxFilter -> adjustFilterThreshold -5 session
    | Msg.InsertRevenueFilter -> insertNetRevenueFilter 75.0 session
    | Msg.InsertLimit2 -> insertLimitTail 2 session
    | Msg.SwapFilterDerive -> swapFilterAndDerive session
    | Msg.AtomicTightenAndCap -> applyAtomicTightenAndCap session
    | Msg.Sabotage -> sabotageDeriveAfterConsumer session
    | Msg.MoveStepUp idx -> moveStep idx -1 session
    | Msg.MoveStepDown idx -> moveStep idx 1 session
    | Msg.RemoveStep stepId -> removeStep stepId session
    | Msg.NoOp -> session

  next, []

let private pageView (session: PipelineSession) : Node<Msg> =
  let tree = viewedTree session
  let pHash = PipelineTree.pipelineHash tree
  let cAddr = PipelineTree.contentAddress tree
  let chainOk, replayOk, replayMatchesTip, headHash = verifySession session
  let totalOps = session.Records.Length
  let atTip = session.Cursor >= totalOps
  let atStart = session.Cursor <= 0
  let atBase = session.Cursor = session.SeedCount

  let derivedOpsResult = deriveFromBase tree

  let derivedOps =
    match derivedOpsResult with
    | Ok ops -> ops
    | Error _ -> []

  let derivedRoundTripOk =
    match PipelineTree.applyScript context derivedOps session.BaseTree with
    | Ok rebuilt ->
      PipelineTree.contentAddress rebuilt = cAddr
      && PipelineTree.pipelineHash rebuilt = pHash
    | Error _ -> false

  let diffFootprint = PipelineTree.footprint session.BaseTree derivedOps
  let disjointIndep, structuralIndep, _, _ = branchFootprintCheck ()

  // Compute per-step static output schema so each step card displays the columns live after it.
  let stepSchemas =
    tree.Children
    |> List.scan
      (fun knowledge n ->
        match n.Content with
        | PipelineNodeContent.Step t -> SchemaWalk.ofTransform SchemaWalk.noSources knowledge t
        | PipelineNodeContent.Pipeline -> knowledge)
      context.Input
    |> List.tail

  let stepCards: Node<Msg> list =
    let count = tree.Children.Length

    List.zip tree.Children stepSchemas
    |> List.mapi (fun idx (stepNode, outKnowledge) ->
      let desc =
        match stepNode.Content with
        | PipelineNodeContent.Step t -> formatTransform t
        | PipelineNodeContent.Pipeline -> "pipeline root"

      let colsAfter = SchemaWalk.names outKnowledge |> String.concat ", "

      uiCard
        (sprintf "gfp-step-%d" idx)
        (sprintf "Step %d · %s" (idx + 1) stepNode.Id)
        [ Fuaran.text (sprintf "gfp-step-desc-%d" idx) desc
          Fuaran.text (sprintf "gfp-step-cols-%d" idx) ("Columns after step: " + colsAfter)
          uiRow
            (sprintf "gfp-step-actions-%d" idx)
            6
            [ uiButton
                (sprintf "gfp-up-%d" idx)
                "↑ Move up"
                Fuaran.secondaryButton
                (idx = 0 || not atTip)
                (Msg.MoveStepUp idx)
              uiButton
                (sprintf "gfp-down-%d" idx)
                "↓ Move down"
                Fuaran.secondaryButton
                (idx = count - 1 || not atTip)
                (Msg.MoveStepDown idx)
              uiButton
                (sprintf "gfp-rm-%d" idx)
                "Remove step"
                Fuaran.destructiveButton
                (not atTip)
                (Msg.RemoveStep stepNode.Id) ] ])

  let statusCallout: Node<Msg> =
    match session.LastRefusal with
    | Some(PipelineEditRefusal.UnknownColumn(offendingStep, missingCol, available)) ->
      uiCallout
        "gfp-refusal-callout"
        ToneVariant.Critical
        (Some "PipelineEditRefusal.UnknownColumn — edit refused, pipeline unchanged")
        (sprintf
          "Step %s reads column '%s', which the static schema walk proved absent there. Available columns at that step: [%s]. Tree, pipelineHash, contentAddress, and OpStream were left untouched."
          offendingStep
          missingCol
          (String.concat ", " available))
    | Some refusal ->
      uiCallout
        "gfp-refusal-callout"
        ToneVariant.Critical
        (Some "PipelineEditRefusal — edit refused, pipeline unchanged")
        (formatRefusal refusal)
    | None ->
      let note = session.LastActionNote |> Option.defaultValue "Static schema walk clean."

      uiCallout
        "gfp-ok-callout"
        ToneVariant.Success
        (Some "Static schema walk clean — every edit validated by PipelineTree.apply")
        (sprintf "%s · pipelineHash %s · contentAddress %s" note (shortHex pHash) (shortHex cAddr))

  let cursorBadgeText =
    if atTip then
      sprintf "Live tip · %d / %d ops" session.Cursor totalOps
    else
      sprintf "Replay cursor · %d / %d ops (jump to tip to edit)" session.Cursor totalOps

  let controlsTree: Node<Msg> =
    uiStack
      "gfp-controls-root"
      10
      ([ uiRow
           "gfp-traverse-row"
           6
           [ uiButton "gfp-jump-base" "|< Base" Fuaran.secondaryButton atBase Msg.JumpToBase
             uiButton "gfp-step-back" "< Back" Fuaran.primaryButton atStart Msg.StepBack
             uiButton "gfp-step-fwd" "Forward >" Fuaran.primaryButton atTip Msg.StepForward
             uiButton "gfp-jump-tip" ">| Tip" Fuaran.secondaryButton atTip Msg.JumpToTip
             uiButton "gfp-reset" "Reset" Fuaran.tertiaryButton false Msg.Reset
             uiBadge "gfp-cursor-badge" (if atTip then ToneVariant.Success else ToneVariant.Warning) cursorBadgeText ]
         uiRow
           "gfp-edit-row"
           6
           [ uiButton "gfp-tighten" "Tighten filter (+5 units)" Fuaran.primaryButton (not atTip) Msg.TightenFilter
             uiButton "gfp-relax" "Relax filter (−5 units)" Fuaran.secondaryButton (not atTip) Msg.RelaxFilter
             uiButton
               "gfp-insert-rev"
               "Insert Filter (net_revenue ≥ 75) after Derive"
               Fuaran.secondaryButton
               (not atTip)
               Msg.InsertRevenueFilter
             uiButton "gfp-insert-limit" "Insert Limit 2 at tail" Fuaran.secondaryButton (not atTip) Msg.InsertLimit2
             uiButton "gfp-swap-fd" "Swap Filter ↔ Derive" Fuaran.secondaryButton (not atTip) Msg.SwapFilterDerive
             uiButton
               "gfp-atomic-script"
               "Atomic script: units ≥ 20 + Limit 2"
               Fuaran.secondaryButton
               (not atTip)
               Msg.AtomicTightenAndCap
             uiButton
               "gfp-sabotage"
               "Sabotage: move Derive after GroupBy"
               Fuaran.destructiveButton
               (not atTip)
               Msg.Sabotage ]
         statusCallout ]
       @ stepCards)

  let editorPanel =
    Exhibit.panelTree
      "gfp-editor-panel"
      "Live pipeline tree & structural TreeOp editor"
      "Every step is a node under root 'pipeline'. Edits run through PipelineTree.apply / applyScript against the closed input schema; moving or removing Derive while a downstream step reads net_revenue triggers PipelineEditRefusal.UnknownColumn."
      [ controlsTree ]

  let liveReadout = readoutNode tree

  let outputPanel =
    Exhibit.panelTree
      "gfp-output-panel"
      "Evaluated output table (DataFrame.evalPipeline)"
      "Lowered from the PipelineNode tree via PipelineTree.lower and evaluated live in your browser over the twelve inline orders."
      [ Node.mapMsg (fun (_: obj) -> Msg.NoOp) liveReadout ]

  let formatSet (s: Set<string>) : string =
    if Set.isEmpty s then
      "∅"
    else
      s |> Set.toList |> String.concat ", "

  let diffRows =
    derivedOps
    |> List.mapi (fun i op -> [ sprintf "`#%d`" (i + 1); sprintf "`%s`" (formatOp op) ])

  let windowSize = 12

  let startIdx =
    Math.Max(0, Math.Min(Math.Max(0, totalOps - windowSize), session.Cursor - windowSize / 2))

  let streamRows =
    session.Records
    |> List.skip startIdx
    |> List.truncate windowSize
    |> List.map (fun r ->
      let idx1 = r.Seq + 1

      let marker =
        if idx1 = session.Cursor then "▶ now"
        elif idx1 < session.Cursor then "applied"
        else "future"

      [ sprintf "`#%d`" r.Seq
        marker
        sprintf "`%s`" (formatOp r.Op)
        sprintf "`%s`" (shortHex r.Hash) ])

  let diffAndReplayNode: Node<Msg> =
    uiStack
      "gfp-diff-stream-root"
      12
      [ uiRow
          "gfp-verify-row"
          10
          [ uiBadge
              "gfp-chain-ok"
              (if chainOk then
                 ToneVariant.Success
               else
                 ToneVariant.Critical)
              (if chainOk then "SHA-256 chain verified" else "Chain fault")
            uiBadge
              "gfp-replay-ok"
              (if replayOk && replayMatchesTip then
                 ToneVariant.Success
               else
                 ToneVariant.Critical)
              (if replayOk && replayMatchesTip then
                 "OpStream.replay matches tip"
               else
                 "Replay mismatch")
            uiBadge
              "gfp-diff-rt"
              (if derivedRoundTripOk then
                 ToneVariant.Info
               else
                 ToneVariant.Critical)
              (if derivedRoundTripOk then
                 sprintf "derive round-trip OK (%d ops)" derivedOps.Length
               else
                 "derive mismatch")
            uiFact "gfp-head-hash" "Cursor head hash" (shortHex headHash) false ]
        uiCard
          "gfp-diff-card"
          (sprintf "Structural diff vs. base pipeline (PipelineTree.derive · %d ops)" derivedOps.Length)
          [ uiTable "gfp-diff-tbl" [ "#"; "Derived PipelineOp" ] diffRows
            uiRow
              "gfp-fp-row"
              10
              [ uiFact "gfp-fp-reads" "Footprint Reads" (formatSet diffFootprint.Reads) false
                uiFact "gfp-fp-struct" "StructureWrites" (formatSet diffFootprint.StructureWrites) false
                uiFact "gfp-fp-content" "ContentWrites" (formatSet diffFootprint.ContentWrites) false
                uiFact
                  "gfp-fp-indep"
                  "Two-branch Ops.independent"
                  (sprintf "Filter vs Sort UpdateNode: %b · Reorder vs Remove: %b" disjointIndep structuralIndep)
                  true ] ]
        uiCard
          "gfp-stream-card"
          (sprintf "SHA-256 OpStream history (%d records · cursor at %d)" totalOps session.Cursor)
          [ uiTable "gfp-stream-tbl" [ "Seq"; "Cursor"; "PipelineOp"; "SHA-256 Hash" ] streamRows ] ]

  let diffAndReplayPanel =
    Exhibit.panelTree
      "gfp-diff-panel"
      "Structural diff, footprint & SHA-256 OpStream replay"
      "PipelineTree.derive computes the op script from the base tree to the viewed tree; PipelineTree.footprint reports what the script reads and writes; OpStream.verifyChain and OpStream.replay check the hash chain from PipelineTree.empty."
      [ diffAndReplayNode
        Exhibit.wireDrawerTree
          "gfp-wire-script"
          (sprintf
            "Derived op script, canonical wire JSON (%d ops via PipelineTreeCodec.encodeScript)"
            derivedOps.Length)
          (PipelineTreeCodec.encodeScript derivedOps) ]

  Exhibit.shellTree
    "git-for-pipelines"
    "Git for Pipelines"
    "A dataframe pipeline is usually a mutable list or a script whose diff is lines of text. Lifted through Fuaran.Compute.PipelineTree, every step becomes an id-addressed tree node edited by structural ops, guarded by a static schema walk that refuses broken column reads before evaluation, diffable by PipelineTree.derive, and replayable from empty on a SHA-256 OpStream."
    [ editorPanel
      outputPanel
      diffAndReplayPanel
      Exhibit.wireDrawerTree
        "gfp-wire-tree"
        "The pipeline tree, canonical wire JSON (PipelineTreeWire.encode)"
        (PipelineTreeWire.encode tree)
      Exhibit.wireDrawerTree
        "gfp-wire-readout"
        "The evaluated readout, as the canonical Fuaran.UI node the renderer drew"
        (CJson.encodeNode liveReadout) ]
    [ Exhibit.Claim.Verified
        "PipelineTree.lift and PipelineTree.lower round-trip the live Filter -> Derive -> GroupBy -> Sort pipeline, and DataFrame.evalPipeline evaluates the lowered steps over twelve inline orders in your browser with zero network egress."
      Exhibit.Claim.Verified
        "UpdateNode, PipelineTree.insertAfter, ReorderChildren, RemoveNode, and atomic PipelineTree.applyScript all execute through PipelineTree.apply against PipelineContext.ofSchema; moving or removing Derive while GroupBy reads net_revenue surfaces PipelineEditRefusal.UnknownColumn naming the offending step while leaving the tree and op stream untouched."
      Exhibit.Claim.Verified
        "PipelineTree.derive computes the structural op script from the base tree to the current branch, PipelineTree.footprint computes read/write sets and Ops.independent checks commutativity, and PipelineTree.streamWitness drives OpStream.verifyChain and OpStream.replay from PipelineTree.empty."
      Exhibit.Claim.Verified
        "Every button, step card, refusal callout, identity fact, and data table on this page is rendered as a typed Fuaran.UI tree through Fuaran.UI.Renderer."
      Exhibit.Claim.Limit
        "The static schema walk refutes unknown columns where input knowledge is Closed; past a Pivot or an undeclared external Ref source, knowledge widens to AtLeast and static refutation stays conservatively silent."
      Exhibit.Claim.Limit
        "Footprint independence (Ops.independent) establishes structural commutativity on the tree; semantic column safety of merged edits is still checked by PipelineTree.apply when the combined script runs." ]

let private componentSpec: Component<string, PipelineSession, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun session -> TreeView.ofTree (pageView session))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
