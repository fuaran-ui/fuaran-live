module Fuaran.Showcase.ColourDesignerPage

// ============================================================================
//  Colour Designer Studio — public interactive multi-grammar theme compiler
//  workbench (Phase 3157).
//
//  Mounts the portable `Fuaran.UI.ColourDesigner.Studio` MVU workbench
//  (`Studio.init` / `Studio.update` / `Studio.view`) alongside:
//    1. A live scoped preview pane whose `<style>` block is emitted solely from
//       the compiled `ResolvedTheme` under `.cd-preview-stage` (never `:root`,
//       so editing grammars, hues, paper warmth, or dark mode re-skins only the
//       preview stage and never the showcase shell);
//    2. Client-only JSON import (accepting DesignLanguageSpec, ChromaticBrief,
//       ThemeSpecification, or ThemeManifest seed JSON via FileReader or paste);
//    3. Client-only download of compiled `theme.json` (ThemeManifest via
//       `Compiler.toThemeManifest`), `theme.css` (`Compiler.emitCss`),
//       `theme.scoped.css`, `theme-spec.json`, and `brief.json` — zero server
//       persistence and zero network egress.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Feliz
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.Renderer.Feliz
open Fuaran.UI.ThemeManifest
open Fuaran.UI.ColourDesigner

/// Fixed container class for the live scoped preview pane. Never user-supplied,
/// and never `:root`, so theme edits stay isolated inside the preview stage.
[<Literal>]
let PreviewStageClass = "cd-preview-stage"

/// Modifier class added to `.cd-preview-stage` when `StudioModel.PreviewMode`
/// is `ThemeMode.Dark`.
[<Literal>]
let PreviewDarkClass = "cd-preview-dark"

/// Maximum character count accepted by the client-only file importer.
[<Literal>]
let MaxImportChars = 131072

let private renderTree (dispatch: 'msg -> unit) (node: Node<'msg>) : ReactElement =
  Render.renderWithSources BindingResolver.empty dispatch node |> Rendered.toReact

let private formatRuleBlock (selector: string) (pairs: (string * string) list) : string =
  let decls =
    pairs |> List.map (fun (k, v) -> sprintf "  %s: %s;" k v) |> String.concat "\n"

  sprintf "%s {\n%s\n}" selector decls

/// Emit a scoped stylesheet for `resolved` under `.cd-preview-stage` (never
/// `:root`) for `mode`. Every declaration is produced and validated through
/// `Compiler.rootCssVariables`, `Compiler.darkCanvasDiffVariables`, and
/// `Compiler.surfaceDiffVariables` (which enforce
/// `EmissionGrammar.isSafeStylesheetValue`).
let tryEmitScopedPreviewCss (mode: ThemeMode) (resolved: ResolvedTheme) : Result<string, string> =
  let stageSel = "." + PreviewStageClass

  let nonCanvasSurfaces =
    [ ConcreteSurface.Region
      ConcreteSurface.Sunken
      ConcreteSurface.Chrome
      ConcreteSurface.Overlay ]

  match Compiler.rootCssVariables resolved with
  | Error e -> Error(Compiler.describeError e)
  | Ok rootVars ->
    let blocks = ResizeArray<string>()
    let mutable errOpt: string option = None

    blocks.Add(formatRuleBlock stageSel rootVars)

    let scopePrefix =
      match mode with
      | ThemeMode.Light -> stageSel
      | ThemeMode.Dark ->
        match Compiler.darkCanvasDiffVariables resolved with
        | Error e ->
          errOpt <- Some(Compiler.describeError e)
          stageSel + "." + PreviewDarkClass
        | Ok [] -> stageSel + "." + PreviewDarkClass
        | Ok darkVars ->
          let darkSel = stageSel + "." + PreviewDarkClass
          blocks.Add(formatRuleBlock darkSel darkVars)
          darkSel

    for surf in nonCanvasSurfaces do
      if errOpt.IsNone then
        match Compiler.surfaceDiffVariables resolved mode surf with
        | Error e -> errOpt <- Some(Compiler.describeError e)
        | Ok [] -> ()
        | Ok diffVars ->
          let slug = ConcreteSurface.cssSlug surf

          let sel =
            sprintf "%s .fuaran-surface-%s, %s [data-fuaran-surface=\"%s\"]" scopePrefix slug scopePrefix slug

          blocks.Add(formatRuleBlock sel diffVars)

    match errOpt with
    | Some err -> Error err
    | None ->
      let last = blocks.Count - 1

      let sheet =
        [ for i = 0 to last do
            yield blocks[i] ]
        |> String.concat "\n\n"

      Ok(sheet.Replace("<", "\\3c ").Replace(">", "\\3e "))

