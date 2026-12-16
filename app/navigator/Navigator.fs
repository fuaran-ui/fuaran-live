module Fuaran.Live.Navigator

// ============================================================================
//  The Navigator — a cursor over the session's live tree, walked with buttons
//  or with the arrow keys. (The single-key bindings that collided with typing
//  in the property fields were retired on 2026-07-30; since Phase 3185 the
//  keyboard is the container's bounded key actions, which never fire from
//  inside a field.)
//
//  The playground already shows you the tree three ways: rendered (the live
//  preview), as canonical wire JSON (the inspector), and as builder source (the
//  output projection). The Navigator adds the fourth: a WALK. Next/prev step the
//  tree in DFS pre-order, parent/first-child move vertically, a breadcrumb shows
//  the path from the root, and the node the cursor is on is outlined in place in
//  the rendered preview via its `data-fuaran-node-id` attribute.
//
//  The cursor is a PROJECTION over the session tree, never a copy of it — the
//  session stays the single source of truth, and every derived value (the DFS
//  order, the path, the node card) is recomputed from the current tree on each
//  render.
//
//  The card is no longer read-only: it carries a schema-DERIVED property panel
//  (`PropertyEditor`), and committing a field emits a `TreeOp` through the
//  public apply engine, validator-gated before the session sees it. Nothing in
//  this module edits a tree by hand — the only way a byte moves is an op. The
//  panel's whole field set comes from the introspection + schema surfaces, so a
//  `NodeKind` added to the language is editable here with no edit to this file.
//
//  The cursor is ID-ADDRESSED THROUGHOUT, never positional. Its whole state is a
//  path of `NodeId`s from the root to the focused node; there is no index, no
//  DFS ordinal, and no captured `Node` anywhere in it. That is what makes it
//  survive a tree replacement: after a `ReplaceRoot` or an op batch, the stored
//  path is RE-RESOLVED against the new tree (`reresolve`), and a focused node
//  that no longer exists falls back to the deepest surviving ancestor on its
//  path — root in the worst case. A positional cursor would silently land on a
//  different node instead, which is exactly the failure the identity rule exists
//  to prevent.
//
//  The cursor itself lives in `Cursor.fs` and is `open`ed below — a
//  session-free module with no key store, no effect ports and no React, so the
//  zero-egress showcase can link the SAME walk this tab drives rather than
//  mirroring it. This module is the tab: its model, messages and pure update,
//  the view as a Fuaran tree, and the two effects its host runs (the preview
//  highlight and the op-log download).
// ============================================================================


open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types
// The walk itself — path-of-ids state, DFS next/prev, parent/first-child,
// end-stop, re-resolution. `open`ed rather than qualified so every call site
// below reads exactly as it did when the cursor lived in this file.
open Fuaran.Live.Cursor

module Introspect = Fuaran.UI.Ops.Introspect
module Canon = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// The host's effect seam, bound to the browser implementation exactly as the
/// shell binds it. The export itself takes the `EffectPorts` INTERFACE
/// (`OpLog.download`), so the seam is intact and a different host swaps its own;
/// this binding only picks the default for the pane the browser mounts.
let private effects = Byok.browserEffectPorts

// ─── the read-only node card ─────────────────────────────────────────────────

/// The focused node stripped to ITSELF — children and the state-slot subtrees
/// removed — so the card's canonical-JSON summary describes one node rather
/// than dumping its whole subtree. Read-only: this shallow copy is never fed
/// back into the session.
let private shallow (node: Node<obj>) : Node<obj> =
  let kind = Introspect.withChildren node.Kind [] |> Option.defaultValue node.Kind

  { node with
      Kind = kind
      State =
        node.State
        |> Option.map (fun s ->
          { s with
              OnLoading = None
              OnEmpty = None }) }

/// The node's own properties as canonical wire JSON, pretty-printed — the
/// summary the card shows. The wire format is the honest description of a node,
/// so the card reports it rather than inventing a second vocabulary.
let propSummary (node: Node<obj>) : string =
  try
    Session.prettyJson (Canon.encodeNode (shallow node))
  with _ ->
    "– this node's properties could not be projected to wire JSON –"

// ─── rendered-node highlight (the only DOM touch in this module) ─────────────

