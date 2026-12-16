module Fuaran.Live.ThemeMount

// ============================================================================
//  ThemeMount — the sole browser host seam for `<style>` custom-property
//  application, root light/dark attributes, and validated chart-style install.
//
//  Keeps DOM stylesheet mutation out of pure-Fuaran MVU components so the
//  showcase shell, pilots, and future surfaces render purely through Node<'msg>
//  and TreeView<'msg> without `<style>` HTML helpers or React hooks.
//
//  Two speeds (Phase 3188). `applyTheme` writes the whole managed `<style>` by
//  `textContent` (first paint, the light/dark switch, a reset). `restyle` is the
//  fast path a drag takes: it diffs the theme's custom-property map against the
//  one applied and calls `setProperty` on the `:root` rule for the changed
//  properties only, once per animation frame however many changes arrive. No
//  markup is written on either path, so nothing here is a Trusted Types sink.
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

// ─── the custom-property map and its diff ───────────────────────────────────

/// The theme's custom properties as written: `Theme.toCssVariables`, less the
/// tokens its floor refused (which `Theme.toCss` omits too).
let variableMap (theme: Theme) : Map<string, string> =
  Theme.toCssVariables theme
  |> List.filter (fun (_, value) -> value <> EmissionGrammar.cssRefusalValue)
  |> Map.ofList

/// The properties to set (changed or new) and to remove (gone) to move the page
/// from `current` to `target`.
let diffVariables (current: Map<string, string>) (target: Map<string, string>) : (string * string) list * string list =
  let sets =
    target
    |> Map.toList
    |> List.filter (fun (name, value) -> Map.tryFind name current <> Some value)

  let removes =
    current
    |> Map.toList
    |> List.choose (fun (name, _) -> if Map.containsKey name target then None else Some name)

  sets, removes

/// Apply the diff from `current` to `target` through the two property writers;
/// returns how many properties were written.
let applyDiff
  (setProperty: string -> string -> unit)
  (removeProperty: string -> unit)
  (current: Map<string, string>)
  (target: Map<string, string>)
  : int =
  let sets, removes = diffVariables current target

  for name, value in sets do
    setProperty name value

  for name in removes do
    removeProperty name

  sets.Length + removes.Length

/// The map the managed `<style>` element holds now (empty before first paint).
let mutable private applied: Map<string, string> = Map.empty

/// The newest map a drag asked for, waiting for the next animation frame.
let mutable private pending: Map<string, string> option = None

let mutable private frameQueued = false

#if FABLE_COMPILER
open Fable.Core
open Fable.Core.JsInterop

[<Emit("(typeof requestAnimationFrame === 'function' ? requestAnimationFrame($0) : setTimeout($0, 0))")>]
let private nextFrame (callback: unit -> unit) : unit = jsNative

[<Emit("(typeof performance !== 'undefined' ? performance.now() : Date.now())")>]
let private now () : float = jsNative

let private styleElement (create: bool) : Browser.Types.HTMLElement option =
  let doc = Browser.Dom.document

  if isNull (box doc) || isNull (box doc.head) then
    None
  else
    match doc.getElementById themeStyleElementId with
    | null when create ->
      let created = doc.createElement "style"
      created.id <- themeStyleElementId
      doc.head.appendChild created |> ignore
      Some created
    | null -> None
    | existing -> Some existing

/// The managed sheet's `:root` rule, when the element holds one.
let private rootRule () : obj option =
  match styleElement false with
  | None -> None
  | Some el ->
    let sheet: obj = el?sheet

    if isNull sheet then
      None
    else
      let rules: obj = sheet?cssRules

      if isNull rules || unbox<int> rules?length = 0 then
        None
      else
        let rule: obj = rules?item (0)

        if isNull rule || isNull (rule?style) then
          None
        else
          Some rule
#endif

/// Write `theme`'s whole custom-property block into the managed `<style>`.
let private writeWhole (theme: Theme) : unit =
#if FABLE_COMPILER
  match styleElement true with
  | Some el ->
    el.textContent <- Theme.toCss theme
    applied <- variableMap theme
  | None -> ()
#else
  applied <- variableMap theme
#endif

/// Move the page to `target` now, by diff when the rule is there.
let private flushTo (target: Map<string, string>) : unit =
#if FABLE_COMPILER
  match rootRule () with
  | Some rule ->
    let started = now ()
    let style: obj = rule?style

    let written =
      applyDiff
        (fun name value -> style?setProperty (name, value) |> ignore)
        (fun name -> style?removeProperty (name) |> ignore)
        applied
        target

    applied <- target
    let elapsed = now () - started
    // The latest flush's cost, readable by the browser smoke (never at first paint).
    Browser.Dom.document.documentElement.setAttribute ("data-fuaran-restyle", sprintf "%.3f:%d" elapsed written)
  | None -> ()
#else
  applied <- target
#endif

let private flushPending () : unit =
  frameQueued <- false

  match pending with
  | Some target ->
    pending <- None
    flushTo target
  | None -> ()

/// The fast path: queue `theme` for the next animation frame, where only the
/// changed custom properties are set. Many calls in one frame make one flush.
let restyle (theme: Theme) : unit =
  pending <- Some(variableMap theme)
#if FABLE_COMPILER
  if not frameQueued then
    frameQueued <- true
    nextFrame flushPending
#else
  flushPending ()
#endif

/// The committed path (a preset, an import, the end of a drag): apply any
/// queued properties now, then validate and install the theme's chart style.
let commit (theme: Theme) : ChartPalette.PaletteFinding list =
  pending <- None
  flushTo (variableMap theme)
  installChartStyleFromTheme theme

/// Apply only the validated `<style>` CSS custom-property block (without toggling
/// page-level dark/light classes), used by bare receiver / standalone surfaces.
let applyThemeVariablesOnly (theme: Theme) : unit =
  installChartStyleFromTheme theme |> ignore
  pending <- None
  writeWhole theme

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

/// The emergency reset: drop any queued restyle and re-apply the published
/// brand theme whole (the Design Studio's "Reset to Mineral & Copper").
let resetToBrand (dark: bool) : unit = applyTheme dark (Brand.theme dark)