/// Emit scoped preview CSS for `mode` and `resolved`, returning empty string on
/// error.
let emitScopedPreviewCss (mode: ThemeMode) (resolved: ResolvedTheme) : string =
  match tryEmitScopedPreviewCss mode resolved with
  | Ok css -> css
  | Error _ -> ""

/// Project `resolved` to a canonical v1 `ThemeManifest` JSON string (`theme.json`).
let exportThemeManifestJson (resolved: ResolvedTheme) : string =
  Compiler.toThemeManifest resolved |> Encode.encode

/// Verify `resolved` through both `Compiler.verifyResolvedTheme` and
/// `ThemeBridge.verify` on its projected `ThemeManifest`.
let verifyThemeAndManifest (resolved: ResolvedTheme) : CompileDiagnostic list * ThemeBridge.VerificationResult =
  let diags = Compiler.verifyResolvedTheme resolved
  let manifestCheck = Compiler.toThemeManifest resolved |> ThemeBridge.verify
  diags, manifestCheck

/// Import a client-only JSON string as a `DesignLanguageSpec`,
/// `ThemeSpecification`, `ChromaticBrief`, or `ThemeManifest` seed into `model`.
let importClientJson (rawJson: string) (model: StudioModel) : StudioModel =
  if isNull rawJson || rawJson.Trim() = "" then
    { model with
        ImportStatus = Some "Import ignored: empty JSON payload." }
  elif rawJson.Length > MaxImportChars then
    { model with
        ImportStatus =
          Some(sprintf "Import refused: %d characters exceeds the %d-character limit." rawJson.Length MaxImportChars) }
  else
    match DesignLanguageSpec.decode rawJson with
    | Ok _ ->
      model
      |> Studio.update (StudioMsg.UpdateGrammarImportText rawJson)
      |> Studio.update StudioMsg.ImportGrammarJson
    | Error _ ->
      match ThemeSpecification.decode rawJson with
      | Ok _ ->
        model
        |> Studio.update (StudioMsg.UpdateSpecImportText rawJson)
        |> Studio.update StudioMsg.ImportSpecJson
      | Error _ ->
        match ChromaticBrief.decode rawJson with
        | Ok _ ->
          model
          |> Studio.update (StudioMsg.UpdateBriefImportText rawJson)
          |> Studio.update StudioMsg.ImportBriefJson
        | Error _ ->
          match Brief.fromThemeManifestJson model.SelectedGrammarId rawJson with
          | Ok seededBrief ->
            let encoded = ChromaticBrief.encode seededBrief

            let updated =
              model
              |> Studio.update (StudioMsg.UpdateBriefImportText encoded)
              |> Studio.update StudioMsg.ImportBriefJson

            { updated with
                ImportStatus = Some(sprintf "Seeded ChromaticBrief from ThemeManifest '%s'." seededBrief.Name) }
          | Error err ->
            { model with
                ImportStatus =
                  Some(
                    "Import refused: expected DesignLanguageSpec, ThemeSpecification, ChromaticBrief, or ThemeManifest JSON ("
                    + JsonCodec.renderError err
                    + ")."
                  ) }

