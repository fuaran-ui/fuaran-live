module Fuaran.Live.Refine

// ============================================================================
//  "Refine from here" — closing the generative loop inside the playground.
//
//  The cycle this pane makes operable is: the model EMITS, the human EDITS in
//  the navigator, and the human RE-PROMPTS — with the edited tree, not the
//  model's last guess, as the context the next emission starts from.
//
//  Last-mile correction is where generative UI usually falls over, and it falls
//  over in one of two directions. Regenerate, and the model rewrites from its
//  own stale idea of the artefact, discarding the fixes. Hand-edit, and you have
//  left the model behind — the next prompt has to re-describe from scratch what
//  you already did with your hands. Both failures are the same failure: the
//  human and the model are editing different things and neither can see the
//  other's work.
//
//  Here they are not. The human's property-panel commits and the model's
//  emissions are the same kind of event — a typed `TreeOp`, applied through the
//  same public engine, recorded in the same attributed chain — so handing the
//  work back is not an integration, it is just reading the tree and the trail.
//  `Session.refinePrompt` sends the current tree; `Session.refineSystemSuffix`
//  states the human's ops as constraints. This module is the surface over them,
//  plus the answer to the question a human immediately asks next:
//
//      "did it keep my edits?"
//
//  That question is answered by DIFF, not by assertion. The baseline — the
//  canonical bytes of the tree at the instant "refine from here" was pressed,
//  and the ids the human had touched — is captured before the run, and the
//  re-emission is diffed against it with the shipped `TreeDiff`. So the pane
//  reports what actually changed, including the case the feature exists to
//  prevent: an edited node the model overwrote anyway. A model can ignore its
//  context, and a loop that could only ever say "kept" would be decoration.
// ============================================================================

open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Ops.Types
open Fuaran.UI.OpStream.Replay

module Decode = Fuaran.UI.Ops.JsonDecode
module Canon = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module Diff = Fuaran.UI.OpStream.Replay.TreeDiff
module CoreDiff = Fuaran.Core.Diff
module Introspect = Fuaran.UI.Ops.Introspect

// ─── the baseline (captured at re-prompt time) ───────────────────────────────

/// What the human approved, frozen at the moment they asked for a refinement.
///
/// The tree is held as canonical JSON rather than as a `Node<obj>` for one
/// reason worth stating: it is the same bytes that went into the context. A
/// live reference could be re-pointed by an in-flight op and the comparison
/// would quietly become a comparison with something the model never saw.
type Baseline =
  {
    /// The canonical wire JSON of the edited tree that was sent as context.
    TreeJson: string
    /// The ids the human had edited since the last emission — the nodes whose
    /// survival is the actual claim under test.
    EditedIds: string list
    /// The ask that accompanied it (echoed in the readout, so the pane says
    /// what was asked as well as what changed).
    Prompt: string
  }

/// A named field of a canonical op document (the human trail's target ids).
[<Emit("""(function(j,f){ try { var v = JSON.parse(j)[f];
  return (typeof v === 'string') ? v : ''; } catch(e){ return ''; } })($0,$1)""")>]
let private opTarget (canonJson: string) (field: string) : string = jsNative

/// Freeze the current session as a refine baseline. `None` before there is a
/// tree — there is nothing to refine from.
let baselineOf (session: Session.SessionState) (prompt: string) : Baseline option =
  match session.Tree with
  | None -> None
  | Some tree ->
    let edited =
      Session.humanOpsSinceEmission session
      |> List.collect (fun e ->
        // `target` covers the addressed ops; `parentId` covers the structural
        // ones, whose subject is the parent that gained or reordered children.
        [ opTarget e.OpJson "target"; opTarget e.OpJson "parentId" ])
      |> List.filter (fun s -> s <> "")
      |> List.distinct

    Some
      { TreeJson = Canon.encodeNode tree
        EditedIds = edited
        Prompt = prompt }