/// Outline the rendered element carrying `nodeId` and bring it into view
/// WITHIN the preview's own scroll box, clearing the outline from every other
/// rendered node first. Scoped to the live-preview container so a tree rendered
/// elsewhere on the page (a transcript panel) is never mistaken for the session
/// tree. Returns whether an element was found — an id with no rendered element
/// is normal (a node inside a collapsed disclosure, say), not an error.
///
/// Deliberately NOT `scrollIntoView`: that scrolls every scrollable ancestor
/// including the viewport, so each cursor step yanked the whole page toward the
/// preview (reported 2026-07-30). Only the nearest scrollable ancestor below
/// the document is adjusted; the page never moves.
// The id escaping is `split`/`join` rather than a regex `replace` deliberately:
// the replacement pattern would be `$&`, and `$` is the Emit macro's own
// placeholder sigil — an escape that reads fine and expands wrongly is not worth
// the two characters it saves.
[<Emit("""(function(id, scopeSel){
  try {
    var all = document.querySelectorAll('[data-fuaran-node-id]');
    for (var i = 0; i < all.length; i++) { all[i].classList.remove('fl-nav-focus'); }
    if (!id) { return false; }
    var scope = document.querySelector(scopeSel) || document;
    var esc = String(id).split('\\').join('\\\\').split('"').join('\\"');
    var el = scope.querySelector('[data-fuaran-node-id="' + esc + '"]');
    if (!el) { return false; }
    el.classList.add('fl-nav-focus');
    var sc = el.parentElement;
    while (sc && sc !== document.body && sc !== document.documentElement) {
      var cs = getComputedStyle(sc);
      if ((cs.overflowY === 'auto' || cs.overflowY === 'scroll') && sc.scrollHeight > sc.clientHeight) { break; }
      sc = sc.parentElement;
    }
    if (sc && sc !== document.body && sc !== document.documentElement) {
      var cr = sc.getBoundingClientRect();
      var er = el.getBoundingClientRect();
      if (er.top < cr.top) { sc.scrollTop += er.top - cr.top; }
      else if (er.bottom > cr.bottom) { sc.scrollTop += Math.min(er.bottom - cr.bottom, er.top - cr.top); }
    }
    return true;
  } catch (e) { return false; }
})($0, $1)""")>]
let private highlight (nodeId: string) (scopeSelector: string) : bool = jsNative

/// The page's slot the session tree is drawn in (Phase 2078).
[<Literal>]
let PreviewSlot = "fl-preview-tree"

/// The page's slot Run mode draws the running app in, in the preview's place.
[<Literal>]
let RunSlot = "fl-run-app"

/// The CSS selector of the live-preview container the highlight is scoped to:
/// the slot the page draws the session tree in, or Run mode's in its place.
/// (A literal, so `test/previewReaderScope.test.ts` reads it from the source.)
let previewScope =
  "[data-fuaran-node-id='fl-preview-tree'], [data-fuaran-node-id='fl-run-app']"

// ─── the tab's state ─────────────────────────────────────────────────────────
//
// The cursor is the only state that survives a focus move, together with `Held`
// (carrying a node while you walk to its new parent IS the pick-up/drop
// interaction, so it is cleared by a drop or by Cancel, never by the walk).
// Everything else here is keyed to the node it was entered on: `FocusKey` names
// that node, and a view of a different focus reads that state as reset — the
// property drafts, the last refusal, the placement and kind choices, an armed
// removal. So a draft or an armed removal can never be committed against a node
// the user has since left, whether the cursor moved or an edit moved it.

type Model =
  { Stored: NavCursor option
    Held: string option
    FocusKey: string
    PaletteOpen: bool
    PlacementSel: string
    KindSel: string
    RemoveArmed: bool
    StructuralError: string option
    Drafts: Map<string, string>
    Failure: (string * string) option }

let init: Model =
  { Stored = None
    Held = None
    FocusKey = ""
    PaletteOpen = false
    PlacementSel = ""
    KindSel = ""
    RemoveArmed = false
    StructuralError = None
    Drafts = Map.empty
    Failure = None }

/// One step of the walk.
[<RequireQualifiedAccess>]
type Motion =
  | Parent
  | Prev
  | Next
  | FirstChild
  | Root

[<RequireQualifiedAccess>]
type Msg =
  | Walk of Motion
  | Jump of nodeId: string
  // the property panel
  | SetDraft of key: string * text: string
  | ApplyDrafts of group: string
  | CommitValue of key: string * value: string
  // the structural panel
  | TogglePalette
  | SetPlacement of string
  | SetKind of string
  | Insert
  | PickUpOrDrop
  | Nudge of int
  | Remove
  | CancelRemove
  | Cancel
  // the history row
  | Undo
  | Redo
  | Download
  // the site view, folded by the host
  | Site of SiteView.Msg

