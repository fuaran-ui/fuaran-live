module Fuaran.Live.Disclosure

// ============================================================================
//  The "More tools" disclosures — a disclosure whose body exists only while it
//  is open (Phase 2047), with its open flag in the page model (Phase 2078).
//
//  The playground re-renders on every prompt keystroke, every second of a run's
//  tick and every streamed emission. A tool panel rendered as a plain child of a
//  collapsed disclosure is invisible but still RENDERED on each of those — the
//  host-fidelity preview is a second full render of the tree — so the collapsed
//  panels cost as much per keystroke as open ones. Here the body is a thunk, and
//  it is called only while the disclosure is open: a collapsed tool costs one
//  summary.
//
//  Whether a tool is open is page state: `Model` records the visitor's explicit
//  toggles, each keyed with the default it overrode. A tool whose default
//  changes — Examples, open while there is no tree — follows the new default
//  until the visitor toggles it again, which is how the element behaved when
//  the browser held the flag and the page withdrew the `open` attribute.
//
//  This lives in its own module rather than in `App.fs` because `App.js` boots
//  the page when it is imported, so nothing in it can be exercised headlessly;
//  `test/keystrokeRecompute.test.ts` draws the view directly.
// ============================================================================

open Fuaran.UI
open Fuaran.UI.Types

/// The visitor's explicit toggles: tool id → (the default it overrode, open).
type Model = Map<string, bool * bool>

let init: Model = Map.empty

[<RequireQualifiedAccess>]
type Msg =
  /// The tool `id`, whose default is `byDefault`, is now open or closed.
  | Toggled of id: string * byDefault: bool * isOpen: bool

/// Whether the tool `id` is open, given its current default.
let isOpen (id: string) (byDefault: bool) (model: Model) : bool =
  match Map.tryFind id model with
  | Some(overrode, value) when overrode = byDefault -> value
  | _ -> byDefault

let update (msg: Msg) (model: Model) : Model =
  match msg with
  | Msg.Toggled(id, byDefault, value) ->
    if value = byDefault then
      Map.remove id model
    else
      Map.add id (byDefault, value) model

/// A collapsible tool panel `id`, drawn open exactly when `isOpen` says so.
/// `body` is called only while it is open, and its nodes sit in a box named
/// `<id>-body`; `onToggle` hears every change of the element's own `open`
/// attribute, whether a click or a withdrawn default made it.
let view
  (id: string)
  (title: string)
  (isOpen: bool)
  (body: unit -> Node<'msg> list)
  (onToggle: bool -> 'msg)
  : Node<'msg> =
  Fuaran.disclosure
    id
    { Defaults.disclosure<'msg> with
        Heading = TextSource.Literal title
        Open = Binding.Static(Some isOpen)
        OnToggle = Some(fun now -> Action.dispatch (onToggle now))
        Children =
          if isOpen then
            [ Fuaran.box
                (id + "-body")
                { Defaults.box with
                    Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                    Children = body () } ]
          else
            [] }
  // The tools are one family: the page styles them by this mark.
  |> Node.withExtraAttribute "data-pg-tool" "true"
