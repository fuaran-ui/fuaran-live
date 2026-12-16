module Fuaran.Live.ProjectionSync

// ============================================================================
//  Navigator ⇄ source-projection sync (Phase 714; recomposed 2026-07-30 as the
//  unified Source card).
//
//  Walk the tree in the Editor; watch the corresponding construct light up in
//  whichever representation the Source card has open — the canonical wire JSON
//  or any of the nine host languages. That is a feature no other UI system can
//  show: the same node, as wire bytes or as TypeScript, Python or F# source —
//  because in Fuaran the tree IS the artefact, and each language is a
//  projection of it rather than the thing itself.
//
//  Two things make it honest rather than decorative:
//
//   • **One projector, not two.** The card calls `Projection.projectSpans`, the
//     same walk `Projection.projectTo` runs; the span map falls out of the walk
//     itself (invisible sentinels the generators emit and the entry points
//     strip). There is no second, "highlight-aware" projector that could drift
//     from the real one.
//
//   • **Nearest-enclosing resolution.** A language does not project every node:
//     the illustrative walkers fold a node in a `state` slot into its parent's
//     construct, and no source-level range corresponds to it. Rather than
//     showing nothing, the pane highlights the closest ANCESTOR the language
//     does project, and says so. "Nothing is highlighted" and "this construct
//     contains your node" are different facts and are reported differently.
//     The wire JSON tab always resolves exactly — every node projects to wire.
//
//  The cursor arrives as a VALUE: the host holds the Navigator's id-path and
//  passes it in, so this card is a pure `Node` view of (wire, open tab, path).
//  Everything else is derived from the session's canonical wire, so an applied
//  op — from the property panel, a model re-emission, a replayed permalink —
//  changes the wire, re-runs the projection and lands the highlight on the
//  focused node's NEW span with no edit path of its own. A render that changes
//  neither the wire nor the open tab (a prompt keystroke, a run's tick) reuses
//  the last projection rather than re-deriving it (Phase 2047). Keeping the
//  highlight in view is DOM work, so it is the `revealHighlight` effect the
//  host runs after paint, never part of the view. It scrolls only the code
//  box (`block: 'nearest'` semantics), so a highlight already visible does not
//  move at all; scroll context survives the edit.
//
//  History: until the 2026-07-30 workspace recomposition this module rendered
//  three fixed language panes BESIDE the walk, inside the Navigator disclosure
//  (`beside` / `SyncPane`). The Source card supersedes that — and the separate
//  Inspector (wire JSON) and Output (source projection) boxes — with one tabbed
//  pane in the right column, permanently visible next to the live preview.
//  Phase 3185 made it a pure-Fuaran view: tabs, copy and highlight are nodes.
// ============================================================================

open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types

// ─── messages and effects ────────────────────────────────────────────────────

/// What the card asks of its host: open another representation, or copy the
/// open one. Both are the host's to perform; the card holds no state of its own.
[<RequireQualifiedAccess>]
type Msg =
  | Select of Projection.Target
  | Copy of string

// ─── keeping the highlight in view (an effect, run by the host after paint) ──

/// Bring the pane's highlight into view WITHIN its own code box only.
/// Deliberately NOT `scrollIntoView`: that scrolls every scrollable ancestor
/// including the viewport, so each cursor step in the Editor yanked the whole
/// page toward the Source card (reported 2026-07-30). A highlight already on
/// screen does not move — "re-derive the projections without losing scroll
/// context" — and the page never moves at all. No smooth behaviour: an edit
/// should land, not animate.
[<Emit("""(function(){
  try {
    var hits = document.querySelectorAll('[data-fl-ps-hit]');
    for (var i = 0; i < hits.length; i++) {
      var el = hits[i];
      var sc = el.closest('[data-fl-ps-code]');
      if (!sc) { continue; }
      var cr = sc.getBoundingClientRect();
      var er = el.getBoundingClientRect();
      if (er.top < cr.top) { sc.scrollTop += er.top - cr.top; }
      else if (er.bottom > cr.bottom) { sc.scrollTop += Math.min(er.bottom - cr.bottom, er.top - cr.top); }
      if (er.left < cr.left) { sc.scrollLeft += er.left - cr.left; }
      else if (er.left > cr.right) { sc.scrollLeft += er.left - cr.right; }
    }
    return hits.length;
  } catch (e) { return 0; }
})()""")>]
let private scrollHitsIntoView () : int = jsNative

/// The card's one DOM effect: keep the highlight in view. The host runs it
/// after the frame that drew a new wire, tab or cursor path.
let revealHighlight () : unit = scrollHitsIntoView () |> ignore

// ─── the projection, once per (wire, target) ─────────────────────────────────

/// The last projection this card derived, with the two inputs it is a pure
/// function of. `App.view` re-renders on every prompt keystroke, every second of
/// a run's tick and every streamed emission; none of those changes the wire or
/// the open tab, so none of them should re-run the per-language walk. A single
/// entry is enough: there is one Source card, and a tab switch or a tree change
/// replaces the entry rather than accumulating beside it.
let mutable private lastProjection: (string * Projection.Target * Projection.Projected) option =
  None

