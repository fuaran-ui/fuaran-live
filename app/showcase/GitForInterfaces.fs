module Fuaran.Showcase.GitForInterfaces

// ============================================================================
//  Git for Interfaces – two assistants edit one app on separate branches; their
//  work is combined by a real merge that is a fold over Core's conflict report.
//  Pillar: "the app is a value".
//
//  Because a Fuaran app is a value, it can be branched and merged. Both branches
//  fork from the same base; each is a list of real `TreeOp`s. The merge is the
//  **shipped language-tier policy** running in the browser: `DagReconcile`
//  reads Core's conflict report over the two deltas and derives the merged tree
//  as a fold, recording only the script the fold cannot decide itself.
//
//   - Round 1 (clean): the two branches touch DISJOINT cells – Agent A deep-edits
//     a figure, Agent B adds sibling cards – so `reconcile base A B` returns
//     `Ok`: a derived tree and an empty script, nothing to resolve.
//   - Round 2 (conflict): both assistants rewrite the SAME title, so the report
//     names a pair the policy does not admit and the merge REFUSES with a
//     `ReconcileFault.Refused`: each pair's address, shape and class, and the
//     refusal envelope the cross-host hash is taken over. The visitor settles it.
//     Human-primacy: keeping yours drops both assistants' title edits and
//     re-derives the merge; handing the cell to an assistant names that side,
//     whose refused edit the merge re-asserts as script.
//
//  Honest scope: the branch trees are authored with the shipped `Apply.apply`;
//  the MERGE (the derivation, the refusal and its class, the re-asserted side)
//  is the real `Fuaran.UI.OpStream.Dag.Merge.DagReconcile`, not a client-side
//  re-creation.
// ============================================================================

open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types
open Fuaran.UI.OpStream.Dag.Merge

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

module Apply = Fuaran.UI.Ops.Apply

let private nid (s: string) : NodeId = NodeId s
let private wireStr (s: string) : PropValue = PropValue.Wire(JStr s)

// ─── The base app (the common ancestor – the visitor's own app) ──────────────

let private card (id: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private baseTree: Node<unit> =
  Fuaran.box
    "g-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Children =
          [ Fuaran.heading
              "g-title"
              { Level = 3
                Text = TextSource.Literal "Q3 board review" }
            card "g-rev" "Revenue" "£2,400,000"
            card "g-users" "Users" "18,204"
            Fuaran.callout
              "g-note"
              { Defaults.callout with
                  Heading = None
                  Body = TextSource.Literal "Draft – for review." }
            |> Node.withTone ToneVariant.Subdued ] }

// ─── Branch authoring (real ops) + the real merge engine ─────────────────────

let private applyAll (ops: TreeOp<unit> list) (tree: Node<unit>) : Node<unit> =
  (tree, ops)
  ||> List.fold (fun t op ->
    match Apply.apply op t with
    | Ok next -> next
    | Error _ -> t)

// ─── Scenario 1 – the clean merge (disjoint cells) ───────────────────────────

// Agent A ("make it executive"): formatting smartening of the SAME figure
// (£2,400,000 → £2.4M), never a change of fact. A deep edit of a leaf value,
// no change to g-root's child list.
let private cleanA: TreeOp<unit> list =
  [ TreeOp.UpdateProp(nid "g-rev-v", "Text", wireStr "£2.4M") ]

// Agent B ("add analytics"): appends new sibling cards AND smartens a
// DIFFERENT cell's formatting (18,204 → 18.2k) – both branches deep-edit,
// still fully disjoint from the leaf A touched.
let private cleanB: TreeOp<unit> list =
  [ TreeOp.UpdateProp(nid "g-users-v", "Text", wireStr "18.2k")
    TreeOp.InsertChild(nid "g-root", card "g-trend" "Trend" "▲ 12% MoM")
    TreeOp.InsertChild(nid "g-root", card "g-region" "Top region" "EMEA") ]

let private cleanATree = applyAll cleanA baseTree
let private cleanBTree = applyAll cleanB baseTree

// THE REAL POLICY: a fold over Core's conflict report. Disjoint cells ⇒ Ok.
let private cleanMerge: Result<Reconciled<unit>, ReconcileFault<unit>> =
  DagReconcile.reconcile baseTree cleanA cleanB