/// The baseline tree, read back through the real strict decoder. `None` when the
/// bytes do not decode — which would be a defect in the encoder, not in the
/// baseline, and is reported as "no comparison" rather than as "no changes".
let baselineTree (baseline: Baseline) : Node<obj> option =
  match Decode.decodeNode baseline.TreeJson with
  | Error _ -> None
  | Ok node -> Some(WireTree.reify node)

// ─── the loop's stage (derived, never stored) ────────────────────────────────

/// Where the cycle stands. Derived from the session and the presence of a
/// baseline, so it cannot disagree with what is on screen.
[<RequireQualifiedAccess>]
type Stage =
  /// No tree yet — the loop has not started.
  | Empty
  /// A model emission is the newest thing; the human has changed nothing since.
  | Emitted
  /// The human has made `n` edits since the last emission.
  | Edited of int
  /// A refinement is in flight against a captured baseline.
  | Refining
  /// A refinement has come back and can be compared with the baseline.
  | Refined

let stage (session: Session.SessionState) (baseline: Baseline option) (running: bool) : Stage =
  match session.Tree, baseline, running with
  | None, _, _ -> Stage.Empty
  | Some _, Some _, true -> Stage.Refining
  | Some _, Some _, false -> Stage.Refined
  | Some _, None, _ ->
    match Session.humanOpCount session with
    | 0 -> Stage.Emitted
    | n -> Stage.Edited n

/// The stage as the strip reads it — "emitted → edited (n) → re-prompted" made
/// literal, because a loop nobody can see the shape of is not an affordance.
let stageLabel (s: Stage) : string =
  match s with
  | Stage.Empty -> "nothing emitted yet"
  | Stage.Emitted -> "emitted — walk the tree and edit it, then refine from here"
  | Stage.Edited 1 -> "emitted → edited (1 of your ops)"
  | Stage.Edited n -> sprintf "emitted → edited (%d of your ops)" n
  | Stage.Refining -> "emitted → edited → re-prompted (running…)"
  | Stage.Refined -> "emitted → edited → re-prompted → re-emitted"

// ─── the comparison ──────────────────────────────────────────────────────────

/// The literal text of a `Heading` / `Markdown` node — the two kinds whose
/// text change the readout shows character for character.
let private literalText (node: Node<obj>) : string option =
  match node.Kind with
  | NodeKind.Heading spec ->
    match spec.Text with
    | TextSource.Literal text -> Some text
    | _ -> None
  | NodeKind.Markdown spec ->
    match spec.Text with
    | TextSource.Literal text -> Some text
    | _ -> None
  | _ -> None

/// One change, as a line. Reuses the shipped classification rather than
/// re-deriving one: Core's `Diff.ChangeKind` (`Added` / `Removed` / `Moved` /
/// `KindChanged` / `Changed` / `Reordered`, Phase 2304) is the vocabulary for
/// what happened between two snapshots, and the playground should not invent a
/// second. A `Changed` Heading or Markdown whose literal text moved reads the
/// two texts off the trees, so the readout still shows the character delta.
let changeLine (before: Node<obj>) (after: Node<obj>) (change: CoreDiff.Change<NodeId>) : string =
  let (NodeId id) = change.Id

  match change.Kind with
  | CoreDiff.ChangeKind.Added -> sprintf "added #%s" id
  | CoreDiff.ChangeKind.Removed -> sprintf "removed #%s" id
  | CoreDiff.ChangeKind.Moved _ -> sprintf "moved #%s" id
  | CoreDiff.ChangeKind.Reordered -> sprintf "#%s: children reordered" id
  | CoreDiff.ChangeKind.KindChanged(fromKind, toKind) -> sprintf "#%s: %s → %s" id fromKind toKind
  | CoreDiff.ChangeKind.Changed ->
    let textIn tree =
      Introspect.findNode change.Id tree |> Option.bind literalText

    match textIn before, textIn after with
    | Some fromText, Some toText when fromText <> toText -> sprintf "#%s: \"%s\" → \"%s\"" id fromText toText
    | _ -> sprintf "#%s: properties changed" id