/// `Projection.projectSpans`, memoised on (canonical wire, target). The key is
/// the whole input, so a hit cannot serve a projection of anything else.
let private projectionOf (target: Projection.Target) (wire: string) : Projection.Projected =
  match lastProjection with
  | Some(w, t, projected) when t = target && w = wire -> projected
  | _ ->
    let projected = Projection.projectSpans target wire
    lastProjection <- Some(wire, target, projected)
    projected

// ─── one representation pane ─────────────────────────────────────────────────

let private textAt (id: string) (attr: string) (value: string) (body: string) : Node<Msg> =
  Fuaran.text id body |> Node.withExtraAttribute attr value

let private paneFor (target: Projection.Target) (label: string) (wire: string) (idPath: string list) : Node<Msg> =
  let projected = projectionOf target wire
  let focused = List.tryLast idPath
  let span = Projection.spanForPath projected idPath

  let exact =
    match span, focused with
    | Some s, Some f -> s.NodeId = f
    | _ -> false

  let status =
    match span with
    | None when List.isEmpty idPath -> "walk the tree in the Editor to highlight the matching construct here"
    | None -> "not projected in this language"
    | Some s ->
      let first, last = Projection.lineRange projected.Text s

      let lines =
        if first = last then
          sprintf "line %d" first
        else
          sprintf "lines %d–%d" first last

      if exact then
        lines
      else
        sprintf "%s — enclosing #%s" lines s.NodeId

  // The projection as three runs of text, the middle one the mapped construct.
  // The code box keeps every run's whitespace (`white-space: pre`), so the
  // runs read as the one projected text they were cut from.
  let code =
    match span with
    | None -> [ Fuaran.text "fl-ps-all" projected.Text ]
    | Some s ->
      [ Fuaran.text "fl-ps-before" (projected.Text.Substring(0, s.Start))
        textAt
          "fl-ps-hit"
          "data-fl-ps-hit"
          (if exact then "exact" else "enclosing")
          (projected.Text.Substring(s.Start, s.Length))
        Fuaran.text "fl-ps-after" (projected.Text.Substring(s.Start + s.Length)) ]

  let head =
    Fuaran.box
      "fl-ps-pane-head"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Horizontal, false, Some 8)
          Children =
            [ textAt "fl-ps-lang" "data-fl-ps-lang" "true" label
              textAt "fl-ps-where" "data-fl-ps-where" "true" status
              Fuaran.tertiaryButton
                "fl-ps-copy"
                { Defaults.button with
                    Label = TextSource.Literal "Copy"
                    Tooltip = Some(TextSource.Literal "Copy this representation to the clipboard")
                    OnClick = Action.dispatch (Msg.Copy projected.Text) } ] }
    |> Node.withExtraAttribute "data-fl-ps-pane-head" "true"

  Fuaran.box
    "fl-ps-pane"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 4)
        Children =
          [ head
            Fuaran.box "fl-ps-code" { Defaults.box with Children = code }
            |> Node.withExtraAttribute "data-fl-ps-code" "true"
            |> Node.withExtraAttribute "data-fuaran-projection" (Projection.languageTag target) ] }
  |> Node.withExtraAttribute "data-fl-ps-pane" "true"

// ─── the unified Source card ─────────────────────────────────────────────────

/// The first tab is the wire itself, not a language projection of it — name it
/// what it is. The remaining labels are the shared Output-box labels verbatim.
let private tabLabel (target: Projection.Target) (label: string) : string =
  match target with
  | Projection.Target.Json -> "Wire JSON"
  | _ -> label

let private emptyText =
  "Build a UI – its canonical wire JSON plus illustrative builder source in all nine host languages appears here, and walking the tree in the Editor highlights the matching construct."

/// The right column's "the tree, as text" card: the canonical wire JSON or one
/// of the nine host-language projections, one tab at a time, cursor-synced to
/// the Editor's walk through `idPath` (root first). Only the open tab's pane is
/// built, so a closed tab projects nothing.
let view (wire: string option) (active: Projection.Target) (idPath: string list) : Node<Msg> =
  // A cursor on the root names the whole text: highlighting all of it says
  // nothing, so the card reads as it does before a walk and says how to start.
  let idPath = if List.length idPath <= 1 then [] else idPath
  let targets = Projection.targets
  let activeIndex = targets |> List.findIndex (fun (t, _) -> t = active)

  let panel (index: int) (target: Projection.Target, label: string) : Node<Msg> =
    match wire with
    | Some wire when index = activeIndex -> paneFor target (tabLabel target label) wire idPath
    | Some _ -> Fuaran.box ("fl-ps-closed-" + string index) Defaults.box
    | None when index = activeIndex -> textAt "fl-ps-empty" "data-fl-ps-empty" "true" emptyText
    | None -> Fuaran.box ("fl-ps-closed-" + string index) Defaults.box

  Fuaran.tabs
    "fl-source"
    { Defaults.tabs with
        ActiveIndex = Binding.Static(Some activeIndex)
        OnSelect = Some(fun i -> Action.dispatch (Msg.Select(fst targets.[i])))
        TabHeaders =
          Some
            [ for t, label in targets ->
                { Label = TextSource.Literal(tabLabel t label)
                  Icon = None
                  Disabled = None } ]
        Children = targets |> List.mapi panel }
  |> Node.withAccessibility (
    Some
      { Defaults.Accessibility.tabs.Value with
          Label = Some(Binding.Static(Some "Source representation")) }
  )
  |> Node.withExtraAttribute "data-fl-source" "true"