// ─── Scenario 2 – the conflict (both edit g-title) + a disjoint change each ──

let private conflictA: TreeOp<unit> list =
  [ TreeOp.UpdateProp(nid "g-title", "Text", wireStr "Executive summary")
    TreeOp.UpdateProp(nid "g-rev-v", "Text", wireStr "£2.4M") ]

let private conflictB: TreeOp<unit> list =
  [ TreeOp.UpdateProp(nid "g-title", "Text", wireStr "Analytics review")
    TreeOp.UpdateProp(nid "g-users-v", "Text", wireStr "18.2k")
    TreeOp.InsertChild(nid "g-root", card "g-trend" "Trend" "▲ 12% MoM") ]

let private conflictATree = applyAll conflictA baseTree
let private conflictBTree = applyAll conflictB baseTree

// THE REAL POLICY: same call, but the two branches collide on g-title, so the
// merge refuses with the refused pairs' envelope.
let private conflictMerge: Result<Reconciled<unit>, ReconcileFault<unit>> =
  DagReconcile.reconcile baseTree conflictA conflictB

let private conflicts: Refusal<unit> list =
  match conflictMerge with
  | Error(ReconcileFault.Refused cs) -> cs
  | _ -> []

/// The ops that are not one side of a refused pair (compared by canonical bytes).
let private withoutRefused (ops: TreeOp<unit> list) : TreeOp<unit> list =
  let refused =
    conflicts
    |> List.collect (fun c -> [ CJson.encodeOp c.Conflict.Left; CJson.encodeOp c.Conflict.Right ])
    |> Set.ofList

  ops |> List.filter (fun op -> not (Set.contains (CJson.encodeOp op) refused))

[<RequireQualifiedAccess>]
type private Resolution =
  | Yours
  | AgentA
  | AgentB

let private resolvedTitle (r: Resolution) : string =
  match r with
  | Resolution.Yours -> "Q3 board review"
  | Resolution.AgentA -> "Executive summary"
  | Resolution.AgentB -> "Analytics review"

// Resolution is a human choice OVER the refusal: keeping yours re-derives the
// merge with both assistants' contended edits dropped, so the title stays the
// visitor's; handing the cell to an assistant names that side, whose refused edit
// the merge re-asserts as script. Every other cell is derived as before.
let private conflictMerged (r: Resolution) : Result<Reconciled<unit>, ReconcileFault<unit>> =
  match r with
  | Resolution.Yours -> DagReconcile.reconcile baseTree (withoutRefused conflictA) (withoutRefused conflictB)
  | Resolution.AgentA -> DagReconcile.reconcileWith (Some ReconcileSide.A) baseTree conflictA conflictB
  | Resolution.AgentB -> DagReconcile.reconcileWith (Some ReconcileSide.B) baseTree conflictA conflictB

/// What the derivation recorded: the agreements and interleaves the fold
/// admitted, and the script (the only thing the merge stores).
let private derivationNote (id: string) (r: Reconciled<unit>) : Node<unit> list =
  [ Fuaran.text
      (id + "-derivation")
      (sprintf
        "Derived by the fold: %d agreed edit(s) applied once, %d parent(s) interleaved, %d op(s) re-asserted. The merge records a script of %d op(s); the tree is derived."
        r.Agreements
        r.Interleaves
        r.Reasserted
        (List.length r.Script))
    |> Node.withRole StyleRole.Caption
    Fuaran.codeBlock
      (id + "-script")
      "text"
      (match r.Script with
       | [] -> "script: [] (the fold needed no decision)"
       | ops -> "script: " + String.concat "; " (ops |> List.map CJson.encodeOp)) ]

// ─── View helpers ────────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Scenario =
  | Clean
  | Conflict