/// The last comparison computed — the decoded baseline tree, the live tree,
/// the baseline they came from and the change set (Phase 2047). The pane
/// re-renders on every keystroke — its own draft box's and the page's prompt
/// box's — and neither changes the two trees, so the decode and the diff run
/// once per (live tree, baseline) pair rather than once per render. Keyed on
/// IDENTITY: the live tree is an immutable value every edit replaces, and a
/// baseline is frozen once when a refinement is asked for, so an unchanged
/// pair of references is an unchanged pair of trees.
let mutable private lastComparison: (Node<obj> * Baseline * (Node<obj> * CoreDiff.Change<NodeId> list) option) option =
  None

/// The decoded baseline tree and the changes the re-emission made against it
/// (`None` when there is nothing to compare — no baseline, no live tree, or
/// bytes that will not decode).
let private compared
  (session: Session.SessionState)
  (baseline: Baseline option)
  : (Node<obj> * Node<obj> * CoreDiff.Change<NodeId> list) option =
  match baseline, session.Tree with
  | Some b, Some live ->
    let held =
      match lastComparison with
      | Some(heldLive, heldBaseline, held) when
        LanguagePrimitives.PhysicalEquality heldLive live
        && LanguagePrimitives.PhysicalEquality heldBaseline b
        ->
        held
      | _ ->
        let computed =
          baselineTree b
          |> Option.map (fun before -> before, (Diff.diff before live).Changes)

        lastComparison <- Some(live, b, computed)
        computed

    held |> Option.map (fun (before, changeSet) -> before, live, changeSet)
  | _ -> None

/// The changes the re-emission made against the edited baseline (`[]` when
/// there is nothing to compare).
let changes (session: Session.SessionState) (baseline: Baseline option) : CoreDiff.Change<NodeId> list =
  match compared session baseline with
  | Some(_, _, changeSet) -> changeSet
  | None -> []

/// The readout's lines, one per change, in the diff's order.
let changeLines (session: Session.SessionState) (baseline: Baseline option) : string list =
  match compared session baseline with
  | Some(before, live, changeSet) -> changeSet |> List.map (changeLine before live)
  | None -> []

/// The edited ids, each paired with whether `changeSet` left it alone. An id
/// absent from the diff was retained. Since Phase 2304 a same-parent reposition
/// is `Reordered` on the PARENT, so an edited node the re-emission only moved
/// among its siblings reads as retained, and its parent as touched.
let private retentionOf (baseline: Baseline) (changeSet: CoreDiff.Change<NodeId> list) : (string * bool) list =
  let touched =
    changeSet
    |> List.map (fun c ->
      let (NodeId id) = c.Id
      id)
    |> Set.ofList

  baseline.EditedIds |> List.map (fun id -> id, not (Set.contains id touched))

/// Per edited node: did the re-emission leave it alone? An id absent from the
/// diff was retained — which is the acceptance criterion, stated as a fact
/// about the two trees rather than as a hope about the prompt.
let retention (session: Session.SessionState) (baseline: Baseline option) : (string * bool) list =
  match baseline with
  | None -> []
  | Some b -> retentionOf b (changes session baseline)

// ─── the pane ────────────────────────────────────────────────────────────────

/// The pane's own state: the refinement the human is drafting. Everything else
/// on screen is derived from the session and the baseline the host holds.
type Model = { Draft: string }

let init: Model = { Draft = "" }

[<RequireQualifiedAccess>]
type Msg =
  | SetDraft of string
  | Submit

/// Fold a message. The second value is the refinement to send, when a submit
/// was admissible: a non-blank draft, a key to send with, no run in flight and
/// a tree to refine. A sent draft is cleared.
let update (canSend: bool) (running: bool) (hasTree: bool) (msg: Msg) (model: Model) : Model * string option =
  match msg with
  | Msg.SetDraft text -> { model with Draft = text }, None
  | Msg.Submit ->
    let draft = model.Draft.Trim()

    if draft <> "" && canSend && not running && hasTree then
      { model with Draft = "" }, Some draft
    else
      model, None

