module Fuaran.Showcase.ColourDesignerPage

// ============================================================================
//  Colour Designer Studio — public interactive multi-grammar theme compiler
//  workbench (Phase 3157).
//
//  Mounts the portable `Fuaran.UI.ColourDesigner.Studio` MVU workbench
//  (`Studio.init` / `Studio.update` / `Studio.view`) alongside:
//    1. A live preview stage themed by a container-scoped theme
//       (`Fuaran.withThemeScope`) whose every value is the compiled
//       `ResolvedTheme`'s own, validated twice: by the compiler's emitter and
//       by the scope's grammar. Nothing reaches `:root`, so editing grammars,
//       hues, paper warmth, or dark mode re-skins only the preview stage and
//       never the showcase shell; a value the scope refuses is counted aloud;
//    2. Client-only JSON import (accepting DesignLanguageSpec, ChromaticBrief,
//       ThemeSpecification, or ThemeManifest seed JSON by file or paste);
//    3. Client-only download of compiled `theme.json` (ThemeManifest via
//       `Compiler.toThemeManifest`), `theme.css` (`Compiler.emitCss`),
//       `theme.scoped.css`, `theme-spec.json`, and `brief.json` — zero server
//       persistence and zero network egress.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer
open Fuaran.UI.ThemeManifest
open Fuaran.UI.ColourDesigner

/// Fixed selector class the downloadable `theme.scoped.css` is written under.
/// Never user-supplied, and never `:root`.
[<Literal>]
let PreviewStageClass = "cd-preview-stage"

/// Modifier class the downloadable stylesheet keys its Dark-mode block on.
[<Literal>]
let PreviewDarkClass = "cd-preview-dark"

/// Maximum character count accepted by the client-only file importer.
[<Literal>]
let MaxImportChars = 131072

let private formatRuleBlock (selector: string) (pairs: (string * string) list) : string =
  let decls =
    pairs |> List.map (fun (k, v) -> sprintf "  %s: %s;" k v) |> String.concat "\n"

  sprintf "%s {\n%s\n}" selector decls

/// Emit the downloadable scoped stylesheet (`theme.scoped.css`) for `resolved`
/// under `.cd-preview-stage` (never `:root`) for `mode`. Every declaration is produced and validated through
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

/// Emit the downloadable scoped stylesheet for `mode` and `resolved`, returning
/// empty string on error.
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

/// Client-only Blob download (zero network egress), run by the page's download
/// command. The object-URL revoke is deferred so Firefox finishes reading the
/// blob before cleanup.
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

let private activeGrammarName (model: StudioModel) : string =
  model.Grammars
  |> List.tryFind (fun g -> g.Id = model.SelectedGrammarId)
  |> Option.map _.Name
  |> Option.defaultValue model.SelectedGrammarId

let private buildPreviewChromeTree (model: StudioModel) : Node<'msg> =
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
                    ) }
            |> Node.withTone ToneVariant.Brand
            Fuaran.text
              "cd-preview-chrome-note"
              (sprintf
                "Surface %s · Ink %s. Warm Paper inverts Light Chrome while keeping Canvas light."
                chromePalette.Baselines.SurfaceBg
                chromePalette.Baselines.PrimaryInk) ] }

let private buildPreviewCanvasTree (model: StudioModel) : Node<'msg> * Node<'msg> =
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
                      [ Fuaran.primaryButton
                          "cd-preview-btn-brand"
                          { Defaults.button with
                              Label = TextSource.Literal "Brand Primary" }
                        Fuaran.secondaryButton
                          "cd-preview-btn-secondary"
                          { Defaults.button with
                              Label = TextSource.Literal "Secondary" }
                        Fuaran.destructiveButton
                          "cd-preview-btn-critical"
                          { Defaults.button with
                              Label = TextSource.Literal "Critical" } ] }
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
                              Format = CellFormat.Number(Some 0, None) }
                        |> Node.withTone ToneVariant.Brand
                        Fuaran.metric
                          "cd-preview-metric-cvd"
                          { Defaults.metric with
                              Label = TextSource.Literal "Min adj CVD ΔE"
                              Value = Binding.Static(Some model.ChartBaselineCvdDeltaE)
                              Format = CellFormat.Number(Some 1, None) }
                        |> Node.withTone ToneVariant.Success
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
                    Heading = Some(TextSource.Literal "Sunken Surface Specimen")
                    Body =
                      TextSource.Literal
                        "All tone ramps, borders, focus rings, and chart series update deterministically from the compiled ResolvedTheme." }
              |> Node.withTone ToneVariant.Info
              Fuaran.chart
                "cd-preview-chart"
                { Defaults.chart with
                    Kind = ChartKind.Bar
                    Source = Binding.Static(Some(List.toSeq seriesRows))
                    XField = "quarter"
                    YFields = [ "baseline"; "compiled" ]
                    Title = Some(TextSource.Literal "Series Palette Preview") } ] }

  regionTree, sunkenTree

