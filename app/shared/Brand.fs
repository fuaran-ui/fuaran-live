module Fuaran.Live.Brand

// ============================================================================
//  The Fuaran brand module – the single home for the brand palette (Mineral &
//  Copper) as a rendered-node Theme, plus the persisted light/dark preference.
//  Chrome and content re-colour from ONE definition: the shell applies
//  `Brand.theme dark` via `ThemeMount`, and the visitor's choice is honoured
//  across visits (an explicit choice first, then the OS setting).
// ============================================================================

open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types

let private tone
  (bg: string)
  (fg: string)
  (border: string)
  (outlineBorder: string)
  (solidBg: string)
  (onSolid: string)
  : ToneStops =
  { Background = ColorVar.Hex bg
    Foreground = ColorVar.Hex fg
    Border = ColorVar.Hex border
    OutlineBorder = ColorVar.Hex outlineBorder
    SolidBackground = ColorVar.Hex solidBg
    OnSolid = ColorVar.Hex onSolid }

let private toneState
  (hoverBg: string)
  (activeBg: string)
  (hoverFg: string)
  (activeFg: string)
  (focusBorder: string)
  (hoverSolidBg: string)
  (activeSolidBg: string)
  (disabledBg: string)
  (disabledFg: string)
  (disabledBorder: string)
  : ToneStateStops =
  { HoverBg = ColorVar.Hex hoverBg
    ActiveBg = ColorVar.Hex activeBg
    HoverFg = ColorVar.Hex hoverFg
    ActiveFg = ColorVar.Hex activeFg
    FocusBorder = ColorVar.Hex focusBorder
    HoverSolidBg = ColorVar.Hex hoverSolidBg
    ActiveSolidBg = ColorVar.Hex activeSolidBg
    DisabledBg = ColorVar.Hex disabledBg
    DisabledFg = ColorVar.Hex disabledFg
    DisabledBorder = ColorVar.Hex disabledBorder }

/// The code pane is deep loch in both themes: held while the recipe's code colours wait for
/// fuaran#3188 (see app/brand/generate-brand.fsx).
let private heldCode (bg: string) : CodeSyntaxTokens =
  { Defaults.codeSyntax with
      Bg = ColorVar.Hex bg
      Fg = ColorVar.Hex "#dce3e5" }

/// The section separation the pages are drawn with: a quiet frame round an undeclared section,
/// as `app/brand/fuaran-brand.css` states it. Held while that stylesheet is shared with a site on
/// an older renderer; the tier's own default since 0.121.0 is a rule above the section instead.
let private heldSectionAuto: SectionAutoTokens =
  { SectionAutoBg = "transparent"
    SectionAutoBorderWidth = "var(--fuaran-border-width)"
    SectionAutoBorderColor = "var(--fuaran-surface-control-border)"
    SectionAutoRuleTop = "0px solid transparent"
    SectionAutoShadow = "none"
    SectionAutoRadius = "var(--fuaran-radius-sm)"
    SectionAutoPadding = "var(--fuaran-space-lg)"
    AsideAutoRuleStart = "1px solid var(--fuaran-surface-control-border)" }

// The two themes are GENERATED from the "Scientific Modernism - Mineral & Copper" recipe by
// app/brand/generate-brand.fsx, which writes the same values into app/brand/fuaran-brand.css
// (locked by test/brandThemeParity.test.ts). Colours and font families come from the recipe;
// every other token stays at `Defaults.theme`. Edit the recipe or the script, not this block.