/// Client-only Blob download (zero network egress). Mirrors the browser
/// `EffectPorts.Download` helper in `app/Byok.fs` with a deferred object-URL
/// revoke so Firefox finishes reading the blob before cleanup.
let private triggerClientDownload (filename: string) (contents: string) (mime: string) : unit =
  emitJsStatement
    (contents, mime, filename)
    "const __blob = new Blob([$0], { type: $1 });
     const __url = URL.createObjectURL(__blob);
     const __a = document.createElement('a');
     __a.href = __url;
     __a.download = $2;
     __a.click();
     setTimeout(function () { URL.revokeObjectURL(__url); }, 30000);"

let private readLocalFileText (file: obj) (onLoaded: string -> unit) : unit =
  emitJsStatement
    (file, onLoaded)
    "if (!$0) return;
     const __reader = new FileReader();
     __reader.onload = function () {
       if (typeof __reader.result === 'string') $1(__reader.result);
     };
     __reader.readAsText($0);"

let private activeGrammarName (model: StudioModel) : string =
  model.Grammars
  |> List.tryFind (fun g -> g.Id = model.SelectedGrammarId)
  |> Option.map _.Name
  |> Option.defaultValue model.SelectedGrammarId

let private buildPreviewChromeTree (model: StudioModel) : Node<unit> =
  let chromePalette =
    ResolvedTheme.surfacePalette model.PreviewMode ConcreteSurface.Chrome model.Resolved

  Fuaran.box
    "cd-preview-chrome-box"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Children =
          [ Fuaran.heading
              "cd-preview-chrome-title"
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Chrome Rail" }
            Fuaran.badge
              "cd-preview-polarity-badge"
              { Defaults.badge with
                  Label =
                    TextSource.Literal(
                      sprintf "%s · %s" (SurfacePolarity.toString chromePalette.Polarity) model.SelectedGrammarId
                    )
                  Variant = BadgeVariant.Brand }
            Fuaran.text
              "cd-preview-chrome-note"
              (sprintf
                "Surface %s · Ink %s. Warm Paper inverts Light Chrome while keeping Canvas light."
                chromePalette.Baselines.SurfaceBg
                chromePalette.Baselines.PrimaryInk) ] }

