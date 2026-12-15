module Fuaran.Live.Disclosure

// ============================================================================
//  The "More tools" disclosures — a `<details>` whose body exists only while it
//  is open (Phase 2047), with its open flag in the page model (Phase 2078).
//
//  The playground re-renders on every prompt keystroke, every second of a run's
//  tick and every streamed emission. A tool panel rendered as a plain child of a
//  collapsed `<details>` is invisible but still RENDERED on each of those — the
//  host-fidelity preview is a second full render of the tree — so the collapsed
//  panels cost as much per keystroke as open ones. Here the body is a thunk, and
//  it is called only while the disclosure is open: a collapsed tool costs one
//  `<summary>`.
//
//  Whether a tool is open is page state: `Model` records the visitor's explicit
//  toggles, each keyed with the default it overrode. A tool whose default
//  changes — Examples, open while there is no tree — follows the new default
//  until the visitor toggles it again, which is how the element behaved when
//  the browser held the flag and the page withdrew the `open` attribute.
//
//  The element is still React: the tool bodies it holds are React views until
//  the page's own views are `Node` trees, and a `Node` disclosure cannot hold a
//  React child without a second rendering route. It holds no state of its own.
//
//  This lives in its own module rather than in `App.fs` because `App.js` boots
//  the page when it is imported, so nothing in it can be exercised headlessly;
//  `test/keystrokeRecompute.test.ts` renders the element directly.
// ============================================================================

open Fable.Core.JsInterop
open Feliz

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

/// Whether the element that raised `ev` is an open `<details>`.
let private isOpenTarget (ev: Browser.Types.Event) : bool =
  let target = ev.currentTarget
  not (isNull target) && (target?``open``: bool) = true

/// A collapsible tool panel, drawn open exactly when `openByDefault` says so.
/// `body` is called only while it is open; `onToggle` hears every change of the
/// element's own `open` attribute, whether a click or a withdrawn default made it.
let ToolDetails
  (props:
    {| title: string
       openByDefault: bool
       body: unit -> ReactElement
       onToggle: bool -> unit |})
  : ReactElement =
  Html.details
    [ prop.className "pg-tool"
      if props.openByDefault then
        prop.custom ("open", true)
      prop.custom (
        "onToggle",
        (fun (ev: Browser.Types.Event) ->
          let now = isOpenTarget ev

          if now <> props.openByDefault && not (isNull (box props.onToggle)) then
            props.onToggle now)
      )
      prop.children
        [ Html.summary [ prop.text props.title ]
          if props.openByDefault then
            Html.div [ prop.className "pg-tool-body"; prop.children [ props.body () ] ] ] ]