/// `accent` is "" (neutral) or "a" / "b" – tones the tile to match the
/// branch's colour in the DAG diagram.
let private appPaneAccented
  (id: string)
  (accent: string)
  (title: string)
  (badge: string option)
  (tree: Node<unit>)
  : Node<unit> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Heading = Some(TextSource.Literal title)
        Children =
          [ match badge with
            | Some b -> Fuaran.badge (id + "-badge") { Label = TextSource.Literal b }
            | None -> ()
            tree ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline
  |> Node.withTone (
    match accent with
    | "a" -> ToneVariant.Brand
    | "b" -> ToneVariant.Warning
    | _ -> ToneVariant.Default
  )

let private mergedPane
  (id: string)
  (title: string)
  (badge: string)
  (result: Result<Reconciled<unit>, ReconcileFault<unit>>)
  : Node<unit> list =
  match result with
  | Ok r ->
    derivationNote id r
    @ [ appPaneAccented (id + "-pane") "" title (Some badge) r.Tree ]
  | Error f ->
    [ Fuaran.callout
        (id + "-fault")
        { Defaults.callout with
            Body = TextSource.Literal(sprintf "%A" f) }
      |> Node.withTone ToneVariant.Critical ]

/// The bottom node's three states: waiting for the combine, contested (the
/// engine returned a conflict the visitor has not resolved yet), or landed.
[<RequireQualifiedAccess>]
type private DagState =
  | Pending
  | Clash
  | Merged

// The one diamond – base forks to A and B, which merge back. The bottom node
// tracks DagState: a translucent "?" while pending, a critical "!" with a
// "conflict" caption while contested, a success "✓" with a "merged" caption
// once landed. Edges are branch-toned (A brand, B warning) with arrowheads
// showing the direction of history; the two merge edges stay translucent only
// while pending. Drawn as a Fuaran `Drawing` node over theme tokens.

let private pt (x: float) (y: float) : DrawPoint = { X = x; Y = y }

let private paint (fill: string option) (stroke: string option) (strokeWidth: float option) (opacity: float option) =
  let bind v =
    v |> Option.map (fun x -> Binding.Static(Some x))

  { Defaults.drawStyle with
      Fill = bind fill
      Stroke = bind stroke
      StrokeWidth = bind strokeWidth
      Opacity = bind opacity }

let private dagDiamond (state: DagState) : Node<unit> =
  let merged = state <> DagState.Pending
  let colourA = "var(--fuaran-tone-brand-fg)"
  let colourB = "var(--fuaran-tone-warning-fg)"
  let pendingOpacity (pending: bool) = if pending then Some 0.4 else None

  let edge (colour: string) (pending: bool) (x1, y1, x2, y2) (arrow: (float * float) list) =
    [ Shape.Line(x1, y1, x2, y2, paint None (Some colour) (Some 2.5) (pendingOpacity pending))
      Shape.Polygon(arrow |> List.map (fun (x, y) -> pt x y), paint (Some colour) None None (pendingOpacity pending)) ]

  let node (x: float) (y: float) (tone: string) =
    Shape.Circle(
      x,
      y,
      14.0,
      paint
        (Some(sprintf "var(--fuaran-tone-%s-bg)" tone))
        (Some(sprintf "var(--fuaran-tone-%s-fg)" tone))
        (Some 2.0)
        None
    )

  let label (x: float) (y: float) (text: string) (colour: string) =
    Shape.Label(
      x,
      y,
      TextSource.Literal text,
      { paint (Some colour) None None None with
          FontSize = Some 11.0
          TextAnchor = Some TextAnchor.Middle }
    )

  let ink = "var(--fuaran-tone-default-fg)"

  let mergeTone, mergeMark, caption =
    match state with
    | DagState.Pending -> "default", "?", None
    | DagState.Clash -> "critical", "!", Some "conflict"
    | DagState.Merged -> "success", "✓", Some "merged"

  let shapes =
    edge colourA false (99.0, 31.0, 53.0, 71.0) [ 47.0, 76.0; 51.0, 68.4; 55.2, 73.2 ]
    @ edge colourB false (121.0, 31.0, 167.0, 71.0) [ 173.0, 76.0; 169.0, 68.4; 164.8, 73.2 ]
    @ edge colourA (not merged) (47.0, 94.0, 93.0, 134.0) [ 99.0, 139.0; 90.8, 136.2; 95.0, 131.4 ]
    @ edge colourB (not merged) (173.0, 94.0, 127.0, 134.0) [ 121.0, 139.0; 129.2, 136.2; 125.0, 131.4 ]
    @ [ node 110.0 22.0 "default"
        node 36.0 85.0 "brand"
        node 184.0 85.0 "warning"
        node 110.0 148.0 mergeTone
        label 110.0 26.0 "base" ink
        label 36.0 89.0 "A" ink
        label 184.0 89.0 "B" ink
        label 110.0 152.0 mergeMark (sprintf "var(--fuaran-tone-%s-fg)" mergeTone) ]
    @ (match caption with
       | Some c -> [ label 110.0 176.0 c (sprintf "var(--fuaran-tone-%s-fg)" mergeTone) ]
       | None -> [])

  Fuaran.drawingSpec
    "gi-dag"
    { Defaults.drawing with
        ViewBox =
          { MinX = 0.0
            MinY = 0.0
            Width = 220.0
            Height = 182.0 }
        Shapes = shapes
        Title = Some(TextSource.Literal "The merge DAG: base forks to A and B, which merge back")
        Description =
          Some(
            TextSource.Literal(
              match state with
              | DagState.Pending -> "The merge is pending."
              | DagState.Clash -> "The merge is contested: a conflict awaits your decision."
              | DagState.Merged -> "The merge has landed."
            )
          ) }

// ─── The page ────────────────────────────────────────────────────────────────

type private Model =
  { Scenario: Scenario
    Merged: bool
    Resolution: Resolution option }

[<RequireQualifiedAccess>]
type private Msg =
  | Switch of Scenario
  | Combine
  | Resolve of Resolution
  | NoOp

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Scenario = Scenario.Clean
    Merged = false
    Resolution = None },
  []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Switch s ->
    { Scenario = s
      Merged = false
      Resolution = None },
    []
  | Msg.Combine -> { model with Merged = true }, []
  | Msg.Resolve r -> { model with Resolution = Some r }, []
  | Msg.NoOp -> model, []

