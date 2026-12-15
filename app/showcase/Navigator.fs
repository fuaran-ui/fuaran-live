module Fuaran.Showcase.Navigator

// ============================================================================
//  The Navigator – edit a running app through its own wire format.
//  Pillar: "the machine can see the UI".
//
//  Every other page here shows you that a Fuaran app IS data. This one lets you
//  move around inside one and change it, and shows you the change as the bytes
//  it actually is. Walk the tree with a cursor, retitle a button, resize a
//  heading, undo – and beside each action, the `TreeOp` it emitted, in canonical
//  wire JSON. What you did, as data.
//
//  Three things are worth saying plainly, because they are the whole point:
//
//    1. **A walk emits nothing.** The cursor is a PROJECTION over the tree – a
//       path of ids, re-resolved against the current tree on every render. It
//       holds no index, no ordinal, and no captured node, so it survives an edit
//       that reshapes the tree around it. Moving the cursor is not a mutation
//       and there is no op to show for it; the page says so rather than
//       inventing one.
//    2. **An edit is an op, and only an op.** Nothing on this page edits a tree
//       by hand. Each edit builds a `TreeOp`, hands it to the SHIPPED apply
//       engine (`Fuaran.UI.Ops.Apply`), and takes the result – so the bytes you
//       are shown are the bytes that moved.
//    3. **Undo is not an op either.** The log is the truth; undo REPLAYS the log
//       from the base tree up to an earlier position. There is no inverse
//       operation to compose and nothing to get wrong – the same reason the
//       playground's op log can scrub.
//
//  Honest scope: this page composes the shipped substrate – the traversal
//  surface (`Introspect`), the apply engine, the canonical encoder, and the
//  source projector – on a CANNED tree, with no key and no session. The
//  playground's Navigator adds what genuinely needs a live session: a
//  schema-DERIVED property panel over every field of every kind, the structural
//  insert/move/remove palette, the accessibility walk, and re-prompting from the
//  cursor. Those are one click away at the bottom of this page; nothing here
//  imitates them.
//
//  The WALK, though, is not imitated either – it is the same code. `Cursor` is
//  the session-free module the playground's Navigator tab also drives, linked
//  into this project because it depends on the typed tree and the traversal
//  surface and on nothing else. This page carried a hand-mirrored copy of those
//  semantics until Phase 744; there is now one definition, so the two entries
//  cannot disagree about what "next" means.
// ============================================================================

open Fable.Core
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types

module Introspect = Fuaran.UI.Ops.Introspect
module Apply = Fuaran.UI.Ops.Apply
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module Projection = Fuaran.Live.Projection
module Cursor = Fuaran.Live.Cursor

// ─── the canned tree (19 nodes across the common kinds) ──────────────────────

let private lit (s: string) : TextSource = TextSource.Literal s

let private kpi (id: string) (label: string) (value: float) (fmt: CellFormat) (tone: ToneVariant) : Node<unit> =
  Fuaran.metric
    id
    { Defaults.metric with
        Label = lit label
        Value = Binding.Static(Some value)
        Format = fmt }
  |> Node.withTone tone

let private detailCard (id: string) (heading: string) (body: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(lit heading)
        Children = [ Fuaran.markdown (id + "-body") body ] }