let private para (id: string) (attr: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withExtraAttribute attr "true"

/// The comparison readout — shown only once a refinement has come back.
///
/// The change set is computed ONCE and every line of the readout is read off
/// it; until Phase 2047 the three readouts each re-ran the decode and the diff.
let private comparison (session: Session.SessionState) (baseline: Baseline) : Node<Msg> =
  let changeSet = changes session (Some baseline)
  let lines = changeLines session (Some baseline)
  let kept = retentionOf baseline changeSet
  let retained = kept |> List.filter snd |> List.map fst
  let overwritten = kept |> List.filter (snd >> not) |> List.map fst

  let count =
    para
      "fl-rf-count"
      "data-fl-rf-count"
      (if List.isEmpty lines then
         "The re-emission is identical to the version you approved."
       else
         sprintf "%d change(s) against the version you approved:" lines.Length)

  let retention =
    (if List.isEmpty retained then
       ""
     else
       sprintf "Your edits kept: %s. " (String.concat ", " retained))
    + (if List.isEmpty overwritten then
         ""
       else
         sprintf "Changed anyway: %s." (String.concat ", " overwritten))

  Fuaran.box
    "fl-rf-result"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 4)
        Children =
          [ count
            if not (List.isEmpty lines) then
              Fuaran.list "fl-rf-changes" lines
              |> Node.withExtraAttribute "data-fl-rf-changes" "true"
            if retention <> "" then
              para "fl-rf-retention" "data-fl-rf-retention" retention ] }
  |> Node.withExtraAttribute "data-fl-rf-result" "true"

/// The refine loop pane: where the loop stands, what will be sent as the
/// human's edits, the draft, and the comparison once a refinement is back.
/// The draft is one line, so Enter submits it through the form's own
/// submission.
let view
  (model: Model)
  (session: Session.SessionState)
  (baseline: Baseline option)
  (running: bool)
  (canSend: bool)
  : Node<Msg> =
  let here = stage session baseline running
  let corrections = Session.correctionLineArray session |> List.ofArray
  let noTree = Option.isNone session.Tree

  let draft =
    Fuaran.form
      "fl-rf-form"
      { Defaults.form with
          SubmitLabel = TextSource.Literal(if running then "Refining…" else "Refine from here ↻")
          OnSubmit = Action.dispatch Msg.Submit
          Disabled = Some(Binding.Static(Some(running || noTree)))
          Fields =
            [ { Id = "fl-rf-input"
                Label = TextSource.Literal "Refine from here"
                Kind = FormFieldKind.textControl (Binding.Static(Some model.Draft), Msg.SetDraft >> Action.dispatch)
                Required = false
                Help =
                  Some(
                    TextSource.Literal(
                      if canSend then
                        "What should change next? The tree as you have edited it is sent, with your edits as constraints."
                      else
                        "Add a provider key to send a refinement."
                    )
                  )
                Rule = None
                Affordance = None } ] }

  Fuaran.box
    "fl-rf"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Children =
          [ para "fl-rf-stage" "data-fl-rf-stage" (stageLabel here)
            para
              "fl-rf-help"
              "data-fl-nav-help"
              "Refining sends the tree AS YOU HAVE EDITED IT — not the model's last emission — plus a note of what you changed, so the next version starts from what you approved."
            if not (List.isEmpty corrections) then
              Fuaran.disclosure
                "fl-rf-trail"
                { Defaults.disclosure with
                    Heading = TextSource.Literal(sprintf "What will be sent as your edits (%d)" corrections.Length)
                    Children = [ Fuaran.list "fl-rf-trail-list" corrections ] }
            draft
            match baseline with
            | Some b when not running -> comparison session b
            | _ -> () ] }
  |> Node.withExtraAttribute "data-fl-rf" "true"