// Real detection: Core's report named g-title and the policy refused the pair.
let private titleConflict =
  conflicts |> List.exists (fun c -> c.Conflict.Address = "g-title")

let private live (n: Node<unit>) : Node<Msg> = n |> Node.mapMsg (fun () -> Msg.NoOp)

let private hbox (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children = children }

let private vbox (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Group
        Children = children }

let private choice (id: string) (on: bool) (label: string) (disabled: bool) (msg: Msg) : Node<Msg> =
  let spec =
    { Defaults.button<Msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg
        Disabled = (if disabled then Some(Binding.Static(Some true)) else None) }

  if on then
    Fuaran.secondaryButton id spec |> Exhibit.part "accent-outline"
  else
    Fuaran.secondaryButton id spec

let private banner (id: string) (tone: ToneVariant) (text: string) : Node<Msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Body = TextSource.Literal text }
  |> Node.withTone tone

let private honestyNotes =
  [ "Both rounds run the shipped reconciliation policy from the language tier over Core's conflict report – the very same function the server-side host runs, compiled into this page. Nothing about the merge is staged."
    "Round 1 derives a clean merge because the branches changed different cells; the fold composes them into one tree and the merge records an empty script. Round 2 is refused because both assistants rewrote the same title – Core's report names the pair, and the refusal carries its address, shape and class. Two edits that are byte-identical would instead be an agreement and apply once."
    "Human-primacy is the closing beat: your edit lives in the common ancestor both assistants forked from, so dropping the contended edits keeps it while the disjoint work merges around it. Handing the cell to an assistant names that side, and the merge re-asserts its edit as script. Your version survived two assistants."
    "Nothing here exists in a React app – there is no value to branch. This is the version-control face of the [app-is-a-value](#/pillar/value) story." ]