/// What the tab asks of its host. `Edited` hands back the post-op session,
/// the one channel a property commit, a structural edit and an undo share, so
/// every other pane follows each of them alike.
[<RequireQualifiedAccess>]
type Effect =
  | Edited of Session.SessionState
  | DownloadLog
  | Site of SiteView.Msg

/// The cursor as it stands against the session's tree right now.
let private cursorOf (model: Model) (session: Session.SessionState) : NavCursor option =
  session.Tree |> Option.map (fun root -> reresolve root model.Stored)

/// The focused node's id, as text (`""` with no tree).
let private focusKeyOf (model: Model) (session: Session.SessionState) : string =
  cursorOf model session |> Option.map focusedText |> Option.defaultValue ""

/// The model as the current focus sees it: state entered on another node is
/// read as reset.
let private current (model: Model) (session: Session.SessionState) : Model =
  let key = focusKeyOf model session

  if model.FocusKey = key then
    model
  else
    { model with
        FocusKey = key
        PaletteOpen = model.PaletteOpen
        PlacementSel = ""
        KindSel = ""
        RemoveArmed = false
        StructuralError = None
        Drafts = Map.empty
        Failure = None }

/// The cursor's id-path, root first (`[]` with no tree): what the Source card
/// highlights.
let cursorPath (model: Model) (session: Session.SessionState) : string list =
  cursorOf model session |> Option.map pathText |> Option.defaultValue []

// ─── the structural destination ──────────────────────────────────────────────
//
// Where an insertion would land: inside the focused node when it takes
// children, otherwise beside it under its parent — the reading of "insert here"
// that is useful at a leaf, which is where the cursor mostly is. The placement
// choice overrides the second half of that answer; `PlacementSel` empty means
// "whatever the cursor implies", so the readout stays live as the walk moves.

let private insertTargetOf (model: Model) (session: Session.SessionState) : StructuralEdit.Target option =
  match session.Tree, cursorOf model session with
  | Some root, Some c ->
    focusedId c
    |> Option.bind (StructuralEdit.defaultTarget root)
    |> Option.map (fun target ->
      if model.PlacementSel = "" then
        target
      else
        { target with
            Placement = StructuralEdit.parsePlacement model.PlacementSel })
  | _ -> None

/// The palette runs a decode + apply + validate per candidate kind, so it is
/// computed only while the panel is open and held for one key: the
/// destination and the tree itself. The tree's canonical JSON is the honest
/// key: an edit anywhere can change what is legal here.
let mutable private lastPalette: (string * StructuralEdit.PaletteEntry list) option =
  None

let private paletteOf (model: Model) (session: Session.SessionState) : StructuralEdit.PaletteEntry list =
  match insertTargetOf model session with
  | Some target when model.PaletteOpen ->
    let key =
      idText target.ParentId
      + "|"
      + StructuralEdit.placementSpec target.Placement
      + "|"
      + OpLog.canonicalTree session

    match lastPalette with
    | Some(k, entries) when k = key -> entries
    | _ ->
      let entries = StructuralEdit.palette session target
      lastPalette <- Some(key, entries)
      entries
  | _ -> []

/// The kind Insert would use: the explicit choice while it is still on offer,
/// else the first thing offered.
let private chosenKindOf (model: Model) (entries: StructuralEdit.PaletteEntry list) : string =
  if entries |> List.exists (fun entry -> entry.Kind = model.KindSel) then
    model.KindSel
  else
    entries |> List.tryHead |> Option.map _.Kind |> Option.defaultValue ""

// ─── update ──────────────────────────────────────────────────────────────────

/// The panel's own key for a field.
let private draftKey (field: PropertyEditor.Field) : string = field.Group + "/" + field.Path

let private focusedNodeOf (model: Model) (session: Session.SessionState) : Node<obj> option =
  match session.Tree, cursorOf model session with
  | Some root, Some c -> focusedNode root c
  | _ -> None

/// Every structural action funnels through here: on acceptance the cursor is
/// landed DELIBERATELY (the caller says where) and the session goes back to
/// the host; on refusal nothing moves and the reason is shown inline.
let private structural
  (model: Model)
  (landing: NodeId option)
  (result: PropertyEditor.CommitOutcome)
  : Model * Effect list =
  match result with
  | PropertyEditor.Committed next ->
    let stored =
      match landing, next.Tree with
      | Some id, Some root ->
        match pathTo root id with
        | Some path -> Some { Path = path }
        | None -> model.Stored
      | _ -> model.Stored

    { model with
        Stored = stored
        StructuralError = None
        RemoveArmed = false },
    [ Effect.Edited next ]
  | PropertyEditor.Rejected message ->
    { model with
        StructuralError = Some message },
    []

