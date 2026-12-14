module Fuaran.Live.Brand

// ============================================================================
//  The Fuaran brand module – the single home for the loch / mist / paper / ink
//  palette as a rendered-node Theme, plus the persisted light/dark preference.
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

// The brand tone-state matrices. The shared slots (hover-bg/fg, active-bg/fg,
// focus-border, disabled-bg/fg/border, focus-ring-width/offset/color) MUST
// stay byte-identical to app/brand/fuaran-brand.css (locked by
// test/brandThemeParity.test.ts).

let private focusRingMist: FocusRing =
  { Width = "2px"
    Offset = "2px"
    Style = "solid" }

let private lightToneStates: ToneStates =
  { Default =
      toneState "#f3eee1" "#eae3d3" "#10151a" "#10151a" "#62a5be" "#10151a" "#0a0e12" "#eae3d3" "#8a939b" "#dad2c0"
    Subdued =
      toneState "#e0d7c2" "#d6cbb1" "#444e58" "#39424b" "#62a5be" "#444e58" "#39424b" "#eae3d3" "#8a939b" "#dad2c0"
    Brand =
      toneState "#d3e2e6" "#c2d7dd" "#183a45" "#132e37" "#62a5be" "#183a45" "#132e37" "#eae3d3" "#8a939b" "#dad2c0"
    Success =
      toneState "#d2e8dc" "#c0dece" "#256a4c" "#1d573e" "#62a5be" "#256a4c" "#1d573e" "#eae3d3" "#8a939b" "#dad2c0"
    Warning =
      toneState "#f1e4c3" "#ead8ab" "#745010" "#5e410d" "#62a5be" "#745010" "#5e410d" "#eae3d3" "#8a939b" "#dad2c0"
    Critical =
      toneState "#eed6cd" "#e7c6ba" "#a03a27" "#88301f" "#62a5be" "#a03a27" "#88301f" "#eae3d3" "#8a939b" "#dad2c0"
    Info = toneState "#d6e6eb" "#c6dbe2" "#2c6172" "#234e5c" "#62a5be" "#2c6172" "#234e5c" "#eae3d3" "#8a939b" "#dad2c0" }

let private darkToneStates: ToneStates =
  { Default =
      toneState "#18222a" "#1e2b34" "#ecf1f3" "#f4f7f8" "#62a5be" "#ecf1f3" "#f4f7f8" "#18222a" "#6e7b84" "#26333b"
    Subdued =
      toneState "#1e2b34" "#24343f" "#a6b3bb" "#b9c4ca" "#62a5be" "#a6b3bb" "#b9c4ca" "#18222a" "#6e7b84" "#26333b"
    Brand =
      toneState "#1b3a45" "#214551" "#b5e1ef" "#cbeaf4" "#62a5be" "#7bb5cb" "#93c4d7" "#18222a" "#6e7b84" "#26333b"
    Success =
      toneState "#164635" "#1a533e" "#84d7b4" "#99dfc1" "#62a5be" "#38b085" "#43c295" "#18222a" "#6e7b84" "#26333b"
    Warning =
      toneState "#493917" "#55431c" "#ebcd74" "#f0d78e" "#62a5be" "#c7a13c" "#d5b04b" "#18222a" "#6e7b84" "#26333b"
    Critical =
      toneState "#461d16" "#52231a" "#f3b9ae" "#f6c9c0" "#62a5be" "#d97964" "#e28f78" "#18222a" "#6e7b84" "#26333b"
    Info = toneState "#1b3a45" "#214551" "#b5e1ef" "#cbeaf4" "#62a5be" "#7bb5cb" "#93c4d7" "#18222a" "#6e7b84" "#26333b" }

