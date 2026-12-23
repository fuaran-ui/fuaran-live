module Fuaran.Showcase.Testing.ChartAtlasProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `ChartAtlas.fs`.
//  Imported by `test/chartAtlas.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

module CA = Fuaran.Showcase.ChartAtlas
module Charts = Fuaran.UI.Charts
module Palette = Fuaran.UI.ChartPalette
module Validate = Fuaran.UI.PreEmitValidate
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private parseKind (slug: string) : ChartKind =
  match slug.ToLowerInvariant() with
  | "bar" -> ChartKind.Bar
  | "line" -> ChartKind.Line
  | "area" -> ChartKind.Area
  | "scatter" -> ChartKind.Scatter
  | "pie" -> ChartKind.Pie
  | "donut" -> ChartKind.Donut
  | "histogram" -> ChartKind.Histogram
  | "boxplot" -> ChartKind.BoxPlot
  | "rangebar" -> ChartKind.RangeBar
  | "treemap" -> ChartKind.Treemap
  | "sankey" -> ChartKind.Sankey
  | "choropleth" -> ChartKind.Choropleth
  | "heatmap" -> ChartKind.Heatmap
  | other -> failwith ("Unknown ChartKind slug: " + other)

let private parseSort (s: string) : CA.SortOrder =
  match s.ToLowerInvariant() with
  | "desc" -> CA.SortOrder.TotalDesc
  | "asc" -> CA.SortOrder.TotalAsc
  | _ -> CA.SortOrder.SourceOrder

let private parseLegend (s: string) : ChartLegendPosition =
  match s.ToLowerInvariant() with
  | "top" -> ChartLegendPosition.Top
  | "bottom" -> ChartLegendPosition.Bottom
  | "endswithseries" -> ChartLegendPosition.EndsWithSeries
  | "none" -> ChartLegendPosition.None
  | _ -> ChartLegendPosition.Right

let private parseHeatmapScale (s: string) : CA.HeatmapScaleMode =
  match s.ToLowerInvariant() with
  | "sequential" -> CA.HeatmapScaleMode.Sequential
  | _ -> CA.HeatmapScaleMode.Diverging

let private parseDataLabels (s: string) : ChartDataLabels =
  match s.ToLowerInvariant() with
  | "ends" -> ChartDataLabels.Ends
  | _ -> ChartDataLabels.Off

let private stateOf
  (stacked: bool)
  (sortMode: string)
  (temporal: bool)
  (legendPos: string)
  (heatmapScale: string)
  (dataLabels: string)
  : CA.AtlasState =
  { CA.defaultState with
      Stacked = stacked
      Sort = parseSort sortMode
      XMode =
        if temporal then
          CA.XAxisMode.Temporal
        else
          CA.XAxisMode.CategoryOrNumeric
      Legend = parseLegend legendPos
      HeatmapScale = parseHeatmapScale heatmapScale
      DataLabels = parseDataLabels dataLabels }

/// All thirteen ChartKind slugs in atlas order.
let caKindSlugs () : string array =
  CA.allKinds |> List.map CA.kindSlug |> List.toArray

/// Canonical wire JSON of one Chart node under the requested toggle state.
let caChartWire
  (kindSlug: string)
  (stacked: bool)
  (sortMode: string)
  (temporal: bool)
  (legendPos: string)
  (heatmapScale: string)
  (dataLabels: string)
  : string =
  let st = stateOf stacked sortMode temporal legendPos heatmapScale dataLabels
  let node: Node<obj> = CA.buildChartNode st (parseKind kindSlug)
  CJson.encodeNode node

/// Canonical wire JSON of the full 13-chart atlas tree at default state.
let caAtlasWire () : string =
  let node: Node<obj> = CA.buildAtlasTree CA.defaultState
  CJson.encodeNode node