// generated:begin themes
/// The brand LIGHT theme: Mineral & Copper on warm paper.
let lightTheme: Theme =
  { Defaults.theme with
      Surfaces =
        { SurfaceBg = ColorVar.Hex "#faf9f5"
          SurfaceInk = ColorVar.Hex "#181610"
          SurfaceSecondaryInk = ColorVar.Hex "#4f4d45"
          SurfaceMutedInk = ColorVar.Hex "#6b6961"
          SurfaceRule = ColorVar.Hex "#e0dfd8"
          SurfaceControlBorder = ColorVar.Hex "#89877e"
          FocusRingColor = ColorVar.Hex "#328092"
          SelectionBg = ColorVar.Hex "#e6f2f6"
          SelectionFg = ColorVar.Hex "#000c10"
          SelectionIndicator = ColorVar.Hex "#000c10" }
      Tones =
        { Default = tone "#faf9f5" "#181610" "#e0dfd8" "#89877e" "#181610" "#ffffff"
          Subdued = tone "#e7edea" "#4f4d45" "#89877e" "#89877e" "#4f4d45" "#ffffff"
          Brand = tone "#e6f2f6" "#000c10" "#a4cdd7" "#6a95a0" "#193e47" "#ffffff"
          Success = tone "#e8f3ed" "#047857" "#a2d1bc" "#639a83" "#047857" "#ffffff"
          Warning = tone "#faede6" "#b35000" "#f0b697" "#bb7b58" "#b45309" "#ffffff"
          Critical = tone "#ffeae7" "#d71618" "#ffaca1" "#d6665a" "#d81618" "#ffffff"
          Info = tone "#e9f0fe" "#1e40af" "#a9c4ff" "#6a8ad4" "#1e40af" "#ffffff" }
      ToneStates =
        { Default =
            toneState
              "#eeede9"
              "#e3e2dd"
              "#100e08"
              "#090703"
              "#328092"
              "#100e08"
              "#090703"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Subdued =
            toneState
              "#dbe2de"
              "#cfd6d3"
              "#46443b"
              "#3d3a32"
              "#328092"
              "#46443b"
              "#3d3a32"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Brand =
            toneState
              "#dae7eb"
              "#cedbe0"
              "#000507"
              "#000202"
              "#328092"
              "#0c353e"
              "#012c35"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Success =
            toneState
              "#dce8e1"
              "#d0dcd6"
              "#006d4e"
              "#006146"
              "#328092"
              "#006d4e"
              "#006146"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Warning =
            toneState
              "#efe1da"
              "#e4d6ce"
              "#a44900"
              "#954100"
              "#328092"
              "#a64a00"
              "#974300"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Critical =
            toneState
              "#f4dedb"
              "#ead2cf"
              "#c8000c"
              "#b7000a"
              "#328092"
              "#c9000c"
              "#b7000a"
              "#eeede9"
              "#6b6961"
              "#e0dfd8"
          Info =
            toneState
              "#dde4f3"
              "#d1d9e9"
              "#1432a8"
              "#0c249f"
              "#328092"
              "#1433a7"
              "#0d259d"
              "#eeede9"
              "#6b6961"
              "#e0dfd8" }
      Accent =
        { SubtleBg = ColorVar.Hex "#f8ede8"
          Fg = ColorVar.Hex "#965432"
          Graphical = ColorVar.Hex "#b46c46"
          OutlineBorder = ColorVar.Hex "#b46c46"
          SolidBg = ColorVar.Hex "#a05a34"
          OnSolid = ColorVar.Hex "#ffffff" }
      Fonts =
        { Display =
            "'IBM Plex Sans', 'IBM Plex Sans Fallback', system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif"
          Sans = "'IBM Plex Sans', 'IBM Plex Sans Fallback', system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif"
          Mono = "'IBM Plex Mono', 'IBM Plex Mono Fallback', ui-monospace, 'SFMono-Regular', Menlo, Consolas, monospace" }
      CodeSyntax = heldCode "#16232b"
      SectionAuto = heldSectionAuto }

