module Fuaran.Showcase.Charts

// ============================================================================
//  Chart-as-data – a LIVE dataframe that is data, not a PNG. Pillar: "the app
//  is a value".
//
//  The whole page is data end-to-end, computed live in the browser:
//
//    • The source DataFrame is an editable Fuaran `DataGrid` node – not a
//      hand-rolled HTML table. Its cells are typed `Column.editable`; editing
//      one dispatches a real `Action`, so the grid IS the app's data surface.
//    • The chart's `Source` is a `Binding.Transform` – an embedded
//      `Fuaran.Core.DataSource` + a declarative pipeline (the real dataframe
//      algebra) that RIDES THE WIRE. The renderer evaluates it client-side with
//      the shipped `Fuaran.Compute.DataFrame` reference evaluator (Fable → JS), so
//      the figure's *data derivation* is itself canonical wire data – no server,
//      no charting library. Toggle the "variance" derived column and the pipeline
//      grows a step; the chart re-plots it live.
//    • Every edit is folded into a real hash-chained op-stream (the shipped
//      `HashChain.computeHash`): an append-only provenance log of the typed
//      operations between chart versions – the figure is notarised AND diffable,
//      and the log proves it. The chain is an unkeyed digest, so it detects
//      corruption and casual alteration; it is not tamper evidence, and the
//      honesty panel says so.
//
//  Nothing here needs a server. The wire drawer shows the genuine canonical JSON
//  – the chart node now carries its source table AND its transform pipeline, so
//  "your figure is data" is literal: the data, its derivation, and the picture
//  are one portable value that renders byte-identically on every host.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.Ops.Types
open Fuaran.MVU
open Fuaran.UI.MVU

module Diff = Fuaran.UI.OpStream.Replay.TreeOpDiff

// ─── The page messages + the editable source rows ───────────────────────────

/// What the page's controls dispatch. `SetCell` is the editable DataGrid's one
/// message – a single cell edit, addressed by quarter + column; the pure
/// `update` folds each into the model, which re-derives the whole page (grid,
/// transform, chart, op-stream).
[<RequireQualifiedAccess>]
type private Msg =
  | SetCell of quarter: string * col: string * value: float
  | SetKind of ChartKind
  | SetRevenue of bool
  | SetTarget of bool
  | SetVariance of bool
  | AllSeries

type private Row =
  { Quarter: string
    Revenue: float
    Target: float }

let private initialRows: Row list =
  [ { Quarter = "Q1"
      Revenue = 120.0
      Target = 100.0 }
    { Quarter = "Q2"
      Revenue = 150.0
      Target = 140.0 }
    { Quarter = "Q3"
      Revenue = 90.0
      Target = 130.0 }
    { Quarter = "Q4"
      Revenue = 175.0
      Target = 160.0 } ]

/// The editable rows as a real `Fuaran.Core.Table` (columnar, null-aware) – the
/// embedded source the chart's `Binding.Transform` computes over.
let private sourceTable (rows: Row list) : Table =
  let column build name (read: Row -> 'T) =
    build name (rows |> List.map read |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "quarter" StringType
        Field.create "revenue" FloatType
        Field.create "target" FloatType ]
    Columns =
      [ column Fuaran.Core.Column.ofStrs "quarter" (fun r -> r.Quarter)
        column Fuaran.Core.Column.ofFloats "revenue" (fun r -> r.Revenue)
        column Fuaran.Core.Column.ofFloats "target" (fun r -> r.Target) ] }

// ─── The declarative transform (the real dataframe algebra, on the wire) ─────

/// variance = revenue − target – a derived column expressed as data (a
/// `ColExpr`), not code. When plotted, the pipeline carries this step.
let private varianceExpr: ColExpr = Binary(Sub, Col "revenue", Col "target")

/// The pipeline: a single toggleable `Derive` step. Empty ⇒ the chart plots the
/// raw source columns; on ⇒ `variance` becomes a plottable series computed by
/// the evaluator at render time. A param-free pipeline is byte-identical to the
/// no-op shape, so an unused transform costs nothing on the wire.
let private buildPipeline (variance: bool) : Fuaran.Compute.Transform list =
  [ if variance then
      Derive("variance", varianceExpr) ]

/// The chart title, derived from the selected series – e.g. all →
/// "Quarterly Revenue vs Target vs Variance"; revenue only → "Quarterly Revenue".
let private titleFor (yFields: string list) : string =
  let cap (s: string) =
    if s = "" then
      s
    else
      string (System.Char.ToUpper s.[0]) + s.Substring 1

  match yFields |> List.map cap with
  | [] -> ""
  | names -> "Quarterly " + String.concat " vs " names