/// Run `PreEmitValidate.validate` across representative combinations of all
/// interactive toggles on the full 13-chart atlas tree. Empty array = zero defects.
let caValidateAllCombinations () : string array =
  let states: (string * CA.AtlasState) list =
    [ "default-stacked-diverging", CA.defaultState
      "unstacked-desc-top-ends", stateOf false "desc" false "top" "diverging" "ends"
      "temporal-desc-bottom-seq", stateOf true "desc" true "bottom" "sequential" "ends"
      "unstacked-asc-none-seq", stateOf false "asc" false "none" "sequential" "off"
      "horizontal-log10-cubic-endswithseries-exportable",
      { stateOf false "desc" false "endswithseries" "diverging" "ends" with
          Orientation = Orientation.Horizontal
          ValueScale = CA.ValueScaleMode.Log10
          Curve = CurveMethod.MonotoneCubic
          Markers = true
          Exportable = true }
      "fitdata-temporal-markers",
      { stateOf true "source" true "endswithseries" "sequential" "off" with
          ValueScale = CA.ValueScaleMode.FitData
          Curve = CurveMethod.MonotoneCubic
          Markers = true }
      "temporal-focused-scatter",
      { stateOf false "source" true "right" "diverging" "off" with
          Focus = CA.AtlasFocus.Single ChartKind.Scatter } ]

  states
  |> List.collect (fun (label, st) ->
    let tree: Node<obj> = CA.buildAtlasTree st

    match Validate.validate tree with
    | Ok() -> []
    | Error defects -> defects |> List.map (fun d -> sprintf "%s: %A" label d))
  |> List.toArray

/// Resolve the embedded rows, verify `Charts.tryLower` succeeds,
/// and return the rendered inline SVG string (or `"ERROR: ..."` on failure).
let caLowerAndRenderSvg
  (kindSlug: string)
  (stacked: bool)
  (sortMode: string)
  (temporal: bool)
  (legendPos: string)
  (heatmapScale: string)
  (dataLabels: string)
  : string =
  let st = stateOf stacked sortMode temporal legendPos heatmapScale dataLabels
  let node: Node<obj> = CA.buildChartNode st (parseKind kindSlug)

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      let rowList = Seq.toList rows

      match Charts.tryLower spec rowList with
      | Ok _ ->
        Charts.renderSvg BindingResolver.empty (BindingResolver.resolveTextSource BindingResolver.empty) spec rowList
      | Error refusal -> "ERROR: " + Charts.describeRefusal refusal
    | BindingResolver.NotResolved -> "ERROR: source not resolved"
    | BindingResolver.Errored msg -> "ERROR: " + msg
    | BindingResolver.I18nUnresolved k -> "ERROR: i18n unresolved " + k
  | _ -> "ERROR: node is not a Chart"

/// Measure `Charts.tryLowerWithDiagnostics` across all 13 ChartKinds at default state.
/// Returns `[| "slug|plotAreaFraction|xLabelRung|legendPlacement|findingCount" |]`.
let caDiagnosticsSnapshot () : string array =
  CA.allKinds
  |> List.map (fun k ->
    match CA.measureDiagnostics CA.defaultState k with
    | Ok d ->
      sprintf
        "%s|%.4f|%s|%s|%d"
        (CA.kindSlug k)
        d.PlotAreaFraction
        d.XLabelRung
        d.LegendPlacement
        d.FindingCodes.Length
    | Error err -> sprintf "%s|ERROR:%s" (CA.kindSlug k) err)
  |> List.toArray

