// Generates the brand's theme values from the "Scientific Modernism - Mineral & Copper" recipe.
//
//   dotnet fsi app/brand/generate-brand.fsx           rewrite the generated blocks
//   dotnet fsi app/brand/generate-brand.fsx --check   exit 1 if a generated block is stale
//
// It compiles `ScientificModernism.mineralAndCopper` with Fuaran.UI.ColourDesigner (pinned below,
// from the public registry) and rewrites the blocks between the `generated:begin` and
// `generated:end` markers in `app/shared/Brand.fs` and `app/brand/fuaran-brand.css`. Nothing else
// in either file is touched. The playground compiles Brand.fs as plain values, so it never ships
// the designer; `test/brandThemeParity.test.ts` locks the two files together.
//
// What the recipe decides, and what it does not yet:
//   - TAKEN from the recipe: every colour stem (surfaces, the seven tones and their states,
//     selection, focus ring colour, accent) and the three font-family stems.
//   - HELD at the values the pages rendered before the recipe (`Defaults.theme`, the reference
//     stylesheet's own `:root`): the type scale and base size, weights, line heights, spacing,
//     radii, border width, button padding, control heights, measure, gutter, the
//     `--fuaran-section-auto-*` / `--fuaran-aside-auto-*` separation tokens (stated as
//     `heldSectionAuto`, since the tier's `Defaults.theme` draws a rule there from 0.121.0, Phase
//     3207), the chart palette
//     (a chart's colours belong to the chart), and the code-pane colours (code panes are dark in
//     both themes). The recipe's values for these arrive in a later phase (fuaran#3188), as do
//     its per-surface blocks (region / sunken / chrome / overlay), which carry its tonal
//     section separation.

#r "nuget: Fuaran.UI.ColourDesigner, 0.119.0"
#r "nuget: Fuaran.UI.Renderer.Core, 0.119.0"

open System
open System.IO
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.ColourDesigner

let check = fsi.CommandLineArgs |> Array.contains "--check"
let here = __SOURCE_DIRECTORY__
let cssPath = Path.Combine(here, "fuaran-brand.css")
let brandFsPath = Path.Combine(here, "..", "shared", "Brand.fs")

let resolved =
  match DesignRecipe.compileWithSpec ScientificModernism.spec ScientificModernism.mineralAndCopper with
  | Ok(_, r, _) -> r
  | Error e -> failwithf "the recipe did not compile: %s" (RecipeRefusal.describe e)

/// The recipe projected onto a renderer Theme, for one mode.
let recipeLight = Compiler.toLegacyTheme resolved

let recipeDark =
  Compiler.toLegacyTheme
    { resolved with
        Light = resolved.Dark
        LightCodeSyntax = resolved.DarkCodeSyntax }

let hex (c: ColorVar) =
  match c with
  | ColorVar.Hex h -> h.ToLowerInvariant()
  | other -> failwithf "expected a hex colour, got %A" other

let surfaceBg (mode: SurfaceMap<SurfacePalette>) (surface: ConcreteSurface) =
  (SurfaceMap.get surface mode).Baselines.SurfaceBg.ToLowerInvariant()

// ── fonts ───────────────────────────────────────────────────────────────────

/// A stack with the family's metric-matched fallback face named right after it.
let withFallback (stack: string) =
  match stack.IndexOf ',' with
  | -1 -> stack
  | i ->
    let head = stack.Substring(0, i).Trim()
    let name = head.Trim('\'', '"')
    sprintf "%s, '%s Fallback'%s" head name (stack.Substring i)

let fonts (t: Theme) : Fonts =
  { Display = withFallback t.Fonts.Display
    Sans = withFallback t.Fonts.Sans
    Mono = withFallback t.Fonts.Mono }

/// The code pane stays deep loch in both themes (held; see the header).
let heldCode (bg: string) : CodeSyntaxTokens =
  { Defaults.codeSyntax with
      Bg = ColorVar.Hex bg
      Fg = ColorVar.Hex "#dce3e5" }

