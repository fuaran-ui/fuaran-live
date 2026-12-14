module Fuaran.Live.ThemeMount

// ============================================================================
//  ThemeMount — the sole browser host seam for `<style>` custom-property
//  application, root light/dark attributes, and validated chart-style install.
//
//  Keeps DOM stylesheet mutation out of pure-Fuaran MVU components so the
//  showcase shell, pilots, and future surfaces render purely through Node<'msg>
//  and TreeView<'msg> without `<style>` HTML helpers or React hooks.
// ============================================================================

open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

[<Literal>]
let private themeStyleElementId = "fuaran-theme-variables"

/// Install the validated chart style from `theme`, refusing invalid tokens back
/// to the shipped default chart style.
let installChartStyleFromTheme (theme: Theme) : ChartPalette.PaletteFinding list =
  let findings = Charts.installChartStyleFromTheme theme

  for finding in findings do
    Diagnostics.warn
      "the theme's chart palette was refused and the default palette is drawn"
      (box (ChartPalette.describe finding))

  findings

/// Validate and install a custom `ChartStyle` (returns any palette/ramp findings).
let tryInstallChartStyle (style: Charts.ChartStyle) : ChartPalette.PaletteFinding list =
  let findings = Charts.tryInstallChartStyle style

  for finding in findings do
    Diagnostics.warn
      "the custom chart style was refused and the default style is drawn"
      (box (ChartPalette.describe finding))

  findings

/// Apply only the validated `<style>` CSS custom-property block (without toggling
/// page-level dark/light classes), used by bare receiver / standalone surfaces.
let applyThemeVariablesOnly (theme: Theme) : unit =
  installChartStyleFromTheme theme |> ignore
#if FABLE_COMPILER
  let doc = Browser.Dom.document

  if not (isNull (box doc)) && not (isNull (box doc.head)) then
    let styleEl =
      match doc.getElementById themeStyleElementId with
      | null ->
        let created = doc.createElement "style"
        created.id <- themeStyleElementId
        doc.head.appendChild created |> ignore
        created
      | existing -> existing

    styleEl.textContent <- Theme.toCss theme
#endif

/// Apply `theme` CSS custom properties into a managed `<style>` element under
/// `document.head`, toggle root theme classes/attributes for dark/light CSS
/// selectors, and install the theme's validated chart palette.
let applyTheme (dark: bool) (theme: Theme) : unit =
  applyThemeVariablesOnly theme
#if FABLE_COMPILER
  let doc = Browser.Dom.document

  if not (isNull (box doc)) && not (isNull (box doc.documentElement)) then
    let root = doc.documentElement
    root.classList.toggle ("ds-dark", dark) |> ignore
    root.classList.toggle ("fl-dark", dark) |> ignore
    root.setAttribute ("data-theme", if dark then "dark" else "light")
#else
  ignore dark
#endif