/// Probe the Choropleth's absent (`Valleys`) and withheld (`Midlands`, sentinel `7731.9`) wards:
/// `[| valleysAbsentFromRows; midlandsStripped; svgLeaksRawValue; svgMentionsWithheld |]`.
let caChoroplethSpecialWards () : string array =
  let node: Node<obj> = CA.buildChartNode CA.defaultState ChartKind.Choropleth

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      let rowList = Seq.toList rows
      let stripped = Charts.withheldValuesRemoved spec rowList

      let findWard (ward: string) (rs: Row list) =
        rs
        |> List.tryFind (fun r -> BindingResolver.projectRowFieldString r "ward" = ward)

      let valleysAbsent = (findWard "Valleys" rowList).IsNone

      let midlandsStripped =
        match findWard "Midlands" stripped with
        | Some r -> not (Map.containsKey "surplus" r)
        | None -> false

      let svg =
        Charts.renderSvg BindingResolver.empty (BindingResolver.resolveTextSource BindingResolver.empty) spec rowList

      let boolStr b = if b then "true" else "false"

      [| boolStr valleysAbsent
         boolStr midlandsStripped
         boolStr (svg.Contains("7731.9"))
         boolStr (svg.ToLowerInvariant().Contains("withheld")) |]
    | _ -> [| "error" |]
  | _ -> [| "error" |]

/// Measure the shipped palette and heatmap ramps through `ChartPalette` gates.
/// Empty array = every slot and ramp stop cleared all harmony floors.
let caPaletteHarmonyFindings () : string array =
  Palette.validate Defaults.charts
  @ Charts.ChartStyle.rampFindings Charts.ChartStyle.defaults
  |> List.map Palette.describe
  |> List.toArray

/// Probe the Heatmap's absent (Coast/Mar null) and withheld (Midlands/May gate)
/// cells: `[| absentIsNull; withheldStripped; svgHasWithheldTip; svgLeaksRawValue; svgHasAbsentTip |]`.
let caHeatmapSpecialCells () : string array =
  let node: Node<obj> = CA.buildChartNode CA.defaultState ChartKind.Heatmap

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      let rowList = Seq.toList rows
      let stripped = Charts.withheldValuesRemoved spec rowList

      let findCell (region: string) (month: string) (rs: Row list) =
        rs
        |> List.tryFind (fun r ->
          BindingResolver.projectRowFieldString r "region" = region
          && BindingResolver.projectRowFieldString r "month" = month)

      let absentIsNull =
        match findCell "Coast" "Mar" rowList with
        | Some r ->
          match Map.tryFind "surplus" r with
          | Some v -> isNull (box v)
          | None -> true
        | None -> false

      let withheldStripped =
        match findCell "Midlands" "May" stripped with
        | Some r -> not (Map.containsKey "surplus" r)
        | None -> false

      let svg =
        Charts.renderSvg BindingResolver.empty (BindingResolver.resolveTextSource BindingResolver.empty) spec rowList

      let boolStr b = if b then "true" else "false"

      [| boolStr absentIsNull
         boolStr withheldStripped
         boolStr (svg.Contains("Midlands · May · withheld"))
         boolStr (svg.Contains("88.5"))
         boolStr (svg.Contains("Coast · Mar ·")) |]
    | _ -> [| "error" |]
  | _ -> [| "error" |]

/// The labels one atlas chart draws under the requested toggles (source order,
/// legend on the right, diverging ramp), lowered exactly as the page lowers it,
/// as `DrawnLabels.rows`: the viewBox, then one box per label. `"ERROR: ..."`
/// as the only row when the chart does not lower.
let caDrawnLabels (kindSlug: string) (stacked: bool) (temporal: bool) (dataLabels: string) : string array =
  let st = stateOf stacked "source" temporal "right" "diverging" dataLabels
  let node: Node<obj> = CA.buildChartNode st (parseKind kindSlug)

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      match Charts.tryLower spec (Seq.toList rows) with
      | Ok drawing -> DrawnLabels.rows drawing
      | Error refusal -> [| "ERROR: " + Charts.describeRefusal refusal |]
    | _ -> [| "ERROR: source not resolved" |]
  | _ -> [| "ERROR: node is not a Chart" |]

/// The font size the chart lowering writes a data label at.
let caDataLabelFontSize () : float =
  Charts.ChartStyle.defaults.DataLabelFontSize