/// The section separation the pages are drawn with: a quiet frame round an undeclared section,
/// as `app/brand/fuaran-brand.css` states it. Held while that stylesheet is shared with a site on
/// an older renderer; the tier's own default since 0.121.0 is a rule above the section instead.
let heldSectionAuto: Fuaran.UI.Types.SectionAutoTokens =
  { SectionAutoBg = "transparent"
    SectionAutoBorderWidth = "var(--fuaran-border-width)"
    SectionAutoBorderColor = "var(--fuaran-surface-control-border)"
    SectionAutoRuleTop = "0px solid transparent"
    SectionAutoShadow = "none"
    SectionAutoRadius = "var(--fuaran-radius-sm)"
    SectionAutoPadding = "var(--fuaran-space-lg)"
    AsideAutoRuleStart = "1px solid var(--fuaran-surface-control-border)" }

let brandTheme (recipe: Theme) (codeBg: string) : Theme =
  { Defaults.theme with
      Surfaces = recipe.Surfaces
      Tones = recipe.Tones
      ToneStates = recipe.ToneStates
      Accent = recipe.Accent
      Fonts = fonts recipe
      CodeSyntax = heldCode codeBg
      SectionAuto = heldSectionAuto }

let light = brandTheme recipeLight "#16232b"
let dark = brandTheme recipeDark "#080d10"

// ── Brand.fs ────────────────────────────────────────────────────────────────

let q (s: string) = "\"" + s + "\""

let fsTheme (name: string) (doc: string) (t: Theme) (codeBg: string) =
  let s = t.Surfaces

  let tone (x: ToneStops) =
    sprintf
      "tone %s %s %s %s %s %s"
      (q (hex x.Background))
      (q (hex x.Foreground))
      (q (hex x.Border))
      (q (hex x.OutlineBorder))
      (q (hex x.SolidBackground))
      (q (hex x.OnSolid))

  let state (x: ToneStateStops) =
    [ x.HoverBg
      x.ActiveBg
      x.HoverFg
      x.ActiveFg
      x.FocusBorder
      x.HoverSolidBg
      x.ActiveSolidBg
      x.DisabledBg
      x.DisabledFg
      x.DisabledBorder ]
    |> List.map (fun c -> "\n              " + q (hex c))
    |> String.concat ""
    |> sprintf "\n            toneState%s"

  let tones = t.Tones
  let states = t.ToneStates
  let a = t.Accent

  [ sprintf "/// %s" doc
    sprintf "let %s: Theme =" name
    "  { Defaults.theme with"
    "      Surfaces ="
    sprintf "        { SurfaceBg = ColorVar.Hex %s" (q (hex s.SurfaceBg))
    sprintf "          SurfaceInk = ColorVar.Hex %s" (q (hex s.SurfaceInk))
    sprintf "          SurfaceSecondaryInk = ColorVar.Hex %s" (q (hex s.SurfaceSecondaryInk))
    sprintf "          SurfaceMutedInk = ColorVar.Hex %s" (q (hex s.SurfaceMutedInk))
    sprintf "          SurfaceRule = ColorVar.Hex %s" (q (hex s.SurfaceRule))
    sprintf "          SurfaceControlBorder = ColorVar.Hex %s" (q (hex s.SurfaceControlBorder))
    sprintf "          FocusRingColor = ColorVar.Hex %s" (q (hex s.FocusRingColor))
    sprintf "          SelectionBg = ColorVar.Hex %s" (q (hex s.SelectionBg))
    sprintf "          SelectionFg = ColorVar.Hex %s" (q (hex s.SelectionFg))
    sprintf "          SelectionIndicator = ColorVar.Hex %s }" (q (hex s.SelectionIndicator))
    "      Tones ="
    sprintf "        { Default = %s" (tone tones.Default)
    sprintf "          Subdued = %s" (tone tones.Subdued)
    sprintf "          Brand = %s" (tone tones.Brand)
    sprintf "          Success = %s" (tone tones.Success)
    sprintf "          Warning = %s" (tone tones.Warning)
    sprintf "          Critical = %s" (tone tones.Critical)
    sprintf "          Info = %s }" (tone tones.Info)
    "      ToneStates ="
    sprintf "        { Default =%s" (state states.Default)
    sprintf "          Subdued =%s" (state states.Subdued)
    sprintf "          Brand =%s" (state states.Brand)
    sprintf "          Success =%s" (state states.Success)
    sprintf "          Warning =%s" (state states.Warning)
    sprintf "          Critical =%s" (state states.Critical)
    sprintf "          Info =%s }" (state states.Info)
    "      Accent ="
    sprintf "        { SubtleBg = ColorVar.Hex %s" (q (hex a.SubtleBg))
    sprintf "          Fg = ColorVar.Hex %s" (q (hex a.Fg))
    sprintf "          Graphical = ColorVar.Hex %s" (q (hex a.Graphical))
    sprintf "          OutlineBorder = ColorVar.Hex %s" (q (hex a.OutlineBorder))
    sprintf "          SolidBg = ColorVar.Hex %s" (q (hex a.SolidBg))
    sprintf "          OnSolid = ColorVar.Hex %s }" (q (hex a.OnSolid))
    "      Fonts ="
    sprintf "        { Display =\n            %s" (q t.Fonts.Display)
    sprintf "          Sans = %s" (q t.Fonts.Sans)
    sprintf "          Mono = %s }" (q t.Fonts.Mono)
    sprintf "      CodeSyntax = heldCode %s" (q codeBg)
    "      SectionAuto = heldSectionAuto }" ]

