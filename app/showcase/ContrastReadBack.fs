module Fuaran.Showcase.ContrastReadBack

// The contrast read-back shared by Infinite Skins and Bring Your Own Tokens: the
// browser's real computed colours under a themed stage (read by
// infinite-skins-audit.ts), run through the SHIPPED manifest-free WCAG
// derivation in Fuaran.UI.StyleObserver.Flags. Each page names its own stage.

open Fable.Core.JsInterop
open Fuaran.UI.StyleObserver
open Fuaran.UI.StyleObserver.Flags

let private readNodeStyles: string -> obj array =
  import "readNodeStyles" "./infinite-skins-audit.ts"

/// Builds an Rgba from a read-back object carrying numeric r, g, b and a fields.
let toRgba (o: obj) : Rgba =
  let r: float = o?r
  let g: float = o?g
  let b: float = o?b
  let a: float = o?a
  Rgba.rgba r g b a

/// The flags the derivation raises over every text-painting element under
/// `rootSelector`, each labelled by the element's text. Flagged elements only.
let audit (rootSelector: string) : (string * StyleFlag) list =
  readNodeStyles rootSelector
  |> Array.toList
  |> List.collect (fun o ->
    let label: string = o?label
    let layers: obj array = o?bgLayers

    let input: StyleInput =
      { Foreground = toRgba (o?fg)
        BackgroundLayers = layers |> Array.toList |> List.map toRgba
        FontFamily = None
        EmittedTone = None }

    Flags.derive StyleObserverOptions.defaults input |> List.map (fun f -> label, f))

let flagText (flag: StyleFlag) : string =
  match flag with
  | StyleFlag.ContrastBelowAA ratio -> sprintf "ContrastBelowAA – %.2f:1 (needs 4.5:1)" ratio
  | StyleFlag.InvisibleText ratio -> sprintf "InvisibleText – %.2f:1 (all but invisible)" ratio
  | StyleFlag.AccentIndistinct ratio -> sprintf "AccentIndistinct – %.2f:1" ratio
  | StyleFlag.TokenResolutionFailed slot -> sprintf "TokenResolutionFailed – %s" slot
  | StyleFlag.OffPaletteColour value -> sprintf "OffPaletteColour – %s" value
  | StyleFlag.UsageBudgetExceeded(t, _, o) -> sprintf "UsageBudgetExceeded – %s (%.0f%%)" t o
  | StyleFlag.ContrastBelowDeclaredFloor(role, ratio, floor) ->
    sprintf "ContrastBelowDeclaredFloor – %s %.2f:1 < %.2f:1" role ratio floor