/// The semantic `Chart` node. `Source` is a `Binding.Transform` – the embedded
/// source table + the declarative pipeline travel with the node, and the
/// renderer evaluates them client-side (Chart → rows → lowered Drawing → inline
/// SVG). No pre-computed rows, no charting library. The visible title rides the
/// wire (`ChartSpec.Title`) and lowers to a bigger, emphasised SVG label.
let private chartNode (kind: ChartKind) (yFields: string list) (variance: bool) (rows: Row list) : Node<Msg> =
  Fuaran.chart
    "sales-chart"
    { Defaults.chart<Msg> with
        Kind = kind
        Source =
          Binding.Transform(TransformSource.Data(DataSource.Embedded(sourceTable rows)), buildPipeline variance, None)
        XField = "quarter"
        YFields = yFields
        Title = Some(TextSource.Literal(titleFor yFields)) }

/// The editable source DataFrame as a first-party Fuaran `DataGrid` node: quarter
/// read-only, revenue + target as typed `Column.editable` cells that dispatch a
/// `SetCell` on change. The grid is data too – both panes are Fuaran nodes.
let private cellNum (v: CellValue) : float =
  match v with
  | CellValue.Numeric n -> n
  | _ -> 0.0

// fuaran#665 — column accessors and handlers read the projected wire `Row`
// (Map<string, obj>) by field name; the typed record survives only at the
// Source seam, projected through the REQUIRED `toRow` below.
let private rowText (field: string) (r: Map<string, obj>) : string =
  defaultArg (Map.tryFind field r |> Option.map string) ""

let private rowFloat (field: string) (r: Map<string, obj>) : float =
  match Map.tryFind field r with
  | Some v -> unbox<float> v
  | None -> 0.0

let private sourceGrid (rows: Row list) : Node<Msg> =
  Fuaran.grid
    "sales-source"
    (fun (r: Row) -> Map.ofList [ "quarter", box r.Quarter; "revenue", box r.Revenue; "target", box r.Target ])
    { Defaults.grid<Row, Msg> with
        Source = Binding.Static(Some(Seq.ofList rows))
        RowKey = rowText "quarter"
        Editable = true
        Columns =
          [ Column.text "quarter" (rowText "quarter")
            Column.numeric "revenue" (rowFloat "revenue")
            |> Column.editable (fun r v -> Action.dispatch (Msg.SetCell(rowText "quarter" r, "revenue", cellNum v)))
            Column.numeric "target" (rowFloat "target")
            |> Column.editable (fun r v -> Action.dispatch (Msg.SetCell(rowText "quarter" r, "target", cellNum v))) ] }

// ─── op-stream rendering (the hash-chained provenance of the edits) ──────────

/// The bare op-kind name (the typed operation's constructor), used to summarise
/// an edit's batch of ops honestly without surfacing each facet delta.
let private opKind (op: TreeOp<Msg>) : string =
  match op with
  | TreeOp.UpdateProp _ -> "UpdateProp"
  | TreeOp.ReplaceBinding _ -> "ReplaceBinding"
  | TreeOp.EditNode _ -> "EditNode"
  | TreeOp.UpdateStyle _ -> "UpdateStyle"
  | TreeOp.PatchStyle _ -> "PatchStyle"
  | TreeOp.UpdateState _ -> "UpdateState"
  | TreeOp.UpdateAccessibility _ -> "UpdateAccessibility"
  | TreeOp.UpdateTooltip _ -> "UpdateTooltip"
  | TreeOp.InsertChild _ -> "InsertChild"
  | TreeOp.RemoveNode _ -> "RemoveNode"
  | TreeOp.MoveNode _ -> "MoveNode"
  | TreeOp.ReorderChildren _ -> "ReorderChildren"
  | TreeOp.ReplaceRoot _ -> "ReplaceRoot"
  | TreeOp.Batch _ -> "Batch"

let private shortHash (h: string) : string =
  if h.Length > 12 then h.Substring(0, 12) + "…" else h

/// One entry of the hash-chained op-stream we accumulate as edits happen.
type private ChainEntry =
  { Seq: int
    Summary: string
    Hash: string
    Prev: string }

// ─── The page ────────────────────────────────────────────────────────────────

/// What the chart was last plotted from: the controls and rows that build it.
/// The next edit is diffed against the tree these rebuild.
type private Plotted =
  { Kind: ChartKind
    YFields: string list
    Variance: bool
    Rows: Row list }

type private Model =
  {
    Rows: Row list
    Kind: ChartKind
    ShowRevenue: bool
    ShowTarget: bool
    ShowVariance: bool
    /// The hash-chained op-stream, oldest first.
    Chain: ChainEntry list
    Plotted: Plotted option
  }

let private yFieldsOf (model: Model) : string list =
  [ if model.ShowRevenue then
      "revenue"
    if model.ShowTarget then
      "target"
    if model.ShowVariance then
      "variance" ]

let private treeOf (p: Plotted) : Node<Msg> =
  chartNode p.Kind p.YFields p.Variance p.Rows