/// Commit one property field's raw value. A commit drops the field's draft, so
/// the row re-reads its value from the applied tree.
let private commitField
  (model: Model)
  (session: Session.SessionState)
  (key: string)
  (raw: string)
  : Model * Effect list =
  match focusedNodeOf model session with
  | None -> model, []
  | Some node ->
    match PropertyEditor.fields node |> List.tryFind (fun f -> draftKey f = key) with
    | None ->
      { model with
          Failure = Some(key, "that field is no longer derived for this node") },
      []
    | Some field ->
      match PropertyEditor.commit session node field raw with
      | PropertyEditor.Committed next ->
        { model with
            Drafts = Map.remove key model.Drafts
            Failure = None },
        [ Effect.Edited next ]
      | PropertyEditor.Rejected message ->
        { model with
            Failure = Some(key, message) },
        []

let private historyStep
  (model: Model)
  (session: Session.SessionState)
  (f: Session.SessionState -> Session.SessionState option)
  : Model * Effect list =
  model, (f session |> Option.map Effect.Edited |> Option.toList)

/// Fold a message against the session as it stands. Pure: a changed session
/// leaves as an `Edited` effect for the host to apply.
let update (session: Session.SessionState) (msg: Msg) (raw: Model) : Model * Effect list =
  let model = current raw session
  let tree = session.Tree
  let cursor = cursorOf model session
  let focus = cursor |> Option.bind focusedId

  let moveBy (f: Node<obj> -> NavCursor -> NavCursor) =
    match tree, cursor with
    | Some root, Some c -> { model with Stored = Some(f root c) }, []
    | _ -> model, []

  match msg with
  | Msg.Walk Motion.Parent -> moveBy parent
  | Msg.Walk Motion.Prev -> moveBy prev
  | Msg.Walk Motion.Next -> moveBy next
  | Msg.Walk Motion.FirstChild -> moveBy firstChild
  | Msg.Walk Motion.Root -> moveBy (fun root _ -> atRoot root)
  | Msg.Jump id -> moveBy (fun root c -> jumpTo root c (NodeId id))
  | Msg.SetDraft(key, text) ->
    { model with
        Drafts = Map.add key text model.Drafts },
    []
  | Msg.CommitValue(key, value) -> commitField model session key value
  | Msg.ApplyDrafts group ->
    // Every changed draft of the group, in field order; the first refusal
    // stops the run with its reason beside its field.
    match focusedNodeOf model session with
    | None -> model, []
    | Some node ->
      let pending =
        PropertyEditor.fields node
        |> List.filter (fun f -> f.Group = group)
        |> List.choose (fun f ->
          match Map.tryFind (draftKey f) model.Drafts with
          | Some draft when draft <> f.Current -> Some(draftKey f, draft)
          | _ -> None)

      let rec run (m: Model) (s: Session.SessionState) (effects: Effect list) pending =
        match pending with
        | [] -> m, List.rev effects
        | (key, draft) :: rest ->
          match commitField m s key draft with
          | next, [ Effect.Edited after ] -> run next after (Effect.Edited after :: effects) rest
          | next, _ -> next, List.rev effects

      match run model session [] pending with
      | m, [] -> m, []
      | m, effects -> m, [ List.last effects ]
  | Msg.TogglePalette ->
    { model with
        PaletteOpen = not model.PaletteOpen
        StructuralError = None },
    []
  | Msg.SetPlacement v -> { model with PlacementSel = v }, []
  | Msg.SetKind v -> { model with KindSel = v }, []
  | Msg.Insert ->
    let entries = paletteOf model session
    let chosen = chosenKindOf model entries

    match insertTargetOf model session, entries |> List.tryFind (fun entry -> entry.Kind = chosen) with
    | Some target, Some entry ->
      structural model (Some(NodeId entry.Node.Id)) (StructuralEdit.insert session target entry.Node)
    | _ -> model, []
  | Msg.PickUpOrDrop ->
    match model.Held, tree, focus with
    | Some heldId, Some root, Some focusId ->
      let moved = NodeId heldId

      match StructuralEdit.defaultTarget root focusId with
      | Some target when StructuralEdit.canDrop root moved target.ParentId ->
        structural { model with Held = None } (Some moved) (StructuralEdit.move session target moved)
      | Some _ ->
        { model with
            StructuralError = Some "a node cannot move into itself or into something inside it" },
        []
      | None ->
        { model with
            StructuralError = Some "there is nowhere here to drop it" },
        []
    | None, Some root, Some id ->
      if (Introspect.findParent id root).IsSome then
        { model with
            Held = Some(idText id)
            StructuralError = None },
        []
      else
        { model with
            StructuralError = Some "the root node has nowhere to move to" },
        []
    | _ -> model, []
  | Msg.Nudge delta ->
    match focus with
    | Some id -> structural model (Some id) (StructuralEdit.nudge session id delta)
    | None -> model, []
  | Msg.Remove ->
    // Arms on the first press and commits on the second: a subtree removal is
    // the one edit here whose undo, though real, costs a moment of alarm.
    match model.RemoveArmed, tree, focus with
    | false, _, _ -> { model with RemoveArmed = true }, []
    | true, Some root, Some id ->
      // Computed BEFORE the op, while the node is still there to have
      // neighbours; applied after, so focus lands where the user was looking.
      let landing = StructuralEdit.fallbackAfterRemove root id
      structural model landing (StructuralEdit.remove session id)
    | true, _, _ -> model, []
  | Msg.CancelRemove -> { model with RemoveArmed = false }, []
  | Msg.Cancel ->
    { model with
        Held = None
        RemoveArmed = false
        PaletteOpen = false
        StructuralError = None },
    []
  // Undo/redo rebuild the session by REPLAY (see `OpLog`) and hand the result
  // back like any edit, so the cursor re-resolves against the rebuilt tree by
  // the Phase 710 fallback rule.
  | Msg.Undo -> historyStep model session OpLog.undo
  | Msg.Redo -> historyStep model session OpLog.redo
  | Msg.Download -> model, [ Effect.DownloadLog ]
  | Msg.Site msg -> model, [ Effect.Site msg ]