let private buildPreviewCanvasTree (model: StudioModel) : Node<unit> * Node<unit> =
  let canvasPalette =
    ResolvedTheme.surfacePalette model.PreviewMode ConcreteSurface.Canvas model.Resolved

  let seriesRows: Fuaran.UI.Types.Row list =
    [ Map.ofList [ "quarter", box "Q1"; "baseline", box 112.0; "compiled", box 128.0 ]
      Map.ofList [ "quarter", box "Q2"; "baseline", box 121.0; "compiled", box 139.0 ]
      Map.ofList [ "quarter", box "Q3"; "baseline", box 118.0; "compiled", box 134.0 ]
      Map.ofList [ "quarter", box "Q4"; "baseline", box 130.0; "compiled", box 152.0 ] ]

  let regionTree =
    Fuaran.box
      "cd-preview-region-box"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
          Children =
            [ Fuaran.heading
                "cd-preview-region-heading"
                { Defaults.heading with
                    Level = 3
                    Text = TextSource.Literal(sprintf "%s — Canvas & Region" (activeGrammarName model)) }
              Fuaran.text
                "cd-preview-region-sub"
                (sprintf
                  "Canvas %s · Ink %s · Brand %s / OnSolid %s"
                  canvasPalette.Baselines.SurfaceBg
                  canvasPalette.Baselines.PrimaryInk
                  canvasPalette.Tones.Brand.Fg
                  canvasPalette.Tones.Brand.OnSolid)
              Fuaran.box
                "cd-preview-buttons"
                { Defaults.box with
                    Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                    Children =
                      [ Fuaran.button
                          "cd-preview-btn-brand"
                          { Defaults.button with
                              Label = TextSource.Literal "Brand Primary"
                              Variant = ButtonVariant.Primary }
                        |> Node.withTone ToneVariant.Brand
                        Fuaran.button
                          "cd-preview-btn-secondary"
                          { Defaults.button with
                              Label = TextSource.Literal "Secondary"
                              Variant = ButtonVariant.Secondary }
                        Fuaran.button
                          "cd-preview-btn-critical"
                          { Defaults.button with
                              Label = TextSource.Literal "Critical"
                              Variant = ButtonVariant.Destructive } ] }
              Fuaran.box
                "cd-preview-metrics"
                { Defaults.box with
                    Layout = BoxLayout.Grid(3, None, None)
                    Children =
                      [ Fuaran.metric
                          "cd-preview-metric-slots"
                          { Defaults.metric with
                              Label = TextSource.Literal "Resolved slots"
                              Value = Binding.Static(Some(float (ResolvedTheme.colourValueCount model.Resolved)))
                              Format = CellFormat.Number(Some 0, None)
                              Tone = ToneVariant.Brand }
                        Fuaran.metric
                          "cd-preview-metric-cvd"
                          { Defaults.metric with
                              Label = TextSource.Literal "Min adj CVD ΔE"
                              Value = Binding.Static(Some model.ChartBaselineCvdDeltaE)
                              Format = CellFormat.Number(Some 1, None)
                              Tone = ToneVariant.Success }
                        Fuaran.metric
                          "cd-preview-metric-vars"
                          { Defaults.metric with
                              Label = TextSource.Literal "Scoped CSS vars"
                              Value = Binding.Static(Some(float ResolvedTheme.TotalCssVariableCount))
                              Format = CellFormat.Number(Some 0, None) } ] } ] }

  let sunkenTree =
    Fuaran.box
      "cd-preview-sunken-box"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
          Children =
            [ Fuaran.callout
                "cd-preview-callout"
                { Defaults.callout with
                    Tone = ToneVariant.Info
                    Heading = Some(TextSource.Literal "Sunken Surface Specimen")
                    Body =
                      TextSource.Literal
                        "All tone ramps, borders, focus rings, and chart series update deterministically from the compiled ResolvedTheme." }
              Fuaran.chart
                "cd-preview-chart"
                { Defaults.chart with
                    Kind = ChartKind.Bar
                    Source = Binding.Static(Some(List.toSeq seriesRows))
                    XField = "quarter"
                    YFields = [ "baseline"; "compiled" ]
                    Title = Some(TextSource.Literal "Series Palette Preview") } ] }

  regionTree, sunkenTree