/// The app the cursor walks. Deliberately ordinary — a release-readiness board
/// of the sort anyone has seen — so that what is remarkable is the WALK, not the
/// app. Eighteen nodes across seven kinds, deep enough that the cursor's
/// parent/first-child moves have somewhere to go.
let private baseTree: Node<unit> =
  Fuaran.box
    "nv-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Children =
          [ Fuaran.heading
              "nv-title"
              { Defaults.heading with
                  Level = 3
                  Text = lit "Release readiness — build 4120" }
            Fuaran.markdown
              "nv-intro"
              "Cut from `main` this morning. Sign-off needs coverage above 80% and no open blockers."
            Fuaran.box
              "nv-kpis"
              { Defaults.box with
                  Layout = LayoutMode.Grid(3, None, Some 10)
                  Role = BoxRole.Group
                  Children =
                    [ kpi "nv-kpi-coverage" "Coverage" 0.842 (CellFormat.Percent(Some 1, None)) ToneVariant.Success
                      kpi "nv-kpi-open" "Open blockers" 2.0 CellFormat.None ToneVariant.Warning
                      kpi "nv-kpi-latency" "p95 latency (ms)" 184.0 CellFormat.None ToneVariant.Default ] }
            Fuaran.callout
              "nv-risk"
              { Defaults.callout with
                  Heading = Some(lit "Two blockers still open")
                  Body = lit "Both sit in the importer. Neither is a regression; both are new-feature gaps." }
            |> Node.withTone ToneVariant.Warning
            Fuaran.box
              "nv-detail"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
                  Role = BoxRole.Group
                  Children =
                    [ detailCard "nv-card-tests" "Tests" "1,284 passing · 0 failing · 3 skipped."
                      detailCard "nv-card-docs" "Docs" "Changelog written. Migration note still a stub." ] }
            Fuaran.box
              "nv-facts"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.fact "nv-fact-branch" "Branch" "release/4120"
                      Fuaran.fact "nv-fact-window" "Window" "Thu 14:00–16:00 UTC" ] }
            Fuaran.progress
              "nv-progress"
              { Defaults.progress with
                  Fraction = Binding.Static(Some 0.72)
                  Label = Some(lit "Sign-off checklist") }
            |> Node.withTone ToneVariant.Brand
            Fuaran.primaryButton
              "nv-cta"
              { Defaults.button with
                  Label = lit "Request sign-off" } ] }

// ─── the cursor ──────────────────────────────────────────────────────────────
//
// There is nothing here, and that is the point. The cursor — the path-of-ids
// state, the DFS next/prev, parent/first-child, the end-stop rule and the
// re-resolution fallback — is `Fuaran.Live.Cursor`, aliased as `Cursor` above
// and linked into this project. This page used to restate all of it; see that
// module's header for the semantics, which are now written down exactly once.

// ─── the op log (the log is the truth; undo replays a prefix) ────────────────

/// The two edits the guided sequence performs, as the ops they are. Both are
/// `UpdateProp` — the same op the playground's property panel emits when you
/// commit a field — addressed by id and carrying a canonical wire value.
let private labelOp: TreeOp<unit> =
  TreeOp.UpdateProp(NodeId "nv-cta", "Label", PropValue.Wire(JStr "Ship build 4120"))

let private sizeOp: TreeOp<unit> =
  TreeOp.UpdateProp(NodeId "nv-title", "Level", PropValue.Wire(JInt 1))

/// Fold the SHIPPED apply engine over a prefix of the log. This is the whole of
/// undo: there is no inverse op to compose, so there is nothing to get wrong.
let private treeAfter (ops: TreeOp<unit> list) : Node<unit> =
  (baseTree, ops)
  ||> List.fold (fun tree op ->
    match Apply.apply op tree with
    | Ok next -> next
    | Error _ -> tree)

// ─── the guided sequence ─────────────────────────────────────────────────────

/// What a step DOES to the log, and what it therefore has to show. `Move` is the
/// honest odd one out: it changes the cursor and emits nothing.
type private StepAction =
  | Move of (Node<unit> -> Cursor.NavCursor -> Cursor.NavCursor)
  | Emit of TreeOp<unit>
  | Undo
  | Project

type private Step =
  {
    Title: string
    Say: string
    Action: StepAction
    /// The op count the log sits at once this step has run — so the page can
    /// derive the tree for any step without replaying the UI.
    LogAt: int
    /// The id the cursor should be on when the step runs.
    At: string
  }

