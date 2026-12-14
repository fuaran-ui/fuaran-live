module Fuaran.Showcase.Receiver

// ============================================================================
//  HOST 2 – the bare receiver (/receiver.html).
//
//  Mounts `Teleport.mountReceiver` directly via `Fuaran.UI.MVU.Live.treesWith`
//  with `ThemeMount.applyThemeVariablesOnly Defaults.theme` — zero Feliz, zero
//  Elmish, zero raw HTML.
// ============================================================================

open Fable.Core.JsInterop
open Fuaran.UI
open Fuaran.UI.Renderer
open Fuaran.Live
open Fuaran.Showcase

// Same stylesheet contract as the site shell: reference CSS -> brand tokens ->
// shell CSS -> icon glyphs.
importSideEffects "@fuaran-ui/renderer/css"
importSideEffects "../brand/fuaran-brand.css"
importSideEffects "./app.css"
importSideEffects "../icon-glyphs.css"

ThemeMount.applyThemeVariablesOnly Defaults.theme

Teleport.mountReceiver "fuaran-receiver-root" (BrowserRuntime.createPermissive ())