[<ReactComponent>]
let private ColourDesignerView () : ReactElement =
  let initialModel = React.useMemo ((fun () -> Studio.init ()), [||])
  let model, setModel = React.useStateWithUpdater initialModel

  let dispatch (msg: StudioMsg) =
    setModel (fun cur -> Studio.update msg cur)

  let scopedCss = emitScopedPreviewCss model.PreviewMode model.Resolved
  let fullCss = Compiler.emitCss model.Resolved
  let themeJson = exportThemeManifestJson model.Resolved
  let themeSpecJson = ThemeSpecification.encode model.Spec
  let briefJson = ChromaticBrief.encode model.Brief
  let compilerDiags, bridgeVerify = verifyThemeAndManifest model.Resolved
  let bridgePassed = ThemeBridge.VerificationResult.passed bridgeVerify
  let bridgeViolations = ThemeBridge.VerificationResult.violations bridgeVerify

  let grammarBar =
    Html.div
      [ prop.className "cd-toolbar"
        prop.children
          [ Html.div
              [ prop.className "cd-toolbar-group"
                prop.children
                  [ yield Html.span [ prop.className "cd-toolbar-label"; prop.text "Grammar:" ]
                    for g in model.Grammars ->
                      Html.button
                        [ prop.className (
                            if g.Id = model.SelectedGrammarId then
                              "byot-chip byot-chip-on"
                            else
                              "byot-chip"
                          )
                          prop.text g.Name
                          prop.onClick (fun _ -> dispatch (StudioMsg.SelectGrammar g.Id)) ] ] ]
            Html.div
              [ prop.className "cd-toolbar-group"
                prop.children
                  [ yield Html.span [ prop.className "cd-toolbar-label"; prop.text "Preview:" ]
                    for mode, lbl in [ ThemeMode.Light, "Light"; ThemeMode.Dark, "Dark" ] ->
                      Html.button
                        [ prop.className (
                            if mode = model.PreviewMode then
                              "byot-chip byot-chip-on"
                            else
                              "byot-chip"
                          )
                          prop.text lbl
                          prop.onClick (fun _ -> dispatch (StudioMsg.SetPreviewMode mode)) ] ] ] ] ]

  let importExportBar =
    Html.div
      [ prop.className "cd-actions"
        prop.children
          [ Html.label
              [ prop.className "cd-file-label byot-chip"
                prop.children
                  [ Html.span [ prop.text "Import JSON file (grammar / brief / spec / theme.json)" ]
                    Html.input
                      [ prop.type' "file"
                        prop.accept ".json,application/json"
                        prop.className "cd-file-input"
                        prop.onChange (fun (ev: Browser.Types.Event) ->
                          let files: obj array = ev.target?files

                          if not (isNull (box files)) && files.Length > 0 then
                            readLocalFileText files.[0] (fun txt -> setModel (fun cur -> importClientJson txt cur))) ] ] ]
            Html.button
              [ prop.className "byot-chip"
                prop.text "Download theme.json"
                prop.onClick (fun _ -> triggerClientDownload "theme.json" themeJson "application/json") ]
            Html.button
              [ prop.className "byot-chip"
                prop.text "Download theme.css"
                prop.onClick (fun _ -> triggerClientDownload "theme.css" fullCss "text/css") ]
            Html.button
              [ prop.className "byot-chip"
                prop.text "Download theme.scoped.css"
                prop.onClick (fun _ -> triggerClientDownload "theme.scoped.css" scopedCss "text/css") ]
            Html.button
              [ prop.className "byot-chip"
                prop.text "Download theme-spec.json"
                prop.onClick (fun _ -> triggerClientDownload "theme-spec.json" themeSpecJson "application/json") ]
            Html.button
              [ prop.className "byot-chip"
                prop.text "Download brief.json"
                prop.onClick (fun _ -> triggerClientDownload "brief.json" briefJson "application/json") ] ] ]

  let stageClass =
    if model.PreviewMode = ThemeMode.Dark then
      PreviewStageClass + " " + PreviewDarkClass
    else
      PreviewStageClass

  let chromeTree = buildPreviewChromeTree model
  let regionTree, sunkenTree = buildPreviewCanvasTree model

  let verifyBanner =
    let errorCount =
      compilerDiags
      |> List.filter (fun d -> d.Severity = DiagnosticSeverity.Error)
      |> List.length

    let ok = errorCount = 0 && bridgePassed

    Html.div
      [ prop.className "sk-auditor"
        prop.children
          [ Html.div
              [ prop.className "sk-auditor-head"
                prop.children
                  [ Html.span
                      [ prop.className (
                          if ok then
                            "sk-audit-dot sk-audit-ok"
                          else
                            "sk-audit-dot sk-audit-bad"
                        ) ]
                    Html.span
                      [ prop.className "sk-auditor-title"
                        prop.text (
                          sprintf
                            "Compiler & ThemeBridge.verify · %d compiler errors · %d manifest contrast violations · %d chart findings"
                            errorCount
                            (List.length bridgeViolations)
                            (List.length bridgeVerify.ChartPalette)
                        ) ] ] ] ] ]

  let studioPanel =
    Exhibit.panel
      "1 · Interactive Colour Designer Studio"
      "Portable Fable-compiled Fuaran.UI.ColourDesigner.Studio MVU workbench. Switch between Fuaran Reference and the synthetic Apache-2.0 Fuaran Warm Paper grammar, tune OKLCH hue/chroma/warmth/floors, inspect all 10 surface contexts, run Machado (2009) CVD simulation, optimise 8! chart palette order, or import/export JSON."
      [ grammarBar
        importExportBar
        (match model.ImportStatus with
         | Some msg -> Html.p [ prop.className "cd-status"; prop.text msg ]
         | None -> Html.none)
        Html.div
          [ prop.className "cd-studio-host"
            prop.children [ renderTree dispatch (Studio.view model) ] ] ]

  let previewPanel =
    Exhibit.panel
      "2 · Live scoped preview & verification"
      "Styled solely by CSS custom properties scoped to .cd-preview-stage (never :root), emitted from the compiled ResolvedTheme and verified through ThemeBridge.verify."
      [ Html.div
          [ prop.className stageClass
            prop.children
              [ Html.style [ prop.text scopedCss ]
                Html.div
                  [ prop.className "cd-preview-layout"
                    prop.children
                      [ Html.div
                          [ prop.className "cd-preview-rail fuaran-surface-chrome"
                            prop.custom ("data-fuaran-surface", "chrome")
                            prop.children [ Exhibit.renderStatic chromeTree ] ]
                        Html.div
                          [ prop.className "cd-preview-canvas fuaran-surface-canvas"
                            prop.custom ("data-fuaran-surface", "canvas")
                            prop.children
                              [ Html.div
                                  [ prop.className "cd-preview-region fuaran-surface-region"
                                    prop.custom ("data-fuaran-surface", "region")
                                    prop.children [ Exhibit.renderStatic regionTree ] ]
                                Html.div
                                  [ prop.className "cd-preview-sunken fuaran-surface-sunken"
                                    prop.custom ("data-fuaran-surface", "sunken")
                                    prop.children [ Exhibit.renderStatic sunkenTree ] ] ] ] ] ] ] ]
        verifyBanner ]

  Exhibit.shell
    "colour-designer"
    "Colour Designer Studio"
    "Compile a ChromaticBrief against a pure-data DesignLanguageSpec grammar into a WCAG-solved ThemeSpecification, 1,220-value ResolvedTheme, ThemeManifest (theme.json), and scoped CSS variables — live in your browser, with multi-grammar switching and zero server egress."
    [ studioPanel
      previewPanel
      Exhibit.wireDrawer "Compiled ThemeSpecification JSON (*.theme-spec.json)" themeSpecJson ]
    [ Exhibit.Claim.Verified
        "The full Fuaran.UI.ColourDesigner package (OKLCH solver, Machado 2009 CVD simulator, 8! chart palette optimiser, compiler, and Studio MVU workbench) runs natively in your browser via Fable."
      Exhibit.Claim.Verified
        "Switching between Fuaran Reference (fuaran-reference) and Fuaran Warm Paper (fuaran-warm-paper) changes surface polarity rules live, including the inverted dark Chrome rail beside a warm paper Canvas."
      Exhibit.Claim.Verified
        "Preview styling injects CSS variables only into .cd-preview-stage after EmissionGrammar.isSafeStylesheetValue checks — never :root, and never raw unvalidated user CSS."
      Exhibit.Claim.Verified
        "JSON import (DesignLanguageSpec, ChromaticBrief, ThemeSpecification, or ThemeManifest seed) and downloads (theme.json, theme.css, theme.scoped.css, theme-spec.json, brief.json) execute wholly client-side via FileReader and Blob URLs."
      Exhibit.Claim.Limit
        "Nothing is saved to a server or persisted beyond this browser tab; closing or reloading resets the Studio to Fuaran Reference defaults."
      Exhibit.Claim.Limit
        "Only public Apache-2.0 baseline grammars (Fuaran Reference and Fuaran Warm Paper) ship with this showcase; private brand grammars can be imported locally by JSON file or paste." ]

let page: ReactElement = ColourDesignerView()