// ─── effects, run by the host ────────────────────────────────────────────────

/// Outline the focused node in the live preview. The preview re-creates its
/// elements on a tree change, so the host runs this after every frame the tab
/// is shown in; re-applying is idempotent.
let highlightFocus (model: Model) (session: Session.SessionState) : unit =
  highlight (focusKeyOf model session) previewScope |> ignore

/// Export the session's op log through the browser effect seam.
let downloadLog (session: Session.SessionState) : unit = OpLog.download effects session

// ─── the view ────────────────────────────────────────────────────────────────

let private helpHint =
  "The walk is depth-first and stops at both ends — it does not wrap. With the tree navigator focused, the arrow keys walk it (up and down step, left goes to the parent, right to the first child), Home returns to the root and Escape cancels a pick-up, an armed removal or the insert panel."

/// A placement in words, for the placement select and the destination readout.
let private describePlacement (placement: StructuralEdit.Placement) : string =
  match placement with
  | StructuralEdit.Placement.Last -> "at the end"
  | StructuralEdit.Placement.First -> "at the start"
  | StructuralEdit.Placement.Before anchor -> "before #" + idText anchor
  | StructuralEdit.Placement.After anchor -> "after #" + idText anchor
  | StructuralEdit.Placement.Index index -> "at position " + string index

let private para (id: string) (attr: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withExtraAttribute attr "true"

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 6)
        Children = children }

let private column (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Children = children }

let private act (id: string) (label: string) (hint: string) (enabled: bool) (msg: Msg) : Node<Msg> =
  Fuaran.secondaryButton
    id
    { Defaults.button with
        Label = TextSource.Literal label
        Tooltip = (if hint = "" then None else Some(TextSource.Literal hint))
        Disabled = (if enabled then None else Some(Binding.Static(Some true)))
        OnClick = Action.dispatch msg }

let private refusal (id: string) (message: string) : Node<Msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Body = TextSource.Literal message }
  |> Node.withTone ToneVariant.Critical

let private options (pairs: (string * string) list) : Binding<SelectOption list> =
  Binding.Static(
    Some
      [ for value, label in pairs ->
          { Value = value
            Label = TextSource.Literal label } ]
  )

let private choice
  (id: string)
  (label: string)
  (pairs: (string * string) list)
  (value: string)
  (toMsg: string -> Msg)
  : Node<Msg> =
  Fuaran.select
    id
    { Defaults.select with
        Label = TextSource.Literal label
        Source = options pairs
        Value = Some(Binding.Static(Some value))
        OnChange = Some(fun v -> Action.dispatch (toMsg (defaultArg v ""))) }