let private steps: Step list =
  [ { Title = "Walk"
      Say =
        "Step the cursor through the tree in DFS pre-order. The cursor is a path of ids re-resolved against the current tree on every render — it holds no index and no captured node. Nothing is emitted, because nothing changed."
      Action = Move Cursor.next
      LogAt = 0
      At = "nv-root" }
    { Title = "Edit a label"
      Say =
        "Retitle the call-to-action. The panel does not reach into the tree — it builds an UpdateProp addressed by id, carrying the new value in canonical wire form, and hands it to the apply engine."
      Action = Emit labelOp
      LogAt = 1
      At = "nv-cta" }
    { Title = "Edit a size"
      Say =
        "Promote the heading from level 3 to level 1. Same op, different field: the value is an integer this time, coerced by the field's own spec rather than by anything this page knows."
      Action = Emit sizeOp
      LogAt = 2
      At = "nv-title" }
    { Title = "Undo"
      Say =
        "Drop back one position in the log. Undo is not an op — the tree is REPLAYED from the base up to the earlier position, so there is no inverse to compose and nothing to get wrong."
      Action = Undo
      LogAt = 1
      At = "nv-title" }
    { Title = "Projection sync"
      Say =
        "The same tree, projected as source in three host languages at once. Move the cursor and every pane follows it — the projections are re-derived from the current tree, and the focused node is highlighted in each."
      Action = Project
      LogAt = 1
      At = "nv-cta" } ]

let private stepCount = List.length steps

/// The whole log, in order. Undo/redo is a position in it, never an inverse op.
let private fullLog = [ labelOp; sizeOp ]

let private maxOps = List.length fullLog

/// The log truncated to `n` applied ops — the only thing the tree is derived
/// from, so a position is all the page ever has to hold.
let private logAfter (n: int) : TreeOp<unit> list =
  fullLog |> List.truncate (max 0 (min maxOps n))

// ─── the page's state ────────────────────────────────────────────────────────

/// `Done` is how many guided steps have run (0 = nothing yet); free play begins
/// once every step has. `LogPos` is how many ops of the log are applied, held
/// SEPARATELY on purpose: the guided sequence's positions are not monotonic (it
/// applies two ops then undoes one), so stepping the rail backwards would not
/// undo the log. Free play scrubs `LogPos` directly.
type private Model =
  { Done: int
    LogPos: int
    Cursor: Cursor.NavCursor }

[<RequireQualifiedAccess>]
type private Msg =
  | RunStep
  | Reset
  | Walk of string
  | Jump of string
  | LogBack
  | LogForward
  | NoOp

/// The one DOM effect: outline the focused node in the page's preview.
[<RequireQualifiedAccess>]
type private NavEffect = Outline of nodeId: string

let private treeOf (model: Model) : Node<unit> = treeAfter (logAfter model.LogPos)

let private liveOf (model: Model) : Node<unit> * Cursor.NavCursor =
  let tree = treeOf model
  tree, Cursor.reresolve tree (Some model.Cursor)

let private focusOf (model: Model) : string =
  let tree, live = liveOf model
  Cursor.focusedId live |> Option.map Cursor.idText |> Option.defaultValue tree.Id

/// Every step re-outlines: the cursor or the tree may have moved, and the
/// preview's elements are what carry the ids.
let private outlined (model: Model) : Model * Step<Msg, NavEffect> list =
  model, [ Do(NavEffect.Outline(focusOf model)) ]

let private initial: Model =
  { Done = 0
    LogPos = 0
    Cursor = Cursor.atRoot baseTree }

let private init (_flags: string) : Model * Step<Msg, NavEffect> list = outlined initial

let private motion (name: string) : Node<unit> -> Cursor.NavCursor -> Cursor.NavCursor =
  match name with
  | "prev" -> Cursor.prev
  | "parent" -> Cursor.parent
  | "first-child" -> Cursor.firstChild
  | _ -> Cursor.next

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, NavEffect> list =
  let tree, live = liveOf model

  match msg with
  | Msg.RunStep when model.Done < stepCount ->
    let s = steps[model.Done]

    let next =
      match s.Action with
      | Move f -> f tree live
      | _ -> Cursor.jumpToText tree live s.At

    outlined
      { Done = model.Done + 1
        LogPos = s.LogAt
        Cursor = next }
  | Msg.RunStep -> model, []
  | Msg.Reset -> outlined initial
  | Msg.Walk name ->
    outlined
      { model with
          Cursor = motion name tree live }
  | Msg.Jump id ->
    outlined
      { model with
          Cursor = Cursor.jumpToText tree live id }
  | Msg.LogBack ->
    outlined
      { model with
          LogPos = max 0 (model.LogPos - 1) }
  | Msg.LogForward ->
    outlined
      { model with
          LogPos = min maxOps (model.LogPos + 1) }
  | Msg.NoOp -> model, []