let private view (model: Model) : TreeView<Msg> =
  let aTree, bTree =
    match model.Scenario with
    | Scenario.Clean -> cleanATree, cleanBTree
    | Scenario.Conflict -> conflictATree, conflictBTree

  let scenarioTabs =
    hbox
      "gi-tabs"
      [ choice
          "gi-tab-clean"
          (model.Scenario = Scenario.Clean)
          "Round 1 · clean merge"
          false
          (Msg.Switch Scenario.Clean)
        choice
          "gi-tab-conflict"
          (model.Scenario = Scenario.Conflict)
          "Round 2 · a conflict"
          false
          (Msg.Switch Scenario.Conflict) ]

  let branchRow =
    hbox
      "gi-branch-row"
      [ live (appPaneAccented "gi-pane-a" "a" "Agent A · make it executive" (Some "branch A") aTree)
        live (appPaneAccented "gi-pane-base" "" "Base · your app" None baseTree)
        live (appPaneAccented "gi-pane-b" "b" "Agent B · add analytics" (Some "branch B") bTree) ]

  let mergeControls =
    hbox
      "gi-merge-controls"
      [ choice "gi-merge-btn" true "Combine the two branches" model.Merged Msg.Combine
        live (
          dagDiamond (
            if not model.Merged then
              DagState.Pending
            elif model.Scenario = Scenario.Conflict && titleConflict && model.Resolution = None then
              DagState.Clash
            else
              DagState.Merged
          )
        ) ]

  let cleanResult =
    match cleanMerge with
    | Ok _ ->
      vbox
        "gi-result"
        (banner
          "gi-result-banner"
          ToneVariant.Success
          "The merge derived a clean result – the branches touched different cells, so Core's report named nothing to decide and the fold composed them with nothing to resolve."
         :: (mergedPane "gi-clean" "Merged · B's analytics inside A's tightening" "derived" cleanMerge
             |> List.map live))
    | Error _ ->
      vbox "gi-result" [ banner "gi-result-banner" ToneVariant.Critical "Unexpected refusal on the clean round." ]

  let conflictResult =
    let chosen = defaultArg model.Resolution Resolution.Yours

    vbox
      "gi-result"
      [ yield
          banner
            "gi-result-banner"
            ToneVariant.Critical
            (if titleConflict then
               "⚠ Merge refused — both assistants rewrote the same title. Core's conflict report names that collision, a slot clash on the title's text, and the policy classes it a conflict rather than guessing; the disjoint changes still derive around it once you settle it."
             else
               "No conflict detected.")
        // The contended cell(s), straight from the refusal – real data, not
        // page prose – and the envelope the cross-host refusal hash covers.
        if titleConflict then
          yield
            vbox
              "gi-conflict-cells"
              [ yield!
                  conflicts
                  |> List.mapi (fun i c ->
                    Fuaran.badge
                      (sprintf "gi-conflict-chip-%d" i)
                      { Label =
                          TextSource.Literal(
                            sprintf "refused · %s · %A · %A" c.Conflict.Address c.Conflict.Shape c.Class
                          ) }
                    |> Node.withTone ToneVariant.Critical)
                yield Fuaran.codeBlock "gi-envelope" "json" ("envelope: " + DagReconcile.encodeEnvelope conflicts) ]
        yield
          Fuaran.box
            "gi-resolve"
            { Defaults.box with
                Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
                Role = BoxRole.Group
                Heading = Some(TextSource.Literal "Whose title wins?")
                Children =
                  [ yield
                      hbox
                        "gi-resolve-opts"
                        [ for r, key, label in
                            [ Resolution.Yours, "yours", "Keep yours · “Q3 board review”"
                              Resolution.AgentA, "a", "Take Agent A · “Executive summary”"
                              Resolution.AgentB, "b", "Take Agent B · “Analytics review”" ] ->
                            choice ("gi-resolve-" + key) (chosen = r) label false (Msg.Resolve r) ]
                    if model.Resolution = None then
                      yield
                        Fuaran.text
                          "gi-primacy-note"
                          "Human-primacy is the default: keeping yours drops both assistants' title edits and re-derives the merge, so your version (it lives in the common ancestor both assistants forked from) survives unless you hand the cell over."
                        |> Node.withRole StyleRole.Caption ] }
        yield!
          mergedPane "gi-conflict" "Merged · conflict resolved" "resolved" (conflictMerged chosen)
          |> List.map live ]

  let resultBlock =
    if not model.Merged then
      []
    else
      match model.Scenario with
      | Scenario.Clean -> [ cleanResult ]
      | Scenario.Conflict -> [ conflictResult ]

  Exhibit.frameTree
    "gi"
    "Git for Interfaces"
    (Exhibit.ledeTree
      "px-lede-gi"
      "Two assistants worked on the same app in parallel, on separate branches. Combine their work – a real merge, derived as a fold, lands both changes, and when they collide, you decide, with your own edit winning by default.")
    ([ scenarioTabs; branchRow; mergeControls ] @ resultBlock)
    (Exhibit.honestyMarkdownTree "px-honesty-gi" "A real merge, not a mock-up" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