/// A Fuaran dark theme in the loch / mist / ink brand palette – applied so
/// every rendered node re-colours in one move when the site is in dark mode.
/// Spacing / radius / type scale stay at the defaults (density is invariant).
let darkTheme: Theme =
  { Defaults.theme with
      Surfaces =
        { SurfaceBg = ColorVar.Hex "#0c1216"
          SurfaceInk = ColorVar.Hex "#dce3e5"
          SurfaceSecondaryInk = ColorVar.Hex "#93a2ab"
          SurfaceMutedInk = ColorVar.Hex "#93a2ab"
          SurfaceRule = ColorVar.Hex "#26333b"
          SurfaceControlBorder = ColorVar.Hex "#2e3d47"
          FocusRingColor = ColorVar.Hex "#62a5be"
          SelectionBg = ColorVar.Hex "#163039"
          SelectionFg = ColorVar.Hex "#9fd6e8"
          SelectionIndicator = ColorVar.Hex "#62a5be" }
      Tones =
        { Default = tone "#10171b" "#dce3e5" "#26333b" "#33434e" "#dce3e5" "#0c1216"
          Subdued = tone "#18222a" "#93a2ab" "#2e3d47" "#3a4c58" "#93a2ab" "#0c1216"
          Brand = tone "#163039" "#9fd6e8" "#62a5be" "#62a5be" "#62a5be" "#0c1216"
          Success = tone "#123a2c" "#6fcea7" "#2e9d75" "#2e9d75" "#2e9d75" "#0c1216"
          Warning = tone "#3d2f12" "#e6c25a" "#b8922e" "#b8922e" "#b8922e" "#0c1216"
          Critical = tone "#3a1712" "#f0a99c" "#cf6350" "#cf6350" "#cf6350" "#0c1216"
          Info = tone "#163039" "#9fd6e8" "#62a5be" "#62a5be" "#62a5be" "#0c1216" }
      ToneStates = darkToneStates
      FocusRing = focusRingMist
      Accent =
        { SubtleBg = ColorVar.Hex "#163039"
          Fg = ColorVar.Hex "#9fd6e8"
          Graphical = ColorVar.Hex "#62a5be"
          OutlineBorder = ColorVar.Hex "#62a5be"
          SolidBg = ColorVar.Hex "#62a5be"
          OnSolid = ColorVar.Hex "#0c1216" }
      CodeSyntax =
        { Defaults.codeSyntax with
            Bg = ColorVar.Hex "#080d10"
            Fg = ColorVar.Hex "#dce3e5" } }

/// The brand LIGHT theme – the warm paper/loch tone set, matching the shared
/// fuaran-brand.css light re-bind byte-for-byte on shared tokens.
let lightTheme: Theme =
  { Defaults.theme with
      Surfaces =
        { SurfaceBg = ColorVar.Hex "#efe9dc"
          SurfaceInk = ColorVar.Hex "#1a2026"
          SurfaceSecondaryInk = ColorVar.Hex "#55606b"
          SurfaceMutedInk = ColorVar.Hex "#55606b"
          SurfaceRule = ColorVar.Hex "#dad2c0"
          SurfaceControlBorder = ColorVar.Hex "#cfc5ae"
          FocusRingColor = ColorVar.Hex "#62a5be"
          SelectionBg = ColorVar.Hex "#e2ecee"
          SelectionFg = ColorVar.Hex "#1e4754"
          SelectionIndicator = ColorVar.Hex "#1e4754" }
      Tones =
        { Default = tone "#fcfaf4" "#1a2026" "#dad2c0" "#cfc5ae" "#1a2026" "#fcfaf4"
          Subdued = tone "#eae3d3" "#55606b" "#cfc5ae" "#c4b89c" "#55606b" "#fcfaf4"
          Brand = tone "#e2ecee" "#1e4754" "#9dc0cc" "#7fb3c4" "#1e4754" "#fcfaf4"
          Success = tone "#e2f0e8" "#2a7253" "#93c9ae" "#6fba93" "#2a7253" "#fcfaf4"
          Warning = tone "#f7eed9" "#8a5f16" "#ddbe6f" "#d3ae4e" "#8a5f16" "#fcfaf4"
          Critical = tone "#f4e4de" "#ac3f2c" "#de9a87" "#d57f66" "#ac3f2c" "#fcfaf4"
          Info = tone "#e4eff2" "#316c7d" "#a3c8d2" "#86b7c6" "#316c7d" "#fcfaf4" }
      ToneStates = lightToneStates
      FocusRing = focusRingMist
      Accent =
        { SubtleBg = ColorVar.Hex "#e2ecee"
          Fg = ColorVar.Hex "#1e4754"
          Graphical = ColorVar.Hex "#357588"
          OutlineBorder = ColorVar.Hex "#1e4754"
          SolidBg = ColorVar.Hex "#1e4754"
          OnSolid = ColorVar.Hex "#fcfaf4" }
      CodeSyntax =
        { Defaults.codeSyntax with
            Bg = ColorVar.Hex "#16232b"
            Fg = ColorVar.Hex "#dce3e5" } }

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