// ─── the outline in the live preview (an effect, after paint) ────────────────

/// Outline the rendered element the cursor is on, via the `data-fuaran-node-id`
/// attribute the renderer already emits. Scoped to this page's preview so the
/// wire-JSON panel is never mistaken for the tree. An id with no rendered
/// element is normal, not an error.
[<Emit("""(function(id){
  try {
    var scope = document.querySelector('[data-nv-preview]');
    if (!scope) { return false; }
    var all = scope.querySelectorAll('[data-fuaran-node-id]');
    for (var i = 0; i < all.length; i++) { all[i].classList.remove('nv-focus'); }
    if (!id) { return false; }
    var esc = String(id).split('\\').join('\\\\').split('"').join('\\"');
    var el = scope.querySelector('[data-fuaran-node-id="' + esc + '"]');
    if (!el) { return false; }
    el.classList.add('nv-focus');
    if (el.scrollIntoView) { el.scrollIntoView({ block: 'nearest', inline: 'nearest' }); }
    return true;
  } catch (e) { return false; }
})($0)""")>]
let private highlight (nodeId: string) : bool = jsNative

// Two animation frames: the first lands after React commits the stage, the
// second after the browser has laid it out.
[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private handle (eff: NavEffect) : Handled<Msg> =
  match eff with
  | NavEffect.Outline id ->
    { Invocation =
        { Kind = "navigator/outline"
          Args = Some id
          Destination = Local }
      Perform = fun _ -> Signal(fun () -> afterPaint (fun () -> highlight id |> ignore)) }

// ─── the three source projections ────────────────────────────────────────────

/// The three the feature is FOR — "walk the tree, watch the source in three
/// languages". The Rosetta page projects all nine; three is the number that
/// still reads as code beside a walk rather than as a wall.
let private shownTargets =
  [ Projection.Target.TypeScript, "TypeScript", "ts"
    Projection.Target.Python, "Python", "py"
    Projection.Target.FSharp, "F#", "fs" ]

let private text (id: string) (attr: string) (body: string) : Node<Msg> =
  Fuaran.text id body |> Node.withExtraAttribute attr "true"

/// One projection pane: the projected text as three runs, the middle one the
/// construct the cursor's node maps to.
let private projectionPane
  (target: Projection.Target)
  (label: string)
  (key: string)
  (wire: string)
  (idPath: string list)
  : Node<Msg> =
  let projected = Projection.projectSpans target wire
  let pid (part: string) = "nvp-proj-" + key + "-" + part

  let code =
    match Projection.spanForPath projected idPath with
    | Some span ->
      [ Fuaran.text (pid "head") (projected.Text.Substring(0, span.Start))
        text (pid "hit") "data-nv-proj-hit" (projected.Text.Substring(span.Start, span.Length))
        Fuaran.text (pid "tail") (projected.Text.Substring(span.Start + span.Length)) ]
    | None -> [ Fuaran.text (pid "all") projected.Text ]

  Fuaran.box
    (pid "pane")
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 4)
        Children =
          [ text (pid "lang") "data-nv-proj-lang" label
            Fuaran.box (pid "code") { Defaults.box with Children = code }
            |> Node.withExtraAttribute "data-nv-proj-code" "true" ] }

// ─── the page ────────────────────────────────────────────────────────────────

let private button (id: string) (label: string) (enabled: bool) (msg: Msg) : Node<Msg> =
  Fuaran.secondaryButton
    id
    { Defaults.button with
        Label = TextSource.Literal label
        Disabled = (if enabled then None else Some(Binding.Static(Some true)))
        OnClick = Action.dispatch msg }

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Children = children }

let private column (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Children = children }

/// `StepAction` carries a function in `Move`, so it has no structural equality —
/// ask by pattern, not by `=`.
let private isProject (s: Step) =
  match s.Action with
  | Project -> true
  | _ -> false

