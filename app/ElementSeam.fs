module Fuaran.Live.ElementSeam

// ============================================================================
//  The two elements the playground draws outside `Node` (Phase 2078).
//
//  Every other element on the page is a `Fuaran.UI` node drawn by the renderer.
//  These two cannot be, and this file is the one place either is made:
//
//  * The key field. The renderer's text control is controlled: it writes what
//    was typed into the element's `value` attribute, so a key typed into it
//    would sit in the DOM. The key field stays an uncontrolled password input:
//    the browser holds what was typed, the page never reads it back, and each
//    keystroke goes to the provider's in-tab key store.
//  * A parity host frame. The two render hosts the parity pane compares are
//    pages of their own, framed side by side; the vocabulary has no frame, and
//    a model's tree must never be able to draw one, so the page draws it here.
//
//  Both are drawn through `ModelTree.control`, so a slot names each and only the
//  page's own render scope can draw it. `test/pureFuaranSurface.test.ts` allows
//  React here, and in no other playground file but the host-fidelity pane and
//  the theme mount.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.UI.Renderer

/// React's element constructor. The renderer's element is a React element at
/// run time; its type here is the renderer's opaque one.
[<Import("createElement", "react")>]
let private createElement (kind: string) (props: obj) : RenderedElement = jsNative

/// The key field: an uncontrolled, masked input, opted out of form autofill and
/// spellcheck (the value is a credential). `onInput` is handed each value as it
/// is typed and is the only reader of it.
let keyInput (className: string) (placeholder: string) (onInput: string -> unit) : RenderedElement =
  createElement
    "input"
    (createObj
      [ "className" ==> className
        "type" ==> "password"
        "autoComplete" ==> "off"
        "spellCheck" ==> false
        "placeholder" ==> placeholder
        "onChange" ==> (fun (ev: obj) -> onInput (string ev?target?value)) ])

/// A host frame: the page at `src`, titled `title` for assistive technology,
/// addressed by `frameId` (the pane posts its wire to the frame's window).
let frame (frameId: string) (className: string) (src: string) (title: string) : RenderedElement =
  createElement
    "iframe"
    (createObj
      [ "id" ==> frameId
        "className" ==> className
        "src" ==> src
        "title" ==> title ])