/// The brand DARK theme: Mineral & Copper on a deep ground.
let darkTheme: Theme =
  { Defaults.theme with
      Surfaces =
        { SurfaceBg = ColorVar.Hex "#100d06"
          SurfaceInk = ColorVar.Hex "#f2eee6"
          SurfaceSecondaryInk = ColorVar.Hex "#c1bdb4"
          SurfaceMutedInk = ColorVar.Hex "#9b9890"
          SurfaceRule = ColorVar.Hex "#29261e"
          SurfaceControlBorder = ColorVar.Hex "#746e5f"
          FocusRingColor = ColorVar.Hex "#6cb8cb"
          SelectionBg = ColorVar.Hex "#141e20"
          SelectionFg = ColorVar.Hex "#caf2fd"
          SelectionIndicator = ColorVar.Hex "#caf2fd" }
      Tones =
        { Default = tone "#100d06" "#f2eee6" "#29261e" "#746e5f" "#f2eee6" "#040302"
          Subdued = tone "#1e1c14" "#c1bdb4" "#746e5f" "#746e5f" "#c1bdb4" "#040302"
          Brand = tone "#141e20" "#caf2fd" "#244952" "#4c7681" "#5c818b" "#020404"
          Success = tone "#141f1a" "#6dcaa5" "#204c3b" "#457c65" "#2b8e6b" "#020403"
          Warning = tone "#261811" "#f78f54" "#643417" "#9b5d3a" "#bc5b18" "#ffffff"
          Critical = tone "#2b1412" "#ff8476" "#761f1a" "#b3473d" "#df2321" "#ffffff"
          Info = tone "#151b2b" "#a3c0ff" "#293f77" "#4e6bb3" "#4671e4" "#030305" }
      ToneStates =
        { Default =
            toneState
              "#19160d"
              "#221e14"
              "#fffbf4"
              "#ffffff"
              "#6cb8cb"
              "#fffbf4"
              "#ffffff"
              "#191713"
              "#9b9890"
              "#29261e"
          Subdued =
            toneState
              "#28251d"
              "#312e24"
              "#cecac0"
              "#dad5cb"
              "#6cb8cb"
              "#cecac0"
              "#d9d5cb"
              "#191713"
              "#9b9890"
              "#29261e"
          Brand =
            toneState
              "#1d282a"
              "#243133"
              "#ebfbff"
              "#ffffff"
              "#6cb8cb"
              "#668d98"
              "#7098a3"
              "#191713"
              "#9b9890"
              "#29261e"
          Success =
            toneState
              "#1d2923"
              "#24322c"
              "#75d8b1"
              "#7ee4bb"
              "#6cb8cb"
              "#349b76"
              "#3fa680"
              "#191713"
              "#9b9890"
              "#29261e"
          Warning =
            toneState
              "#312119"
              "#3b2921"
              "#ff9f6b"
              "#ffb187"
              "#6cb8cb"
              "#ae4f00"
              "#9f4700"
              "#191713"
              "#9b9890"
              "#29261e"
          Critical =
            toneState
              "#371d1a"
              "#412522"
              "#ff9b8e"
              "#ffada1"
              "#6cb8cb"
              "#d00310"
              "#bf000c"
              "#191713"
              "#9b9890"
              "#29261e"
          Info =
            toneState
              "#1e2436"
              "#252d41"
              "#b6cdff"
              "#c7d9ff"
              "#6cb8cb"
              "#4f7df6"
              "#5a89ff"
              "#191713"
              "#9b9890"
              "#29261e" }
      Accent =
        { SubtleBg = ColorVar.Hex "#231914"
          Fg = ColorVar.Hex "#e2966f"
          Graphical = ColorVar.Hex "#c77d57"
          OutlineBorder = ColorVar.Hex "#c77d57"
          SolidBg = ColorVar.Hex "#a05a34"
          OnSolid = ColorVar.Hex "#ffffff" }
      Fonts =
        { Display =
            "'IBM Plex Sans', 'IBM Plex Sans Fallback', system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif"
          Sans = "'IBM Plex Sans', 'IBM Plex Sans Fallback', system-ui, -apple-system, 'Segoe UI', Roboto, sans-serif"
          Mono = "'IBM Plex Mono', 'IBM Plex Mono Fallback', ui-monospace, 'SFMono-Regular', Menlo, Consolas, monospace" }
      CodeSyntax = heldCode "#080d10"
      SectionAuto = heldSectionAuto }
// generated:end themes

/// The theme to inject for the current dark flag – brand dark or brand light.
let theme (dark: bool) : Theme = if dark then darkTheme else lightTheme

// ─── persisted preference ────────────────────────────────────────────────────
//  An explicit visitor choice (localStorage) wins; otherwise the OS setting.
//  Storage failures (private browsing, storage disabled) fall back to light –
//  the preference is a nicety, never a hard dependency.

[<Emit("(function(){ try { var v = localStorage.getItem('fuaran-theme'); if (v==='dark') return true; if (v==='light') return false; return !!(window.matchMedia && window.matchMedia('(prefers-color-scheme: dark)').matches); } catch(e){ return false; } })()")>]
let initialDark () : bool = jsNative

[<Emit("(function(){ try { localStorage.setItem('fuaran-theme', $0 ? 'dark' : 'light'); } catch(e){} })()")>]
let persistDark (dark: bool) : unit = jsNative