/// The editable property panel. Every row is derived (see `PropertyEditor`).
/// A choice or a toggle commits on change (the value is already legal — the
/// options came from the schema); a text or number row is a draft until Enter
/// or Apply commits the group's changed rows, so a partly typed value is not
/// run through the validator on every keystroke.
let private propertyPanel (model: Model) (node: Node<obj>) : Node<Msg> =
  let derived = PropertyEditor.fields node

  let failureFor (key: string) =
    match model.Failure with
    | Some(failedKey, message) when failedKey = key -> Some message
    | _ -> None

  let group (name: string) =
    match derived |> List.filter (fun f -> f.Group = name) with
    | [] -> []
    | rows ->
      let editable, readOnly =
        rows
        |> List.partition (fun f ->
          match f.Editor with
          | PropertyEditor.Editor.ReadOnly _ -> false
          | _ -> true)

      let field (f: PropertyEditor.Field) : FormField<Msg> =
        let key = draftKey f

        let kind =
          match f.Editor with
          | PropertyEditor.Editor.Choice values ->
            FormFieldKind.choiceControl (
              options [ for v in values -> v, v ],
              Binding.Static(Some f.Current),
              fun v -> Action.dispatch (Msg.CommitValue(key, defaultArg v ""))
            )
          | PropertyEditor.Editor.Toggle ->
            FormFieldKind.checkboxControl (
              Binding.Static(Some(f.Current = "true")),
              fun b -> Action.dispatch (Msg.CommitValue(key, (if b then "true" else "false")))
            )
          | _ ->
            let draft = model.Drafts |> Map.tryFind key |> Option.defaultValue f.Current
            FormFieldKind.textControl (Binding.Static(Some draft), fun v -> Action.dispatch (Msg.SetDraft(key, v)))

        { Id = "fl-nav-field-" + key
          Label = TextSource.Literal f.Label
          Kind = kind
          Required = false
          Help = failureFor key |> Option.map TextSource.Literal
          Rule = None
          Affordance = None }

      let form =
        if List.isEmpty editable then
          []
        else
          [ Fuaran.form
              ("fl-nav-form-" + name)
              { Defaults.form with
                  SubmitLabel = TextSource.Literal "Apply"
                  OnSubmit = Action.dispatch (Msg.ApplyDrafts name)
                  Fields = editable |> List.map field } ]

      let fixedRows =
        [ for f in readOnly do
            let why =
              match f.Editor with
              | PropertyEditor.Editor.ReadOnly reason -> reason
              | _ -> ""

            para ("fl-nav-ro-" + draftKey f) "data-fl-nav-field-ro" (f.Label + ": " + f.Current + " — " + why) ]

      let errors =
        [ for f in editable do
            match failureFor (draftKey f) with
            | Some message -> refusal ("fl-nav-field-error-" + draftKey f) (f.Label + ": " + message)
            | None -> () ]

      [ Fuaran.box
          ("fl-nav-group-" + name)
          { Defaults.box with
              Heading = Some(TextSource.Literal name)
              Role = BoxRole.Section
              Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
              Children = form @ errors @ fixedRows }
        |> Node.withExtraAttribute "data-fl-nav-group" "true" ]

  column "fl-nav-edit" (group "Properties" @ group "Contained data" @ group "Style")

let private emptyState: Node<Msg> =
  para
    "fl-nav-empty"
    "data-fl-nav-empty"
    "No tree yet. Generate a UI (or load an example) and the navigator will walk it — every node in depth-first order, highlighted in the live preview as you go."