/// What the current (or last-run) step emitted.
let private emittedPanel (lastStep: Step option) : Node<Msg> =
  let body =
    match lastStep with
    | None ->
      text "nvp-emit-none" "data-nv-emit-none" "Nothing yet — run the first step. The cursor starts on the root."
    | Some s ->
      match s.Action with
      | Move _ ->
        text
          "nvp-emit-none"
          "data-nv-emit-none"
          "No op. A walk changes where you are looking, not what is there — the cursor is a projection over the tree, so there is nothing to emit and this panel says so rather than inventing something."
      | Undo ->
        text
          "nvp-emit-none"
          "data-nv-emit-none"
          "No op. Undo replays the log from the base tree to the earlier position; the dropped op is simply not applied. The log is the truth, so undo needs no inverse."
      | Project -> text "nvp-emit-none" "data-nv-emit-none" "No op. Projecting reads the tree; it never writes to it."
      | Emit op ->
        Fuaran.codeBlockSpec
          "nvp-emit-code"
          { Defaults.codeBlock with
              Language = "json"
              Code = CJson.encodeOp op }

  Exhibit.panelTree "nvp-emit" "What you did, as data" "" [ body ]

/// The guided rail: each step, marked done, now, or to come.
let private rail (model: Model) : Node<Msg> =
  column
    "nvp-rail"
    [ for i in 0 .. stepCount - 1 ->
        let s = steps[i]

        let state =
          if i < model.Done then "done"
          elif i = model.Done then "now"
          else "todo"

        Fuaran.box
          (sprintf "nvp-step-%d" i)
          { Defaults.box with
              Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 2)
              Children =
                [ text (sprintf "nvp-step-title-%d" i) "data-nv-step-title" (sprintf "%d. %s" (i + 1) s.Title)
                  Fuaran.text (sprintf "nvp-step-say-%d" i) s.Say ] }
        |> Node.withExtraAttribute "data-nv-step" state ]