let brandFsBlock =
  [ yield! fsTheme "lightTheme" "The brand LIGHT theme: Mineral & Copper on warm paper." light "#16232b"
    ""
    yield! fsTheme "darkTheme" "The brand DARK theme: Mineral & Copper on a deep ground." dark "#080d10" ]

// ── fuaran-brand.css ────────────────────────────────────────────────────────

/// One declaration, laid out as Prettier (printWidth 100) lays out a long comma list, so the
/// formatter and `--check` agree.
let decl (k, v: string) =
  let one = sprintf "  %s: %s;" k v

  if one.Length <= 100 || not (v.Contains ", ") then
    one
  else
    let items = v.Split([| ", " |], StringSplitOptions.None)
    let lines = ResizeArray<string>()
    let mutable line = "    " + items[0]

    for idx in 1 .. items.Length - 1 do
      let ending = if idx = items.Length - 1 then ";" else ","

      if (line + ", " + items[idx] + ending).Length <= 100 then
        line <- line + ", " + items[idx]
      else
        lines.Add(line + ",")
        line <- "    " + items[idx]

    lines.Add(line + ";")
    sprintf "  %s:\n%s" k (String.concat "\n" lines)

/// The Latin subset is cut in two, so the first paint fetches only what most pages set: the
/// core (ASCII, Latin-1 punctuation and signs, the general punctuation block, the euro, minus
/// and arrows) and, on demand, the rest of Latin-1 (the accented letters). Latin Extended is a
/// third file. See fonts/SOURCES.md for the commands.
let latinCore =
  "U+0000-00BF, U+00D7, U+00F7, U+2000-206F, U+20AC, U+2122, U+2191, U+2193, U+2212, U+2215, U+FEFF, U+FFFD"

let latinRest =
  "U+00C0-00D6, U+00D8-00F6, U+00F8-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329"

let latinWhole =
  "U+0000-00FF, U+0131, U+0152-0153, U+02BB-02BC, U+02C6, U+02DA, U+02DC, U+0304, U+0308, U+0329, U+2000-206F, U+20AC, U+2122, U+2191, U+2193, U+2212, U+2215, U+FEFF, U+FFFD"

let latinExt =
  "U+0100-02BA, U+02BD-02C5, U+02C7-02CC, U+02CE-02D7, U+02DD-02FF, U+0304, U+0308, U+0329, U+1D00-1DBF, U+1E00-1E9F, U+1EF2-1EFF, U+2020, U+20A0-20AB, U+20AD-20C0, U+2113, U+2C60-2C7F, U+A720-A7FF"