/// The structural panel (Phase 713). Everything on it is derived: the
/// destination from the cursor, the placement options from the destination
/// parent's actual children, and the kind list from the schema (filtered to
/// what would really be accepted here). Nothing is enumerated by hand.
let private structuralPanel (model: Model) (session: Session.SessionState) (root: Node<obj>) : Node<Msg> =
  let insertTarget = insertTargetOf model session
  let entries = paletteOf model session
  let chosenKind = chosenKindOf model entries

  let palette =
    if not model.PaletteOpen then
      []
    else
      let destination =
        match insertTarget with
        | None -> para "fl-nav-dest" "data-fl-nav-count" "nowhere to insert from here"
        | Some target ->
          para
            "fl-nav-dest"
            "data-fl-nav-count"
            ("into #" + idText target.ParentId + ", " + describePlacement target.Placement)

      let placement =
        match insertTarget with
        | None -> []
        | Some target ->
          [ choice
              "fl-nav-placement"
              "Where the new node goes"
              (("last", "at the end")
               :: [ for kid in StructuralEdit.childIdsOf root target.ParentId do
                      let id = idText kid
                      yield "before:" + id, "before #" + id
                      yield "after:" + id, "after #" + id ])
              (StructuralEdit.placementSpec target.Placement)
              Msg.SetPlacement ]

      let kind =
        match entries with
        | [] ->
          para "fl-nav-kind-none" "data-fl-nav-field-why" "nothing can be inserted here — this node holds no children"
        | entries -> choice "fl-nav-kind" "What to insert" [ for e in entries -> e.Kind, e.Kind ] chosenKind Msg.SetKind

      [ row
          "fl-nav-palette"
          (destination :: placement
           @ [ kind
               act
                 "fl-nav-insert"
                 "Insert"
                 "Appends, or emits Batch [InsertChild, ReorderChildren] when the placement is not last"
                 (chosenKind <> "")
                 Msg.Insert ])
        |> Node.withExtraAttribute "data-fl-nav-palette" "true" ]

  let carrying =
    match model.Held with
    | None -> []
    | Some id ->
      [ Fuaran.callout
          "fl-nav-held"
          { Defaults.callout with
              Body =
                TextSource.Literal(
                  "Carrying #"
                  + id
                  + " — walk to where it should go and press Drop. The move appends; a placement that is not last adds a ReorderChildren naming every sibling."
                ) }
        |> Node.withTone ToneVariant.Info ]

  let error =
    match model.StructuralError with
    | None -> []
    | Some message -> [ refusal "fl-nav-structural-error" message ]

  let controls =
    row
      "fl-nav-structural-row"
      [ act
          "fl-nav-insert-open"
          (if model.PaletteOpen then
             "＋ Insert… (open)"
           else
             "＋ Insert…")
          "Choose a kind and a placement"
          true
          Msg.TogglePalette
        act
          "fl-nav-pickup"
          (match model.Held with
           | Some _ -> "▼ Drop here"
           | None -> "✥ Pick up")
          "Pick the focused node up, then walk to its new parent and drop it"
          true
          Msg.PickUpOrDrop
        act "fl-nav-up" "⤒ Move up" "ReorderChildren naming the full sibling order" true (Msg.Nudge -1)
        act "fl-nav-down" "⤓ Move down" "ReorderChildren naming the full sibling order" true (Msg.Nudge 1)
        (if model.RemoveArmed then
           Fuaran.destructiveButton
             "fl-nav-remove"
             { Defaults.button with
                 Label = TextSource.Literal "Confirm remove"
                 Tooltip = Some(TextSource.Literal "Press twice; the whole subtree goes, and Undo brings it back")
                 OnClick = Action.dispatch Msg.Remove }
         else
           act
             "fl-nav-remove"
             "🗑 Remove"
             "Press twice; the whole subtree goes, and Undo brings it back"
             true
             Msg.Remove)
        if model.RemoveArmed then
          act "fl-nav-remove-cancel" "Cancel" "" true Msg.CancelRemove ]

  column "fl-nav-structural" (controls :: palette @ carrying @ error)
  |> Node.withExtraAttribute "data-fl-nav-structural" "true"

/// The history row: where the session stands in its recorded op sequence, the
/// two replay steps, and the export. The readout is deliberately explicit
/// ("3 of 5 ops"): the whole claim of this tab is that the session IS its op
/// stream, so saying where you are in that stream is the honest thing to show.
let private historyControls (session: Session.SessionState) : Node<Msg> =
  let applied = OpLog.cursor session
  let total = OpLog.recorded session

  row
    "fl-nav-history"
    [ para
        "fl-nav-history-count"
        "data-fl-nav-count"
        (if total = 0 then
           "no ops recorded"
         else
           sprintf "op %d of %d" applied total)
      act "fl-nav-undo" "↶ Undo" "Replay the session to the previous op" (OpLog.canUndo session) Msg.Undo
      act "fl-nav-redo" "↷ Redo" "Replay one op forward" (OpLog.canRedo session) Msg.Redo
      act
        "fl-nav-download"
        "Download session op log"
        "The base tree, every applied op with its origin, and the final tree — as canonical wire JSON"
        true
        Msg.Download ]

/// The walk's bounded keyboard: the arrows step it, Home returns to the root
/// and Escape cancels. Bound on the navigator's own focusable container, and
/// never fired from inside a field (the renderer leaves a key typed into an
/// input, a select or a text area to it), which is what retired the old
/// single-key bindings on 2026-07-30.
let private keys: KeyBinding<Msg> list =
  [ { Key = BoxKey.ArrowUp
      Action = Action.dispatch (Msg.Walk Motion.Prev) }
    { Key = BoxKey.ArrowDown
      Action = Action.dispatch (Msg.Walk Motion.Next) }
    { Key = BoxKey.ArrowLeft
      Action = Action.dispatch (Msg.Walk Motion.Parent) }
    { Key = BoxKey.ArrowRight
      Action = Action.dispatch (Msg.Walk Motion.FirstChild) }
    { Key = BoxKey.Home
      Action = Action.dispatch (Msg.Walk Motion.Root) }
    { Key = BoxKey.Escape
      Action = Action.dispatch Msg.Cancel } ]