/// The chart this model plots, if it plots any series. `ShowVariance` drives
/// BOTH the pipeline's Derive step and the plotted series, so the two never
/// disagree.
let private plottedOf (model: Model) : Plotted option =
  match yFieldsOf model with
  | [] -> None
  | fields ->
    Some(
      { Kind = model.Kind
        YFields = fields
        Variance = model.ShowVariance
        Rows = model.Rows }
      : Plotted
    )

/// Derive the real structural tree-diff between the previously plotted chart
/// and the new one, and FOLD the whole batch into ONE hash-chained op-stream
/// entry – a chain-linked provenance record of the edit (the shipped
/// `HashChain.computeHash`, running under Fable in the browser). One edit ⇒
/// one chained entry, hashing the batched typed ops; the summary names the op
/// kinds honestly rather than surfacing each facet delta. With no series
/// plotted nothing is recorded, and the next plot is diffed against the last.
let private notarise (model: Model) : Model =
  match plottedOf model with
  | None -> model
  | Some next ->
    let chain =
      match model.Plotted with
      | None -> model.Chain
      | Some prev ->
        let ops =
          Diff.diffBatched (treeOf prev) (treeOf next)
          |> List.collect (fun op ->
            match op with
            | TreeOp.Batch xs -> xs
            | _ -> [ op ])

        if List.isEmpty ops then
          model.Chain
        else
          let prevHash, nextSeq =
            match List.tryLast model.Chain with
            | Some e -> e.Hash, e.Seq + 1
            | None -> "", 1

          // Hash the edit's batch as one op (a real `TreeOp.Batch`), so one
          // edit is one notarised, chained entry.
          let batchOp =
            match ops with
            | [ single ] -> single
            | many -> TreeOp.Batch many

          let kinds = ops |> List.map opKind |> List.distinct |> String.concat ", "

          let h =
            HashChain.computeHash
              prevHash
              batchOp
              nextSeq
              Fuaran.Live.Interop.chainTimestamp
              (Actor.Human "you")
              None
              OpResultEnvelope.Success

          model.Chain
          @ [ { Seq = nextSeq
                Summary = sprintf "%d typed op(s) → sales-chart · %s" (List.length ops) kinds
                Hash = h
                Prev = prevHash } ]

    { model with
        Chain = chain
        Plotted = Some next }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  let model =
    { Rows = initialRows
      Kind = ChartKind.Bar
      ShowRevenue = true
      ShowTarget = true
      ShowVariance = false
      Chain = []
      Plotted = None }

  { model with Plotted = plottedOf model }, []

let private setCell (q: string) (col: string) (v: float) (r: Row) : Row =
  if r.Quarter = q then
    match col with
    | "revenue" -> { r with Revenue = v }
    | "target" -> { r with Target = v }
    | _ -> r
  else
    r

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  let next =
    match msg with
    | Msg.SetCell(q, col, v) ->
      { model with
          Rows = model.Rows |> List.map (setCell q col v) }
    | Msg.SetKind k -> { model with Kind = k }
    | Msg.SetRevenue on -> { model with ShowRevenue = on }
    | Msg.SetTarget on -> { model with ShowTarget = on }
    | Msg.SetVariance on -> { model with ShowVariance = on }
    | Msg.AllSeries ->
      { model with
          ShowRevenue = true
          ShowTarget = true
          ShowVariance = true }

  notarise next, []

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private column (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children = children }

let private seriesField (id: string) (label: string) (on: bool) (set: bool -> Msg) : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = FormFieldKind.toggleControl (Binding.Static(Some on), set >> Action.dispatch)
    Required = false
    Help = None
    Rule = None
    Affordance = None }