/// One face of the pack: family, style, weight (a range for a variable face), file stem, whether
/// its Latin is split (core + rest), and whether a Latin Extended file ships beside it.
let faces =
  [ "IBM Plex Sans", "normal", "100 700", "ibm-plex-sans-wght-normal", true, true
    "IBM Plex Sans", "italic", "100 700", "ibm-plex-sans-wght-italic", true, true
    "IBM Plex Mono", "normal", "400", "ibm-plex-mono-400", true, true
    "IBM Plex Mono", "normal", "500", "ibm-plex-mono-500", true, true
    "IBM Plex Mono", "normal", "600", "ibm-plex-mono-600", true, true
    "EB Garamond", "italic", "500", "eb-garamond-500-italic", true, true
    "Source Serif 4", "normal", "200 900", "source-serif-4-wght-normal", false, false
    "Source Serif 4", "italic", "200 900", "source-serif-4-wght-italic", false, false
    "Inter", "normal", "100 900", "inter-wght-normal", false, false
    "Space Grotesk", "normal", "300 700", "space-grotesk-wght-normal", false, true ]

let fontFace (family, style, weight, stem, split, ext) =
  let one suffix range =
    [ "@font-face {"
      sprintf "  font-family: '%s';" family
      sprintf "  font-style: %s;" style
      sprintf "  font-weight: %s;" weight
      "  font-display: swap;"
      sprintf "  src: url('./fonts/%s-%s.woff2') format('woff2');" stem suffix
      decl ("unicode-range", range)
      "}"
      "" ]

  [ if split then
      yield! one "latin" latinCore
      yield! one "latin1" latinRest
    else
      yield! one "latin" latinWhole
    if ext then
      yield! one "latin-ext" latinExt ]

/// The installed face a fallback borrows, by the family's category.
let localFor (m: FontMetrics) =
  match m.Category with
  | FontCategory.Serif -> "local('Times New Roman'), local('Georgia')"
  | FontCategory.Mono -> "local('Courier New'), local('Consolas')"
  | _ -> "local('Arial'), local('Helvetica')"

let fallbackFace (m: FontMetrics) =
  [ "@font-face {"
    sprintf "  font-family: '%s Fallback';" m.DisplayName
    sprintf "  src: %s;" (localFor m)
    yield!
      FontCatalogue.fallbackDescriptorDeclarations m
      |> List.map (fun (k, v) -> sprintf "  %s: %s;" k v)
    "}"
    "" ]

let fontsBlock =
  [ yield! faces |> List.collect fontFace
    "/* Metric-matched fallbacks: while a face downloads (or where it lacks a glyph) the text is"
    "   set in an installed face scaled to the same metrics, so the line boxes do not jump when"
    "   it arrives. Each stack below names the fallback right after its family. */"
    ""
    yield! FontCatalogue.all |> List.collect fallbackFace ]
  |> fun lines -> lines |> List.take (lines.Length - 1) // no blank line before the end marker

let vars (t: Theme) =
  Fuaran.UI.Renderer.Theme.toCssVariables t
  |> List.map (fun (k, v) ->
    if v = "" then
      failwithf "the renderer refused the value of %s" k

    k, v)

let contrast a b =
  Oklch.tryContrastRatioHex a b |> Option.defaultValue 0.0

/// The shells' semantic layer (`--fuaran-color-*`) and the `--ds-font-*` stacks, for one mode.
let semantic (isDark: bool) (t: Theme) (mode: SurfaceMap<SurfacePalette>) =
  let s = t.Surfaces
  let accent = hex t.Accent.Fg
  let ground = hex s.SurfaceBg
  let onSolid = hex t.Accent.OnSolid

  let accentInk =
    if contrast onSolid accent >= contrast ground accent then
      onSolid
    else
      ground

  [ "--fuaran-color-surface", ground, "page ground"
    "--fuaran-color-elevated", surfaceBg mode ConcreteSurface.Overlay, "raised panes"
    "--fuaran-color-panel", hex t.Tones.Subdued.Background, "inset panes, inline-code pills"
    "--fuaran-color-text", hex s.SurfaceInk, ""
    "--fuaran-color-text-muted", hex s.SurfaceSecondaryInk, ""
    "--fuaran-color-border", hex s.SurfaceRule, ""
    "--fuaran-color-brand",
    (if isDark then
       hex s.FocusRingColor
     else
       hex t.Tones.Brand.SolidBackground),
    "the wordmark"
    "--fuaran-color-accent", accent, "copper"
    "--fuaran-color-accent-ink", accentInk, "text on the accent"
    "--fuaran-color-critical", hex t.Tones.Critical.Foreground, ""
    "--fuaran-color-success", hex t.Tones.Success.Foreground, ""
    "--fuaran-color-code-surface", surfaceBg mode ConcreteSurface.Sunken, "theme-following inset code panel"
    "--fuaran-color-code-text", hex s.SurfaceInk, "" ]
  |> List.map (fun (k, v, note) ->
    if note = "" then
      sprintf "  %s: %s;" k v
    else
      sprintf "  %s: %s; /* %s */" k v note)

