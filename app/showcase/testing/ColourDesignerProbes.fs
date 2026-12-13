module Fuaran.Showcase.Testing.ColourDesignerProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for the Colour Designer Studio showcase
//  page (Phase 3157). Imported by `test/colourDesigner.test.ts` from the Fable
//  output and by nothing in the app.
// ============================================================================

open Fable.Core.JsInterop
open Fuaran.UI.ThemeManifest
open Fuaran.UI.ColourDesigner
open Fuaran.Showcase

module P = Fuaran.Showcase.ColourDesignerPage

let private summarize (model: StudioModel) : obj =
  let diags, bridgeVerify = P.verifyThemeAndManifest model.Resolved

  let errorCount =
    diags
    |> List.filter (fun d -> d.Severity = DiagnosticSeverity.Error)
    |> List.length

  let violations = ThemeBridge.VerificationResult.violations bridgeVerify
  let bridgePassed = ThemeBridge.VerificationResult.passed bridgeVerify
  let scopedCss = P.emitScopedPreviewCss model.PreviewMode model.Resolved
  let fullCss = Compiler.emitCss model.Resolved
  let themeJson = P.exportThemeManifestJson model.Resolved
  let specJson = ThemeSpecification.encode model.Spec
  let briefJson = ChromaticBrief.encode model.Brief

  createObj
    [ "grammarId" ==> model.SelectedGrammarId
      "grammarIds" ==> (model.Grammars |> List.map _.Id |> Array.ofList)
      "briefName" ==> model.Brief.Name
      "colourValueCount" ==> ResolvedTheme.colourValueCount model.Resolved
      "cssVarCount" ==> ResolvedTheme.TotalCssVariableCount
      "scopedCss" ==> scopedCss
      "fullCss" ==> fullCss
      "themeJson" ==> themeJson
      "specJson" ==> specJson
      "briefJson" ==> briefJson
      "verifyPassed" ==> (errorCount = 0 && bridgePassed)
      "compilerErrorCount" ==> errorCount
      "bridgeViolationCount" ==> List.length violations
      "chartFindingCount" ==> List.length bridgeVerify.ChartPalette
      "lightChromePolarity"
      ==> SurfacePolarity.toString model.Resolved.Light.Chrome.Polarity
      "lightCanvasBg" ==> model.Resolved.Light.Canvas.Baselines.SurfaceBg
      "lightChromeBg" ==> model.Resolved.Light.Chrome.Baselines.SurfaceBg
      "brandFg" ==> model.Resolved.Light.Canvas.Tones.Brand.Fg
      "importStatus" ==> (model.ImportStatus |> Option.defaultValue "")
      "compileError" ==> (model.CompileError |> Option.defaultValue "") ]

/// Inspect the initial `Studio.init ()` state.
let initState () : obj = Studio.init () |> summarize

/// Switch grammar in `Studio.init ()` and return the compiled summary.
let switchGrammar (grammarId: string) : obj =
  Studio.init () |> Studio.update (StudioMsg.SelectGrammar grammarId) |> summarize

/// Tune brief knobs and preview mode, returning the compiled summary.
let tuneAndCompile (grammarId: string) (hue: float) (chroma: float) (paperTemp: float) (previewMode: string) : obj =
  let mode =
    if previewMode = "Dark" then
      ThemeMode.Dark
    else
      ThemeMode.Light

  Studio.init ()
  |> Studio.update (StudioMsg.SelectGrammar grammarId)
  |> Studio.update (StudioMsg.SetIdentityHue hue)
  |> Studio.update (StudioMsg.SetIdentityChroma chroma)
  |> Studio.update (StudioMsg.SetPaperTemperature paperTemp)
  |> Studio.update (StudioMsg.SetPreviewMode mode)
  |> summarize

/// Export `ThemeManifest` JSON via `Compiler.toThemeManifest`, decode it back,
/// run `ThemeBridge.verify`, and verify `Brief.fromThemeManifestJson` seeding.
let roundTripManifest (grammarId: string) : obj =
  let model = Studio.init () |> Studio.update (StudioMsg.SelectGrammar grammarId)

  let manifest = Compiler.toThemeManifest model.Resolved
  let json = Encode.encode manifest

  let decodedOk, decodedTokenCount =
    match Decode.decode json with
    | Ok m -> true, List.length m.Tokens
    | Error _ -> false, 0

  let verify = ThemeBridge.verify manifest
  let passed = ThemeBridge.VerificationResult.passed verify

  let seededOk, seededName =
    match Brief.fromThemeManifestJson grammarId json with
    | Ok b -> true, b.Name
    | Error _ -> false, ""

  createObj
    [ "decodedOk" ==> decodedOk
      "decodedTokenCount" ==> decodedTokenCount
      "verifyPassed" ==> passed
      "violationCount"
      ==> List.length (ThemeBridge.VerificationResult.violations verify)
      "chartFindingCount" ==> List.length verify.ChartPalette
      "seededOk" ==> seededOk
      "seededName" ==> seededName ]

/// Exercise `ColourDesignerPage.importClientJson` on an arbitrary string.
let importPayload (rawJson: string) : obj =
  Studio.init () |> P.importClientJson rawJson |> summarize