let private pageView (model: Model) : Node<Msg> =
  let yFields = yFieldsOf model
  let hasSeries = not (List.isEmpty yFields)

  // The chart artefact + its canonical wire + content hash. All pure functions
  // of the controls + the editable data – the figure (and its derivation) IS
  // these bytes.
  let tree = chartNode model.Kind yFields model.ShowVariance model.Rows
  let wire = CanonicalJson.encodeNode tree
  let hash = Fuaran.Core.Hash.sha256Hex wire

  // ── controls ──
  let kindButton (k: ChartKind) (id: string) (label: string) : Node<Msg> =
    let spec =
      { Defaults.button with
          Label = TextSource.Literal label
          OnClick = Action.dispatch (Msg.SetKind k) }

    if model.Kind = k then
      Fuaran.primaryButton id spec
    else
      Fuaran.secondaryButton id spec

  let controls =
    column
      "ch-controls"
      [ Fuaran.box
          "ch-kinds"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
              Role = BoxRole.Group
              Children =
                [ caption "ch-kinds-label" "Chart"
                  kindButton ChartKind.Bar "ch-kind-bar" "Bar"
                  kindButton ChartKind.Line "ch-kind-line" "Line" ] }
        |> Node.withExtraAttribute "data-ch-row" "true"
        Fuaran.form
          "ch-series"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Plot every series"
              OnSubmit = Action.dispatch Msg.AllSeries
              Fields =
                [ seriesField "ch-series-revenue" "revenue" model.ShowRevenue Msg.SetRevenue
                  seriesField "ch-series-target" "target" model.ShowTarget Msg.SetTarget
                  seriesField "ch-series-variance" "variance (derived)" model.ShowVariance Msg.SetVariance ] } ]

  // The renderer resolves the Chart's Binding.Transform (evaluating the
  // dataframe pipeline in-browser), then lowers Chart → Drawing → SVG.
  let chartStage =
    Fuaran.box
      "ch-stage"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
          Children =
            [ if hasSeries then
                tree
              else
                caption "ch-stage-empty" "Select at least one series to plot." ] }
    |> Node.withExtraAttribute "data-ch-stage" "true"

  let split =
    Fuaran.gridLayoutTemplated
      "ch-split"
      "repeat(auto-fit, minmax(min(100%, 18rem), 1fr))"
      { Defaults.gridLayout with
          Children =
            [ column
                "ch-data-pane"
                [ caption "ch-data-tag" "The DataFrame – edit any number"
                  sourceGrid model.Rows |> Node.withExtraAttribute "data-ch-source" "true" ]
              column
                "ch-render-pane"
                [ caption "ch-render-tag" "The chart (computed from the wire, no charting lib)"
                  controls
                  chartStage ] ] }

  let notarised =
    column
      "ch-notarise"
      [ Fuaran.factSpec
          "ch-hash"
          { Defaults.fact with
              Label = TextSource.Literal "Content hash (SHA-256 of the wire)"
              Value = TextSource.Literal(if hasSeries then shortHash hash else "–") }
        caption
          "ch-notarise-note"
          "The wire now carries the source table AND its transform pipeline – edit a cell and the hash changes, because the figure's data and its derivation are content-addressed." ]
    |> Node.withSurface SurfaceRole.Sunken

  // ── the hash-chained op-stream (the provenance of every edit) ──
  let opStream =
    [ if not (List.isEmpty model.Chain) then
        Exhibit.panelTree
          "ch-chain"
          (sprintf "Op-stream – %d hash-chained edit(s)" (List.length model.Chain))
          "Each entry links to the previous by hash, so a corrupted or altered entry breaks the chain instead of replaying quietly:"
          [ Exhibit.pointsTree
              "ch-chain-list"
              [ for e in List.rev model.Chain ->
                  sprintf
                    "#%d  %s  %s → %s"
                    e.Seq
                    e.Summary
                    (if e.Prev = "" then "∅" else shortHash e.Prev)
                    (shortHash e.Hash) ] ] ]

  Exhibit.frameTree
    "ch"
    "Chart-as-data"
    (Exhibit.ledeTree
      "px-lede-ch"
      "A figure is usually a PNG – an opaque pixel dump. Here an editable dataframe is authored as a Fuaran chart whose data-binding is a transform pipeline on the wire, computed live in the browser and rendered as inline SVG with no charting library. Edit a cell: the figure, its hash, and its op-stream all follow.")
    ([ split; notarised ]
     @ opStream
     @ [ Exhibit.wireDrawerTree
           "ch-wire"
           "The chart's wire JSON – the data, its transform pipeline, and the figure are one value; paste it into any Fuaran host"
           wire ])
    (Exhibit.honestyMarkdownTree
      "px-honesty-ch"
      "A live dataframe that is data"
      [ "The source table is an editable, first-party Fuaran data grid – edit any revenue or target cell and it dispatches a typed action. The grid is a node, not hand-rolled HTML."
        "The chart binds its data with a declarative transform pipeline that rides the wire. The renderer runs the real Fuaran dataframe evaluator in your browser (compiled to JavaScript), computes the rows – including the derived variance column when toggled – and renders them as inline SVG. No server, no charting library, no pre-baked numbers."
        "Every edit is folded into a hash-chained op-stream: each entry links to the previous by hash, so a corrupted or altered entry breaks the chain. The chain is an unkeyed digest, which makes it corruption detection rather than tamper evidence – anyone who can write the store can recompute the hashes that follow their edit, and catching that needs signing, a separate seam that is not shipped. The figure is notarised (the content hash) and diffable (the typed ops) – and portable, because the same wire renders byte-for-byte on the TypeScript and Python hosts, server-side and headless."
        "Author it from a notebook: the same shape a [pandas DataFrame](#/demo/pandas) emits – a table becomes a live, computed chart-as-data, not a rasterised PNG." ])

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun model -> TreeView.ofTree (pageView model))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
