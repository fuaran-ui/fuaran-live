module Fuaran.Live.ModelTree

// ============================================================================
//  A model's tree inside the page's tree (Phase 2078).
//
//  The preview, Run mode, a live panel, an ask and the audience window each
//  draw a MODEL's tree, and each draws it as it always has: in its own state
//  scope, under its own runtime and its own binding sources, so the model's
//  tree never shares the page's runtime, store or link policy. The page's own
//  views are `Node` trees; this module is the one place a model's tree sits
//  inside one.
//
//  The page's view names a SLOT with `slot`: a `Custom` node of this module's
//  component, whose only prop is the slot's id, and records how the slot is
//  drawn. Only the page's runtime (`runtime`, the one the page draws its own
//  tree under) answers that component, and only in the page's own render
//  scope. A model's tree is never drawn under that runtime, so a model that
//  emits a `Custom` node naming the same module, component and slot id gets
//  the renderer's unregistered placeholder, as it gets for any component its
//  host does not serve.
//
//  One control the page owns is drawn the same way, under its own name: the
//  key field (`control`). The renderer's text control is controlled, and a
//  controlled input carries its value as the element's `value` attribute, so a
//  key typed into one would sit in the DOM. The page keeps that field
//  uncontrolled, outside `Node`, in a slot that says it is a page control and
//  not a model's tree.
//
//  Why a `Custom` node and not a `Mount`: the renderer draws a `Mount` guest in
//  a store keyed by the mount's scope, with the runtime the process-wide guest
//  seam grants and the host's sources; a model's tree here needs the runtime
//  its own surface states (the panel allow-list, the ask's deny-all, Run
//  mode's diagnostic runtime) and the sources its surface furnishes (Run mode's
//  program store), and the preview draws in no scope at all. The `Custom` route
//  keeps each draw exactly as it was, and needs no process-wide state beyond
//  the slots themselves.
// ============================================================================

open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

/// The module and component a slot is drawn as.
[<Literal>]
let ModuleId = "fuaran-live"

[<Literal>]
let ComponentId = "model-tree"

/// The component a page-owned control that must stay outside `Node` is drawn as.
[<Literal>]
let ControlComponentId = "page-control"

type private Draws = System.Collections.Generic.Dictionary<string, unit -> RenderedElement>

/// How each slot the page has placed is drawn, by slot id: the latest draw
/// the page's view recorded for it. Model trees and page controls apart.
let private slots = Draws()

let private controls = Draws()

let private place (draws: Draws) (componentId: string) (slotId: string) (draw: unit -> RenderedElement) : Node<'msg> =
  draws[slotId] <- draw
  Generated.mkCustom slotId ModuleId componentId (Map.ofList [ "slot", JStr slotId ])

/// A slot in the page's tree for a model's tree, drawn by `draw`. The page
/// calls this from its view each time it draws, so the slot always draws the
/// current tree.
let slot (slotId: string) (draw: unit -> RenderedElement) : Node<'msg> = place slots ComponentId slotId draw

/// A slot in the page's tree for a control the page owns that must stay
/// outside `Node` (the key field), drawn by `draw`.
let control (controlId: string) (draw: unit -> RenderedElement) : Node<'msg> =
  place controls ControlComponentId controlId draw

/// The draws of the component `componentId` names, if it is one of ours.
let private drawsOf (componentId: string) : Draws option =
  match componentId with
  | ComponentId -> Some slots
  | ControlComponentId -> Some controls
  | _ -> None

/// The renderer that draws a slot: the draw the page last recorded for the
/// slot its props name, or nothing.
let private drawSlot (draws: Draws) (props: Map<string, JVal>) : RenderedElement =
  match Map.tryFind "slot" props with
  | Some(JStr slotId) ->
    match draws.TryGetValue slotId with
    | true, draw -> draw ()
    | _ -> unbox null
  | _ -> unbox null

/// The draws a lookup names, when it names one of this module's components
/// from the page's own render scope (no scope: the page draws its tree in none).
let private ours (scope: string option) (moduleId: string) (componentId: string) : Draws option =
  if scope.IsNone && moduleId = ModuleId then
    drawsOf componentId
  else
    None

/// The runtime the page draws its own tree under: `inner`, which serves the
/// page's slots as well. Every other member, and every other component, is
/// `inner`'s.
let runtime (inner: Runtime.IFuaranRuntime) : Runtime.IFuaranRuntime =
  { new Runtime.IFuaranRuntime with
      member _.CanDispatch(action) = inner.CanDispatch(action)
      member _.Call(endpoint, onResult) = inner.Call(endpoint, onResult)
      member _.Notify(channel, payload) = inner.Notify(channel, payload)
      member _.Navigate(route) = inner.Navigate(route)
      member _.SetState(key, value) = inner.SetState(key, value)
      member _.InvokeAiTool(toolName, args) = inner.InvokeAiTool(toolName, args)
      member _.WriteToClipboard(text) = inner.WriteToClipboard(text)

      member _.ReadFileBody(file, encoding, onRead) =
        inner.ReadFileBody(file, encoding, onRead)

      member _.Warn(message) = inner.Warn(message)
      member _.LayoutObserver = inner.LayoutObserver

      member _.TryRenderCustom(moduleId, componentId, props) =
        inner.TryRenderCustom(moduleId, componentId, props)

      member _.TryGetCustomRenderer(moduleId, componentId) =
        inner.TryGetCustomRenderer(moduleId, componentId)

      member _.TryRenderCustomInScope(scope, moduleId, componentId, props) =
        match ours scope moduleId componentId with
        | Some draws -> Some(drawSlot draws props)
        | None -> inner.TryRenderCustomInScope(scope, moduleId, componentId, props)

      member _.TryGetCustomRendererInScope(scope, moduleId, componentId) =
        match ours scope moduleId componentId with
        | Some draws -> Some(drawSlot draws, None)
        | None -> inner.TryGetCustomRendererInScope(scope, moduleId, componentId)

      member _.TryLoadGuest(scopeId) = inner.TryLoadGuest(scopeId) }

/// The page's runtime: the renderer's own default runtime, serving the page's
/// slots as well. Held once, never built per draw.
let page: Runtime.IFuaranRuntime = runtime Runtime.diagnostic

/// How the page draws its own tree: under `page`, with the page's link policy
/// `egress`. Applied to the context of each draw of the page's tree (the shell's
/// draw today, `Live.treesWith`'s configure later), and to no model's tree.
let configure (egress: Sanitize.EgressPolicy) (ctx: Render.RenderContext<'msg>) : Render.RenderContext<'msg> =
  { ctx with
      Runtime = page
      Policy = { ctx.Policy with Egress = egress } }

/// Draw one of the page's own trees, its messages going to `dispatch`: under
/// `page`, with the page's link policy `egress`. Never a model's tree.
let draw (egress: Sanitize.EgressPolicy) (dispatch: 'msg -> unit) (node: Node<'msg>) : RenderedElement =
  Render.render (configure egress (Render.RenderContext.create BindingResolver.empty dispatch node)) node