/// The Navigator tab. Holds only the id-path cursor and the state keyed to the
/// focused node; every other value on screen is derived from the session's tree
/// on each render, so a tree that changes under the cursor re-resolves rather
/// than going stale — including when the change is one the panel just
/// committed. The site bar draws from `siteUi`, the host's site-view state.
let view
  (raw: Model)
  (site: SiteView.Site option)
  (siteUi: SiteView.Model)
  (session: Session.SessionState)
  : Node<Msg> =
  let model = current raw session

  let body =
    match session.Tree, cursorOf model session with
    | Some root, Some c ->
      let here, total = position root c

      let crumbs =
        row
          "fl-nav-crumbs"
          [ for node in breadcrumb root c do
              let id = idText (NodeId node.Id)

              (if focusedId c = Some(NodeId node.Id) then
                 Fuaran.primaryButton
               else
                 Fuaran.tertiaryButton)
                ("fl-nav-crumb-" + id)
                { Defaults.button with
                    Label = TextSource.Literal(Introspect.kindName node.Kind)
                    Tooltip = Some(TextSource.Literal("#" + id))
                    OnClick = Action.dispatch (Msg.Jump id) } ]
        |> Node.withExtraAttribute "aria-label" "Tree path"

      let card =
        match focusedNode root c with
        | None -> para "fl-nav-gone" "data-fl-nav-empty" "– the focused node has gone –"
        | Some node ->
          column
            "fl-nav-card"
            [ row
                "fl-nav-card-head"
                [ para "fl-nav-kind" "data-fl-nav-kind" (Introspect.kindName node.Kind)
                  para "fl-nav-id" "data-fl-nav-id" ("#" + idText (NodeId node.Id))
                  para "fl-nav-position" "data-fl-nav-count" (sprintf "node %d of %d" here total)
                  // Phase 717 — the cursor badge: this node's finding count.
                  A11yWalk.badge root node ]
              Fuaran.codeBlockSpec
                "fl-nav-props"
                { Defaults.codeBlock with
                    Language = "json"
                    Code = propSummary node
                    Copyable = false }
              propertyPanel model node ]
          |> Node.withExtraAttribute "data-fl-nav-card" "true"

      // The step row: all the walk's motions, pinned above the breadcrumb.
      let stepRow =
        row
          "fl-nav-steps"
          [ act "fl-nav-parent" "◂ Parent" "Up to the enclosing node" true (Msg.Walk Motion.Parent)
            act "fl-nav-prev" "▴ Previous" "The previous node in the walk (depth-first)" true (Msg.Walk Motion.Prev)
            act "fl-nav-next" "▾ Next" "The next node in the walk (depth-first)" true (Msg.Walk Motion.Next)
            act
              "fl-nav-first-child"
              "First child ▸"
              "Down into the node's first child"
              true
              (Msg.Walk Motion.FirstChild) ]

      // The site view's "Move to page…" row, beside the structural panel it
      // belongs with. Nothing unless a page set with somewhere to move to is
      // loaded.
      let movePicker =
        SiteView.movePicker siteUi site session (focusedId c)
        |> Option.map (Node.mapMsg Msg.Site)
        |> Option.toList

      column
        "fl-nav-body"
        ([ stepRow; crumbs; card; structuralPanel model session root ]
         @ movePicker
         @ [ historyControls session ])
    | _ -> emptyState

  Fuaran.box
    "fl-nav"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        KeyBindings = keys
        Children =
          [ para
              "fl-nav-intro"
              "data-fl-nav-intro"
              "Walk the tree the model emitted, and edit it. Use the arrow buttons — the node under the cursor is outlined in the live preview, highlighted in the Source card, and its properties are editable in the card below. Every edit becomes a tree op, checked before it is applied."
            para "fl-nav-help" "data-fl-nav-help" helpHint
            // The site bar (page tabs + paired undo + the bundle paste box).
            // Above the walk, and drawn in the empty state too — loading a
            // page set is one of the ways a tree ARRIVES here.
            SiteView.barView siteUi site session |> Node.mapMsg Msg.Site
            body ] }
  |> Node.withExtraAttribute "aria-label" "Tree navigator"
  |> Node.withExtraAttribute "data-fl-nav" "true"