// ─── The preview scope ───────────────────────────────────────────────────────

/// The preview stage's theme as container scopes: the stage carries the root
/// variables (and, in Dark mode, the dark Canvas diff over them); each surface
/// carries its own diff. Every value comes through the compiler's emitter, which
/// already enforces `EmissionGrammar.isSafeStylesheetValue`; the scope's own
/// grammar then admits each pair again, and what it would refuse is counted.
type PreviewScopes =
  { Stage: (string * string) list
    Chrome: (string * string) list
    Region: (string * string) list
    Sunken: (string * string) list
    Refused: int }

let private admitted (pairs: (string * string) list) : (string * string) list * int =
  let kept =
    pairs
    |> List.filter (fun (k, v) ->
      EmissionGrammar.isFuaranCustomPropertyName k
      && EmissionGrammar.isSafeThemeScopeValue v)

  kept, List.length pairs - List.length kept

/// The scopes for `mode`, or the compiler's own refusal.
let tryPreviewScopes (mode: ThemeMode) (resolved: ResolvedTheme) : Result<PreviewScopes, string> =
  let describe r =
    r |> Result.mapError Compiler.describeError

  let darkDiff () =
    match mode with
    | ThemeMode.Light -> Ok []
    | ThemeMode.Dark -> describe (Compiler.darkCanvasDiffVariables resolved)

  let surface s =
    describe (Compiler.surfaceDiffVariables resolved mode s)

  match
    describe (Compiler.rootCssVariables resolved),
    darkDiff (),
    surface ConcreteSurface.Chrome,
    surface ConcreteSurface.Region,
    surface ConcreteSurface.Sunken
  with
  | Ok root, Ok dark, Ok chrome, Ok region, Ok sunken ->
    let stage, r1 = admitted (root @ dark)
    let chrome, r2 = admitted chrome
    let region, r3 = admitted region
    let sunken, r4 = admitted sunken

    Ok
      { Stage = stage
        Chrome = chrome
        Region = region
        Sunken = sunken
        Refused = r1 + r2 + r3 + r4 }
  | Error e, _, _, _, _
  | _, Error e, _, _, _
  | _, _, Error e, _, _
  | _, _, _, Error e, _
  | _, _, _, _, Error e -> Error e

// ─── The page ────────────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | Studio of StudioMsg
  | Imported of string
  | Download of filename: string * contents: string * mime: string
  | NoOp

[<RequireQualifiedAccess>]
type private DesignerEffect = Download of filename: string * contents: string * mime: string

let private handle (eff: DesignerEffect) : Handled<Msg> =
  match eff with
  | DesignerEffect.Download(filename, contents, mime) ->
    { Invocation =
        { Kind = "colour-designer/download"
          Args = Some filename
          Destination = Local }
      Perform = fun _ -> Signal(fun () -> triggerClientDownload filename contents mime) }

let private init (_flags: string) : StudioModel * Step<Msg, DesignerEffect> list = Studio.init (), []

let private update (_stamp: Stamp) (msg: Msg) (model: StudioModel) : StudioModel * Step<Msg, DesignerEffect> list =
  match msg with
  | Msg.Studio m -> Studio.update m model, []
  | Msg.Imported txt -> importClientJson txt model, []
  | Msg.Download(filename, contents, mime) -> model, [ Do(DesignerEffect.Download(filename, contents, mime)) ]
  | Msg.NoOp -> model, []

let private chip (id: string) (label: string) (on: bool) (msg: Msg) : Node<Msg> =
  let spec =
    { Defaults.button with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

  if on then
    Fuaran.primaryButton id spec
  else
    Fuaran.secondaryButton id spec

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

/// A preview surface: its own diff scoped on it, painted from the tokens it
/// inherits through `[data-cd-surface]`.
let private surfaceBox (id: string) (slug: string) (scope: (string * string) list) (children: Node<Msg> list) =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Group
        Children = children }
  |> Fuaran.withThemeScope scope
  |> Node.withExtraAttribute "data-cd-surface" slug