let fontStacks =
  [ decl ("--ds-font-body", light.Fonts.Sans)
    decl ("--ds-font-serif", withFallback FontCatalogue.ebGaramond.CssStack)
    decl ("--ds-font-mono", light.Fonts.Mono) ]

/// The renderer's host-extension hooks that carry colour (HOST-STYLING-CHECKLIST 1.4b): read
/// with a generic fallback, so the brand declares them. Derived from the recipe's own stops.
let hooks (t: Theme) =
  let tones =
    [ "default", t.Tones.Default
      "subdued", t.Tones.Subdued
      "brand", t.Tones.Brand
      "success", t.Tones.Success
      "warning", t.Tones.Warning
      "critical", t.Tones.Critical
      "info", t.Tones.Info ]

  [ for name, x in tones do
      decl (sprintf "--fuaran-tone-%s-hover-border" name, hex x.OutlineBorder)
      decl (sprintf "--fuaran-tone-%s-active-border" name, hex x.OutlineBorder)
      decl (sprintf "--fuaran-tone-%s-focus-bg" name, hex x.Background)
      decl (sprintf "--fuaran-tone-%s-focus-fg" name, hex x.Foreground) ]

let lightVars = vars light
let darkVars = vars dark

let lightBlock =
  [ "  /* The renderer's 191-variable contract, from the recipe (colours, font families) and held"
    "     at today's values (everything else; see app/brand/generate-brand.fsx). */"
    yield! lightVars |> List.map decl
    ""
    "  /* Host-extension colour hooks, derived from the recipe's tone stops. */"
    yield! hooks light ]

let darkBlock =
  let lightMap = Map.ofList lightVars

  [ "  color-scheme: dark;"
    ""
    yield! semantic true dark resolved.Dark
    ""
    "  /* Every contract variable whose dark value differs from the light one. */"
    yield!
      darkVars
      |> List.filter (fun (k, v) -> Map.find k lightMap <> v)
      |> List.map decl
    ""
    yield! hooks dark ]

let semanticLightBlock =
  [ yield! semantic false light resolved.Light; ""; yield! fontStacks ]

// ── splice ──────────────────────────────────────────────────────────────────

let splice (path: string) (comment: string -> string) (blocks: (string * string list) list) =
  let text = File.ReadAllText path
  let nl = "\n"

  let replaced =
    blocks
    |> List.fold
      (fun (acc: string) (name, lines) ->
        let b = comment ("generated:begin " + name)
        let e = comment ("generated:end " + name)
        let i = acc.IndexOf b
        let j = acc.IndexOf e

        if i < 0 || j < i then
          failwithf "%s: no '%s' ... '%s' block" path b e

        // The end marker keeps its own line and indentation.
        let endLine = acc.LastIndexOf('\n', j) + 1
        let body = String.concat nl lines
        acc.Substring(0, i + b.Length) + nl + body + nl + acc.Substring endLine)
      text

  if replaced = text then
    printfn "  current: %s" path
    true
  elif check then
    eprintfn "  STALE: %s (run: dotnet fsi app/brand/generate-brand.fsx)" path
    false
  else
    File.WriteAllText(path, replaced)
    printfn "  wrote: %s" path
    true

let cssComment s = "/* " + s + " */"
let fsComment s = "// " + s

let okCss =
  splice
    cssPath
    cssComment
    [ "fonts", fontsBlock
      "semantic-light", semanticLightBlock
      "contract-light", lightBlock
      "dark", darkBlock ]

let okFs = splice brandFsPath fsComment [ ("themes", brandFsBlock) ]

if not (okCss && okFs) then
  exit 1
