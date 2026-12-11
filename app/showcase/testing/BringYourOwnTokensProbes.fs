module Fuaran.Showcase.Testing.BringYourOwnTokensProbes

// ============================================================================
//  TEST-ONLY. The headless surface of the Bring Your Own Tokens page
//  (Phase 3093). Imported by test/bringYourOwnTokens.test.ts from the Fable
//  output and by nothing in the app. Every function runs the page's own
//  pipeline – `ingest`, `bind`, `emit` – so the suite checks what the page
//  mounts, not a second implementation of it.
// ============================================================================

open Fable.Core.JsInterop
open Fuaran.UI.ThemeManifest
open Fuaran.UI.ThemeManifest.ThemeBridge
open Fuaran.UI.StyleObserver

module B = Fuaran.Showcase.BringYourOwnTokens

let private presetByLabel (label: string) : B.Preset =
  match B.presets |> List.tryFind (fun p -> p.Label = label) with
  | Some p -> p
  | None -> failwithf "no preset %s" label

/// Every preset's label, in page order.
let presetLabels: string array = B.presets |> List.map _.Label |> Array.ofList

/// A preset's text.
let presetText (label: string) : string = (presetByLabel label).Text

/// `css` or `dtcg`.
let presetFormat (label: string) : string =
  match (presetByLabel label).Format with
  | B.Format.CssCustomProperties -> "css"
  | B.Format.Dtcg -> "dtcg"

/// The page's input cap.
let maxInputChars: int = B.MaxInputChars

/// The reference layer the page mounts under the visitor's bridge.
let referenceLayer: string = B.referenceLayer

let private reason (r: RefusalReason) =
  match r with
  | RefusalReason.UnsafeValue -> "UnsafeValue"
  | RefusalReason.InvalidName -> "InvalidName"

/// Run `text`, read as `format` (`css` | `dtcg`), through the page's pipeline
/// with the named preset's bindings, and report what the page would mount and
/// list: `{ error; css; mapped; refused; fallbacks; unused }`, where `mapped`
/// is `var|token|rhs` and `refused` is `var|token|reason`.
let run (format: string) (text: string) (bindingsOf: string) : obj =
  let fmt =
    if format = "dtcg" then
      B.Format.Dtcg
    else
      B.Format.CssCustomProperties

  match B.ingest fmt text with
  | Error why -> createObj [ "error" ==> why ]
  | Ok m ->
    match B.emit (B.bind (B.presetBindings (presetByLabel bindingsOf)) m) with
    | Error _ -> createObj [ "error" ==> "UnsafeScope" ]
    | Ok r ->
      createObj
        [ "error" ==> ""
          "css" ==> r.Css
          "mapped"
          ==> (r.Coverage.Mapped
               |> List.map (fun x -> $"{x.FuaranVar}|{x.HostToken}|{x.Rhs}")
               |> Array.ofList)
          "refused"
          ==> (r.Coverage.Refused
               |> List.map (fun x -> $"{x.FuaranVar}|{x.HostToken}|{reason x.Reason}")
               |> Array.ofList)
          "fallbacks" ==> (r.Coverage.Fallbacks |> List.map _.FuaranVar |> Array.ofList)
          "unused" ==> (r.Coverage.UnusedHostTokens |> Array.ofList) ]

/// `true` when binding changes a projected manifest's role bindings and
/// nothing else, for the named preset.
let bindTouchesOnlyRoles (label: string) : bool =
  let p = presetByLabel label

  match B.ingest p.Format p.Text with
  | Error _ -> false
  | Ok m ->
    let bound = B.bind (B.presetBindings p) m

    bound.Tokens = m.Tokens
    && bound.Meta = m.Meta
    && bound.Invariants = m.Invariants
    && bound.Roles <> m.Roles

/// The value each contract variable renders as on the stage: the bridge's
/// mapped value, else (fallback or refusal) its reference default.
let private stageValues (coverage: CoverageReport) : Map<string, string> =
  [ yield! coverage.Fallbacks |> List.map (fun f -> f.FuaranVar, f.ReferenceDefault)
    yield! coverage.Refused |> List.map (fun r -> r.FuaranVar, r.ReferenceDefault)
    yield! coverage.Mapped |> List.map (fun m -> m.FuaranVar, m.Rhs) ]
  |> Map.ofList

/// The shipped StyleObserver derivation over every tone's text colour as
/// `text` (read as `format`, bound with the named preset's bindings) leaves the
/// stage: each tone's foreground over its own background and over the page
/// surface. Returns one `pair: flag` line per flag; an empty array is a set
/// that clears WCAG AA on every pair. The in-page audit runs the same
/// derivation over the DOM's computed colours; this suite runs in Node with no
/// DOM, so it reads the colours the emitted stylesheet resolves each pair to.
let contrastFlags (format: string) (text: string) (bindingsOf: string) : string array =
  let fmt =
    if format = "dtcg" then
      B.Format.Dtcg
    else
      B.Format.CssCustomProperties

  match
    B.ingest fmt text
    |> Result.map (B.bind (B.presetBindings (presetByLabel bindingsOf)))
  with
  | Error why -> [| "ingest: " + why |]
  | Ok m ->
    match B.emit m with
    | Error _ -> [| "emit: UnsafeScope" |]
    | Ok r ->
      let values = stageValues r.Coverage

      let colour (var: string) =
        match Map.tryFind var values |> Option.bind Rgba.tryParseHex with
        | Some c -> c
        | None -> failwithf "%s does not resolve to a hex colour" var

      [| for tone in B.toneRoles do
           let t = (ManifestRole.toneToString tone).ToLowerInvariant()

           for bgVar in [ $"--fuaran-tone-{t}-bg"; "--fuaran-tone-default-bg" ] do
             let input: Flags.StyleInput =
               { Foreground = colour $"--fuaran-tone-{t}-fg"
                 BackgroundLayers = [ colour bgVar ]
                 FontFamily = None
                 EmittedTone = None }

             for f in Flags.derive StyleObserverOptions.defaults input do
               yield $"tone-{t}-fg over {bgVar}: %A{f}" |]