let private view (model: StudioModel) : TreeView<Msg> =
  let fullCss = Compiler.emitCss model.Resolved
  let scopedCss = emitScopedPreviewCss model.PreviewMode model.Resolved
  let themeJson = exportThemeManifestJson model.Resolved
  let themeSpecJson = ThemeSpecification.encode model.Spec
  let briefJson = ChromaticBrief.encode model.Brief
  let compilerDiags, bridgeVerify = verifyThemeAndManifest model.Resolved
  let bridgePassed = ThemeBridge.VerificationResult.passed bridgeVerify
  let bridgeViolations = ThemeBridge.VerificationResult.violations bridgeVerify

  let grammarBar =
    row
      "cd-toolbar"
      [ row
          "cd-toolbar-grammar"
          [ yield Fuaran.text "cd-toolbar-grammar-label" "Grammar:"
            for g in model.Grammars ->
              chip
                ("cd-grammar-" + g.Id)
                g.Name
                (g.Id = model.SelectedGrammarId)
                (Msg.Studio(StudioMsg.SelectGrammar g.Id)) ]
        row
          "cd-toolbar-mode"
          [ yield Fuaran.text "cd-toolbar-mode-label" "Preview:"
            for mode, lbl in [ ThemeMode.Light, "Light"; ThemeMode.Dark, "Dark" ] ->
              chip
                ("cd-mode-" + lbl.ToLowerInvariant())
                lbl
                (mode = model.PreviewMode)
                (Msg.Studio(StudioMsg.SetPreviewMode mode)) ] ]

  let download (id: string) (filename: string) (contents: string) (mime: string) =
    Fuaran.secondaryButton
      id
      { Defaults.button with
          Label = TextSource.Literal("Download " + filename)
          OnClick = Action.dispatch (Msg.Download(filename, contents, mime)) }

  let importExportBar =
    row
      "cd-actions"
      [ Fuaran.fileUpload
          "cd-import-file"
          { Defaults.fileUpload<Msg> with
              Accept = [ ".json"; "application/json" ]
              Label = TextSource.Literal "Import JSON file (grammar / brief / spec / theme.json)"
              OnSelect =
                Some(fun files ->
                  match files with
                  | f :: _ -> Action.ReadFileBody(f.Ref.Id, f.Ref.Handle, FileReadEncoding.Text, Some Msg.Imported)
                  | [] -> Action.Chain [])
              MaxBytes = Some(MaxImportChars * 4) }
        download "cd-dl-theme-json" "theme.json" themeJson "application/json"
        download "cd-dl-theme-css" "theme.css" fullCss "text/css"
        download "cd-dl-theme-scoped" "theme.scoped.css" scopedCss "text/css"
        download "cd-dl-spec" "theme-spec.json" themeSpecJson "application/json"
        download "cd-dl-brief" "brief.json" briefJson "application/json" ]

  let verifyBanner =
    let errorCount =
      compilerDiags
      |> List.filter (fun d -> d.Severity = DiagnosticSeverity.Error)
      |> List.length

    let ok = errorCount = 0 && bridgePassed

    row
      "cd-verify"
      [ Fuaran.badge "cd-verify-state" { Label = TextSource.Literal(if ok then "verified" else "findings") }
        |> Node.withTone (if ok then ToneVariant.Success else ToneVariant.Critical)
        Fuaran.text
          "cd-verify-summary"
          (sprintf
            "Compiler & ThemeBridge.verify · %d compiler errors · %d manifest contrast violations · %d chart findings"
            errorCount
            (List.length bridgeViolations)
            (List.length bridgeVerify.ChartPalette)) ]

  let studioPanel =
    Exhibit.panelTree
      "cd-studio-panel"
      "1 · Interactive Colour Designer Studio"
      "Portable Fable-compiled Fuaran.UI.ColourDesigner.Studio MVU workbench. Switch between Fuaran Reference and the synthetic Apache-2.0 Fuaran Warm Paper grammar, tune OKLCH hue/chroma/warmth/floors, inspect all 10 surface contexts, run Machado (2009) CVD simulation, optimise 8! chart palette order, or import/export JSON."
      [ grammarBar
        importExportBar
        match model.ImportStatus with
        | Some msg -> Fuaran.text "cd-status" msg |> Node.withTone ToneVariant.Brand
        | None -> ()
        Fuaran.box
          "cd-studio-host"
          { Defaults.box with
              Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
              Role = BoxRole.Group
              Children = [ Studio.view model |> Node.mapMsg Msg.Studio ] }
        |> Node.withExtraAttribute "data-cd-studio" "true" ]

  let stage =
    match tryPreviewScopes model.PreviewMode model.Resolved with
    | Error err ->
      Fuaran.callout
        "cd-preview-refused"
        { Defaults.callout with
            Heading = Some(TextSource.Literal "The preview was not restyled")
            Body = TextSource.Literal("The compiler refused this theme's variables: " + err) }
      |> Node.withTone ToneVariant.Critical
    | Ok scopes ->
      let chromeTree = buildPreviewChromeTree model
      let regionTree, sunkenTree = buildPreviewCanvasTree model

      Fuaran.box
        "cd-preview-stage"
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
            Role = BoxRole.Group
            Children =
              [ Fuaran.gridLayoutTemplated
                  "cd-preview-layout"
                  "repeat(auto-fit, minmax(min(14rem, 100%), 1fr))"
                  { Defaults.gridLayout<Msg> with
                      Cols = 2
                      Children =
                        [ surfaceBox "cd-preview-rail" "chrome" scopes.Chrome [ chromeTree ]
                          surfaceBox
                            "cd-preview-canvas"
                            "canvas"
                            []
                            [ surfaceBox "cd-preview-region" "region" scopes.Region [ regionTree ]
                              surfaceBox "cd-preview-sunken" "sunken" scopes.Sunken [ sunkenTree ] ] ] }
                if scopes.Refused > 0 then
                  Fuaran.badge
                    "cd-preview-refusals"
                    { Label =
                        TextSource.Literal(
                          sprintf "%d value(s) refused by the theme scope and not applied" scopes.Refused
                        ) }
                  |> Node.withTone ToneVariant.Warning ] }
      |> Fuaran.withThemeScope scopes.Stage
      |> Node.withExtraAttribute "data-cd-stage" "true"

  let previewPanel =
    Exhibit.panelTree
      "cd-preview-panel"
      "2 · Live scoped preview & verification"
      "Styled solely by CSS custom properties scoped to the preview stage (never :root), taken from the compiled ResolvedTheme and verified through ThemeBridge.verify."
      [ stage; verifyBanner ]

  Exhibit.shellTree
    "colour-designer"
    "Colour Designer Studio"
    "Compile a ChromaticBrief against a pure-data DesignLanguageSpec grammar into a WCAG-solved ThemeSpecification, 1,220-value ResolvedTheme, ThemeManifest (theme.json), and scoped CSS variables — live in your browser, with multi-grammar switching and zero server egress."
    [ studioPanel
      previewPanel
      Exhibit.wireDrawerTree "cd-spec-wire" "Compiled ThemeSpecification JSON (*.theme-spec.json)" themeSpecJson ]
    [ Exhibit.Claim.Verified
        "The full Fuaran.UI.ColourDesigner package (OKLCH solver, Machado 2009 CVD simulator, 8! chart palette optimiser, compiler, and Studio MVU workbench) runs natively in your browser via Fable."
      Exhibit.Claim.Verified
        "Switching between Fuaran Reference (fuaran-reference) and Fuaran Warm Paper (fuaran-warm-paper) changes surface polarity rules live, including the inverted dark Chrome rail beside a warm paper Canvas."
      Exhibit.Claim.Verified
        "The preview is themed by a container scope on its own stage, never :root: every value passes EmissionGrammar.isSafeStylesheetValue in the compiler and the scope's own grammar after it, and a value the scope refuses is counted on the stage."
      Exhibit.Claim.Verified
        "JSON import (DesignLanguageSpec, ChromaticBrief, ThemeSpecification, or ThemeManifest seed) and downloads (theme.json, theme.css, theme.scoped.css, theme-spec.json, brief.json) execute wholly client-side: the file is read in the tab, and downloads are Blob URLs."
      Exhibit.Claim.Limit
        "Nothing is saved to a server or persisted beyond this browser tab; closing or reloading resets the Studio to Fuaran Reference defaults."
      Exhibit.Claim.Limit
        "Only public Apache-2.0 baseline grammars (Fuaran Reference and Fuaran Warm Paper) ship with this showcase; private brand grammars can be imported locally by JSON file or paste." ]
  |> TreeView.ofTree

let private componentSpec: Component<string, StudioModel, Msg, DesignerEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