let private view (model: Model) : TreeView<Msg> =
  let tree, live = liveOf model
  let ops = logAfter model.LogPos
  let focus = focusOf model
  let idx, total = Cursor.position tree live
  let freePlay = model.Done >= stepCount
  let lastStep = if model.Done = 0 then None else Some steps[model.Done - 1]

  let controls =
    row
      "nvp-controls"
      [ if not freePlay then
          Fuaran.primaryButton
            "nvp-run"
            { Defaults.button with
                Label = TextSource.Literal(sprintf "Run step %d — %s" (model.Done + 1) steps[model.Done].Title)
                OnClick = Action.dispatch Msg.RunStep }
        else
          text "nvp-freeplay" "data-nv-freeplay" "Free play — the tree is yours."
        button "nvp-reset" "Start over" true Msg.Reset ]

  // Free play: the walk, the two edits, undo.
  let freeControls =
    column
      "nvp-free"
      [ row
          "nvp-free-walk"
          [ text "nvp-free-walk-label" "data-nv-free-label" "Walk"
            button "nvp-prev" "◀ prev" true (Msg.Walk "prev")
            button "nvp-next" "next ▶" true (Msg.Walk "next")
            button "nvp-parent" "▲ parent" true (Msg.Walk "parent")
            button "nvp-first-child" "▼ first child" true (Msg.Walk "first-child") ]
        row
          "nvp-free-log"
          [ text "nvp-free-log-label" "data-nv-free-label" "Log"
            button "nvp-undo" "← undo" (model.LogPos > 0) Msg.LogBack
            button "nvp-redo" "redo →" (model.LogPos < maxOps) Msg.LogForward
            text
              "nvp-free-count"
              "data-nv-free-count"
              (sprintf "%d op%s applied" (List.length ops) (if List.length ops = 1 then "" else "s")) ] ]

  // The breadcrumb + position readout.
  let breadcrumb =
    row
      "nvp-crumbs"
      ([ for id in live.Path ->
           let label = Cursor.idText id

           (if label = focus then
              Fuaran.primaryButton
            else
              Fuaran.tertiaryButton)
             ("nvp-crumb-" + label)
             { Defaults.button with
                 Label = TextSource.Literal label
                 OnClick = Action.dispatch (Msg.Jump label) } ]
       @ [ text "nvp-pos" "data-nv-pos" (sprintf "node %d of %d" idx total) ])

  let preview =
    Fuaran.box
      "nvp-preview"
      { Defaults.box with
          Children = [ tree |> Node.mapMsg (fun () -> Msg.NoOp) ] }
    |> Node.withExtraAttribute "data-nv-preview" "true"

  let nodePanel =
    let json =
      Cursor.focusedNode tree live
      |> Option.map CJson.encodeNode
      |> Option.defaultValue "{}"

    Exhibit.panelTree
      "nvp-node"
      "The focused node, as wire JSON"
      ""
      [ Fuaran.codeBlockSpec
          "nvp-node-code"
          { Defaults.codeBlock with
              Language = "json"
              Code = json } ]

  let projections =
    let wire = CJson.encodeNode tree

    Exhibit.panelTree
      "nvp-projs"
      "The same tree as source, in three host languages — following the cursor"
      ""
      [ Fuaran.box
          "nvp-projs-row"
          { Defaults.box with
              Layout = BoxLayout.Grid(3, Some "repeat(3, minmax(0, 1fr))", Some 12)
              Children = [ for t, label, key in shownTargets -> projectionPane t label key wire (Cursor.pathText live) ] }
        |> Node.withExtraAttribute "data-nv-projs-row" "true" ]

  let showProjections = freePlay || (lastStep |> Option.exists isProject)

  let handoff =
    Exhibit.panelTree
      "nvp-handoff"
      "Now do it to an app you just made"
      "This tree was canned so the page needs no key. The playground's Navigator is the same walk over an app a model just emitted for you — and it adds what genuinely needs a live session: a property panel DERIVED from the schema (every field of every kind, validator-gated on commit), a structural palette that inserts, moves and removes nodes, an accessibility walk, and re-prompting from wherever the cursor is."
      [ Fuaran.link "nvp-door" (Pillars.playgroundOrigin + "#navigator") "Open the Navigator in the playground →" ]

  let stage =
    Fuaran.box
      "nvp-stage"
      { Defaults.box with
          Layout = BoxLayout.Grid(2, Some "minmax(0, 3fr) minmax(0, 2fr)", Some 16)
          Children =
            [ column
                "nvp-left"
                [ breadcrumb
                  preview
                  if freePlay then
                    freeControls ]
              column "nvp-right" [ emittedPanel lastStep; nodePanel ] ] }
    |> Node.withExtraAttribute "data-nv-stage" "true"

  Exhibit.frameTree
    "navigator"
    "The Navigator"
    (Exhibit.ledeTree
      "px-lede-navigator"
      "Edit a running app through its own wire format. Walk it with a cursor, retitle a button, resize a heading, undo — and watch each action turn into the operation it actually is, in canonical bytes. No key, no server: the tree is right here.")
    [ rail model
      controls
      stage
      if showProjections then
        projections
      handoff ]
    (Exhibit.honestyMarkdownTree
      "px-honesty-navigator"
      "What is real here"
      [ "The cursor, the two edits, undo and the projections all run the shipped substrate compiled into this page: the traversal surface for the walk, the apply engine for every edit, the canonical encoder for every byte shown, and the source projector for the three panes."
        "Nothing here edits a tree by hand. Both edits are UpdateProp ops addressed by id; the values are coerced by each field's own spec, not by this page."
        "Undo replays the log from the base tree rather than applying an inverse — which is why it cannot drift from the log it is scrubbing."
        "The tree is canned and the edit set is fixed at two, because this page takes no key and calls nothing. The schema-derived property panel over every field, the structural insert/move/remove palette and the accessibility walk are the playground's, and are not reproduced here."
        "Walking a structure a machine can read, and changing it by naming ids rather than pointing at pixels, is the [machine-can-see-the-UI](#/pillar/machine) story at its most direct." ])
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NavEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
