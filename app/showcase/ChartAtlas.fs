module Fuaran.Showcase.ChartAtlas

// ============================================================================
//  The Chart Atlas — all thirteen pure-SVG `ChartKind` variants (`Bar`, `Line`,
//  `Area`, `Scatter`, `Pie`, `Donut`, `Histogram`, `BoxPlot`, `RangeBar`,
//  `Treemap`, `Sankey`, `Choropleth`, and `Heatmap`) over coherent clean-grid
//  datasets, authored as 100% pure `Fuaran.UI` nodes.
//
//  Every figure lowers deterministically through `Fuaran.UI.Charts` into a
//  canonical `DrawingSpec` and renders as inline SVG with zero third-party
//  charting libraries and zero network egress. Interactive toggles update the
//  declarative `ChartSpec` values (stacking, orientation, row sort order,
//  temporal vs category/numeric X scale, value-axis scale `IncludeZero` /
//  `FitData` / `Log10`, `CurveMethod` + `Markers`, legend placement including
//  `EndsWithSeries`, data labels, CSV/SVG `Exportable`, and sequential vs
//  diverging colour ramps), while a live `Charts.tryLowerWithDiagnostics`
//  panel measures every figure's plot-area share, label rung, and legibility
//  findings in the browser.
// ============================================================================

open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module Charts = Fuaran.UI.Charts
module Palette = Fuaran.UI.ChartPalette
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── 1. Shared clean-grid H1 telemetry dataset (Bar, Line, Area, Scatter, Pie, Donut) ───

type TelemetryRow =
  { Month: string
    DateDays: int
    Demand: float
    Wind: float
    Solar: float
    Hydro: float
    Total: float
    Capacity: float }

let telemetryRows: TelemetryRow list =
  [ { Month = "Jan"
      DateDays = TemporalText.daysOfCivil 2026 1 15
      Demand = 48.0
      Wind = 165.0
      Solar = 32.0
      Hydro = 88.0
      Total = 285.0
      Capacity = 420.0 }
    { Month = "Feb"
      DateDays = TemporalText.daysOfCivil 2026 2 15
      Demand = 45.5
      Wind = 142.0
      Solar = 54.0
      Hydro = 79.0
      Total = 275.0
      Capacity = 440.0 }
    { Month = "Mar"
      DateDays = TemporalText.daysOfCivil 2026 3 15
      Demand = 41.0
      Wind = 158.0
      Solar = 96.0
      Hydro = 92.0
      Total = 346.0
      Capacity = 475.0 }
    { Month = "Apr"
      DateDays = TemporalText.daysOfCivil 2026 4 15
      Demand = 37.5
      Wind = 118.0
      Solar = 138.0
      Hydro = 84.0
      Total = 340.0
      Capacity = 510.0 }
    { Month = "May"
      DateDays = TemporalText.daysOfCivil 2026 5 15
      Demand = 34.0
      Wind = 104.0
      Solar = 174.0
      Hydro = 76.0
      Total = 354.0
      Capacity = 545.0 }
    { Month = "Jun"
      DateDays = TemporalText.daysOfCivil 2026 6 15
      Demand = 39.0
      Wind = 126.0
      Solar = 192.0
      Hydro = 71.0
      Total = 389.0
      Capacity = 580.0 } ]

let telemetryTable: Table =
  let col build name (pick: TelemetryRow -> 'T) =
    build name (telemetryRows |> List.map pick |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "month" StringType
        Field.create "date" DateType
        Field.create "demand" FloatType
        Field.create "wind" FloatType
        Field.create "solar" FloatType
        Field.create "hydro" FloatType
        Field.create "total" FloatType
        Field.create "capacity" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "month" _.Month
        col Fuaran.Core.Column.ofDates "date" _.DateDays
        col Fuaran.Core.Column.ofFloats "demand" _.Demand
        col Fuaran.Core.Column.ofFloats "wind" _.Wind
        col Fuaran.Core.Column.ofFloats "solar" _.Solar
        col Fuaran.Core.Column.ofFloats "hydro" _.Hydro
        col Fuaran.Core.Column.ofFloats "total" _.Total
        col Fuaran.Core.Column.ofFloats "capacity" _.Capacity ] }

let private telemetrySeedJVal: JVal =
  ColumnCodec.encodeJson (DataSource.Embedded telemetryTable)

let telemetrySource: Binding<Map<string, obj> seq> =
  Binding.Transform(
    TransformSource.Live(Binding.State("ca.telemetry", Some telemetrySeedJVal), DataSource.Embedded telemetryTable),
    [],
    None
  )

// ─── 2. Pre-binned hourly wind output frequency dataset (Histogram) ──────────

let windHistogramRows: Map<string, obj> list =
  [ 0.0, 50.0, 310.0
    50.0, 100.0, 640.0
    100.0, 150.0, 1180.0
    150.0, 200.0, 1420.0
    200.0, 250.0, 580.0
    250.0, 300.0, 210.0 ]
  |> List.map (fun (lo, hi, hours) -> Map.ofList [ "from", box lo; "to", box hi; "hours", box hours ])

let windHistogramSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList windHistogramRows))

// ─── 3. Regional five-number hourly output summaries + outliers (BoxPlot) ────

let regionalBoxPlotRows: Map<string, obj> list =
  let boxRow (region: string) (lo: float, q1: float, med: float, q3: float, hi: float) (outlier: float option) =
    [ yield "region", box region
      yield "low", box lo
      yield "q1", box q1
      yield "median", box med
      yield "q3", box q3
      yield "high", box hi
      match outlier with
      | Some o -> yield "outlier", box o
      | None -> () ]
    |> Map.ofList

  [ boxRow "North" (42.0, 96.0, 134.0, 178.0, 218.0) (Some 246.0)
    boxRow "Highlands" (58.0, 118.0, 162.0, 208.0, 244.0) (Some 272.0)
    Map.ofList [ "region", box "Highlands"; "outlier", box 289.0 ]
    boxRow "Coast" (28.0, 74.0, 112.0, 154.0, 196.0) None
    boxRow "Midlands" (22.0, 52.0, 84.0, 122.0, 168.0) (Some 198.0) ]

let regionalBoxPlotSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList regionalBoxPlotRows))

// ─── 4. Clean-grid maintenance schedule spans (RangeBar) ─────────────────────

let maintenanceRangeRows: Map<string, obj> list =
  [ "North Array", "2026-01-12", "2026-02-06"
    "North Array", "2026-05-08", "2026-05-27"
    "Highlands Hydro", "2026-02-14", "2026-03-22"
    "East Interconnector", "2026-03-04", "2026-04-16"
    "Coast Battery", "2026-04-20", "2026-06-10" ]
  |> List.map (fun (asset, startIso, endIso) ->
    Map.ofList [ "asset", box asset; "start", box startIso; "finish", box endIso ])

let maintenanceRangeSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList maintenanceRangeRows))

// ─── 5. Clean-grid installed capacity breakdown (Treemap) ────────────────────

let capacityTreemapRows: Map<string, obj> list =
  [ "Offshore Wind", "Wind", 240.0
    "Onshore Wind", "Wind", 155.0
    "Utility Solar", "Solar", 165.0
    "Rooftop Solar", "Solar", 95.0
    "Pumped Hydro", "Hydro", 130.0
    "Run-of-River", "Hydro", 85.0 ]
  |> List.map (fun (plant, sector, mw) -> Map.ofList [ "plant", box plant; "sector", box sector; "mw", box mw ])

let capacityTreemapSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList capacityTreemapRows))

// ─── 6. Directed acyclic generation-to-demand energy balance (Sankey) ────────

let energySankeyRows: Map<string, obj> list =
  [ "Wind", "Grid Hub", 420.0
    "Solar", "Grid Hub", 285.0
    "Hydro", "Grid Hub", 215.0
    "Grid Hub", "Industry", 410.0
    "Grid Hub", "Homes", 330.0
    "Grid Hub", "Storage", 180.0 ]
  |> List.map (fun (src, dst, gwh) -> Map.ofList [ "from", box src; "to", box dst; "gwh", box gwh ])

let energySankeySource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList energySankeyRows))

// ─── 7. Six-ward regional surplus map with island, lake hole & gate (Choropleth) ───

/// Six projected grid wards (y running down):
/// - `Highlands` carries a second disjoint ring (offshore island).
/// - `Midlands` carries an interior ring (reservoir hole) and `Withheld = true`
///   (sentinel `7731.9` must never enter the colour scale or rendered SVG).
/// - `Valleys` is omitted from the rows (absent ward, rendered uncoloured).
let wardRegions: ChartRegion list =
  [ Fuaran.region "North" [ [ 0.0; 0.0; 100.0; 0.0; 100.0; 95.0; 0.0; 95.0 ] ]
    |> Fuaran.regionLabel "North" (50.0, 48.0)
    Fuaran.region
      "Highlands"
      [ [ 100.0; 0.0; 200.0; 0.0; 200.0; 95.0; 100.0; 95.0 ]
        [ 212.0; 10.0; 248.0; 10.0; 248.0; 38.0; 212.0; 38.0 ] ]
    |> Fuaran.regionLabel "Highlands" (150.0, 48.0)
    Fuaran.region "Coast" [ [ 200.0; 46.0; 290.0; 46.0; 290.0; 120.0; 200.0; 120.0 ] ]
    |> Fuaran.regionLabel "Coast" (245.0, 83.0)
    Fuaran.region "Valleys" [ [ 0.0; 95.0; 100.0; 95.0; 100.0; 190.0; 0.0; 190.0 ] ]
    |> Fuaran.regionLabel "Valleys" (50.0, 142.0)
    Fuaran.region
      "Midlands"
      [ [ 100.0; 95.0; 200.0; 95.0; 200.0; 190.0; 100.0; 190.0 ]
        [ 136.0; 128.0; 164.0; 128.0; 164.0; 156.0; 136.0; 156.0 ] ]
    |> Fuaran.regionLabel "Midlands" (150.0, 112.0)
    Fuaran.region "Estuary" [ [ 200.0; 120.0; 290.0; 120.0; 290.0; 190.0; 200.0; 190.0 ] ]
    |> Fuaran.regionLabel "Estuary" (245.0, 155.0) ]

let wardChoroplethRows: Map<string, obj> list =
  [ "North", 26.0, false
    "Highlands", 41.0, false
    "Coast", -14.0, false
    "Midlands", 7731.9, true
    "Estuary", 18.0, false ]
  |> List.map (fun (ward, surplus, withheld) ->
    Map.ofList [ "ward", box ward; "surplus", box surplus; "withheld", box withheld ])

let wardChoroplethSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList wardChoroplethRows))

// ─── 8. 2D regional surplus matrix slice for Heatmap ─────────────────────────

type SurplusCell =
  { Month: string
    Region: string
    Surplus: float option
    Withheld: bool }

/// Regional monthly surplus (GWh vs target) over the same H1 2026 horizon.
/// Coast/Mar omits its surplus value (absent cell — rendered as a surface
/// outline, never zero); Midlands/May is withheld by a disclosure gate
/// (`Withheld = true` — its sentinel value 88.5 must never reach the scale or
/// rendered SVG).
let surplusCells: SurplusCell list =
  [ // North
    { Month = "Jan"
      Region = "North"
      Surplus = Some 18.0
      Withheld = false }
    { Month = "Feb"
      Region = "North"
      Surplus = Some 11.0
      Withheld = false }
    { Month = "Mar"
      Region = "North"
      Surplus = Some 26.0
      Withheld = false }
    { Month = "Apr"
      Region = "North"
      Surplus = Some 9.0
      Withheld = false }
    { Month = "May"
      Region = "North"
      Surplus = Some -6.0
      Withheld = false }
    { Month = "Jun"
      Region = "North"
      Surplus = Some 14.0
      Withheld = false }
    // Highlands
    { Month = "Jan"
      Region = "Highlands"
      Surplus = Some 34.0
      Withheld = false }
    { Month = "Feb"
      Region = "Highlands"
      Surplus = Some 29.0
      Withheld = false }
    { Month = "Mar"
      Region = "Highlands"
      Surplus = Some 41.0
      Withheld = false }
    { Month = "Apr"
      Region = "Highlands"
      Surplus = Some 15.0
      Withheld = false }
    { Month = "May"
      Region = "Highlands"
      Surplus = Some 4.0
      Withheld = false }
    { Month = "Jun"
      Region = "Highlands"
      Surplus = Some 22.0
      Withheld = false }
    // Coast (Mar absent/null)
    { Month = "Jan"
      Region = "Coast"
      Surplus = Some -14.0
      Withheld = false }
    { Month = "Feb"
      Region = "Coast"
      Surplus = Some -8.0
      Withheld = false }
    { Month = "Mar"
      Region = "Coast"
      Surplus = None
      Withheld = false }
    { Month = "Apr"
      Region = "Coast"
      Surplus = Some 19.0
      Withheld = false }
    { Month = "May"
      Region = "Coast"
      Surplus = Some 31.0
      Withheld = false }
    { Month = "Jun"
      Region = "Coast"
      Surplus = Some 38.0
      Withheld = false }
    // Midlands (May withheld by disclosure gate)
    { Month = "Jan"
      Region = "Midlands"
      Surplus = Some -28.0
      Withheld = false }
    { Month = "Feb"
      Region = "Midlands"
      Surplus = Some -19.0
      Withheld = false }
    { Month = "Mar"
      Region = "Midlands"
      Surplus = Some -5.0
      Withheld = false }
    { Month = "Apr"
      Region = "Midlands"
      Surplus = Some 12.0
      Withheld = false }
    { Month = "May"
      Region = "Midlands"
      Surplus = Some 88.5
      Withheld = true }
    { Month = "Jun"
      Region = "Midlands"
      Surplus = Some 24.0
      Withheld = false } ]

let surplusMatrixRows: Map<string, obj> list =
  surplusCells
  |> List.map (fun c ->
    [ yield "month", box c.Month
      yield "region", box c.Region
      yield "withheld", box c.Withheld
      match c.Surplus with
      | Some v -> yield "surplus", box v
      | None -> () ]
    |> Map.ofList)

let surplusMatrixSource: Binding<Map<string, obj> seq> =
  Binding.Static(Some(Seq.ofList surplusMatrixRows))

// ─── Declarative atlas state ─────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type AtlasFocus =
  | AllThirteen
  | Single of ChartKind

[<RequireQualifiedAccess>]
type SortOrder =
  | SourceOrder
  | TotalDesc
  | TotalAsc

[<RequireQualifiedAccess>]
type XAxisMode =
  | CategoryOrNumeric
  | Temporal

[<RequireQualifiedAccess>]
type HeatmapScaleMode =
  | Sequential
  | Diverging

[<RequireQualifiedAccess>]
type ValueScaleMode =
  | IncludeZero
  | FitData
  | Log10

type AtlasState =
  { Focus: AtlasFocus
    Stacked: bool
    Orientation: Orientation
    Sort: SortOrder
    Legend: ChartLegendPosition
    XMode: XAxisMode
    ValueScale: ValueScaleMode
    Curve: CurveMethod
    Markers: bool
    DataLabels: ChartDataLabels
    HeatmapScale: HeatmapScaleMode
    Exportable: bool }

let defaultState: AtlasState =
  { Focus = AtlasFocus.AllThirteen
    Stacked = true
    Orientation = Orientation.Vertical
    Sort = SortOrder.SourceOrder
    Legend = ChartLegendPosition.Right
    XMode = XAxisMode.CategoryOrNumeric
    ValueScale = ValueScaleMode.IncludeZero
    Curve = CurveMethod.Linear
    Markers = false
    DataLabels = ChartDataLabels.Off
    HeatmapScale = HeatmapScaleMode.Diverging
    Exportable = false }

let allKinds: ChartKind list =
  [ ChartKind.Bar
    ChartKind.Line
    ChartKind.Area
    ChartKind.Scatter
    ChartKind.Pie
    ChartKind.Donut
    ChartKind.Histogram
    ChartKind.BoxPlot
    ChartKind.RangeBar
    ChartKind.Treemap
    ChartKind.Sankey
    ChartKind.Choropleth
    ChartKind.Heatmap ]

let kindSlug (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar -> "bar"
  | ChartKind.Line -> "line"
  | ChartKind.Area -> "area"
  | ChartKind.Scatter -> "scatter"
  | ChartKind.Pie -> "pie"
  | ChartKind.Donut -> "donut"
  | ChartKind.Histogram -> "histogram"
  | ChartKind.BoxPlot -> "boxplot"
  | ChartKind.RangeBar -> "rangebar"
  | ChartKind.Treemap -> "treemap"
  | ChartKind.Sankey -> "sankey"
  | ChartKind.Choropleth -> "choropleth"
  | ChartKind.Heatmap -> "heatmap"

let kindLabel (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar -> "Bar"
  | ChartKind.Line -> "Line"
  | ChartKind.Area -> "Area"
  | ChartKind.Scatter -> "Scatter"
  | ChartKind.Pie -> "Pie"
  | ChartKind.Donut -> "Donut"
  | ChartKind.Histogram -> "Histogram"
  | ChartKind.BoxPlot -> "BoxPlot"
  | ChartKind.RangeBar -> "RangeBar"
  | ChartKind.Treemap -> "Treemap"
  | ChartKind.Sankey -> "Sankey"
  | ChartKind.Choropleth -> "Choropleth"
  | ChartKind.Heatmap -> "Heatmap"

let kindNote (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar ->
    "Grouped or stacked monthly mix (vertical or horizontal) with a 240 GWh reference line and declarative row sort."
  | ChartKind.Line ->
    "Multi-series trajectory with categorical or ISO-date temporal X, linear or monotone-cubic curves, markers, and IncludeZero/FitData/Log10 Y scale."
  | ChartKind.Area ->
    "Translucent area bands with full-contrast series edges, toggling stacked cumulative supply vs overlaid curves and inline EndsWithSeries labels."
  | ChartKind.Scatter ->
    "Numeric demand vs output (or dated temporal X) with bubble area encoding installed capacity (MW) and configurable value-axis scale."
  | ChartKind.Pie ->
    "Single-series polar share over total monthly generation, honouring declarative row sort and legend edge."
  | ChartKind.Donut ->
    "Polar share ring with InnerRadius = 0.65 and CentreLabel = 'H1 GWh', writing the formatted total inside the ring."
  | ChartKind.Histogram ->
    "Pre-binned continuous hourly wind-output intervals [from, to) via BinEndField = 'to' with a vertical ReferenceLineX goal at 160 MW."
  | ChartKind.BoxPlot ->
    "Five-number hourly output summaries (low, q1, median, q3, high) per region with OutlierField = 'outlier' and vertical/horizontal orientation."
  | ChartKind.RangeBar ->
    "Turbine and interconnector maintenance windows on a ChartYScale.Temporal span axis, packing multiple spans per asset lane."
  | ChartKind.Treemap ->
    "Area-proportional installed-capacity tiles grouped by clean-energy sector via GroupField = 'sector'."
  | ChartKind.Sankey ->
    "Directed acyclic energy-balance ribbons from Wind, Solar, and Hydro through Grid Hub to Industry, Homes, and Storage."
  | ChartKind.Choropleth ->
    "Six projected regional wards with Highlands island ring, Midlands reservoir hole + WithheldField gate, and Valleys absent-ward outline."
  | ChartKind.Heatmap ->
    "Binned 2D region × month surplus grid: Coast/Mar is absent (null outline), Midlands/May is withheld by gate."

let private sortOption (order: SortOrder) : ChartSort option =
  match order with
  | SortOrder.SourceOrder -> None
  | SortOrder.TotalDesc ->
    Some
      { Field = "total"
        Direction = SortDirection.Desc }
  | SortOrder.TotalAsc ->
    Some
      { Field = "total"
        Direction = SortDirection.Asc }

let private dataLabelsOption (labels: ChartDataLabels) : ChartDataLabels option =
  match labels with
  | ChartDataLabels.Off -> None
  | ChartDataLabels.Ends -> Some ChartDataLabels.Ends

let private valueScaleOption (mode: ValueScaleMode) : ChartYScale option =
  match mode with
  | ValueScaleMode.IncludeZero -> None
  | ValueScaleMode.FitData -> Some ChartYScale.FitData
  | ValueScaleMode.Log10 -> Some ChartYScale.Log10

let private curveOption (curve: CurveMethod) : CurveMethod option =
  match curve with
  | CurveMethod.Linear -> None
  | other -> Some other

let private rampScale (mode: HeatmapScaleMode) : ChartScale =
  match mode with
  | HeatmapScaleMode.Sequential -> ChartScale.Sequential(None, None)
  | HeatmapScaleMode.Diverging -> ChartScale.Diverging(Some 0.0, None, None)

/// Construct a validated, self-contained `Chart` node for `kind` under `state`.
let buildChartNode (state: AtlasState) (kind: ChartKind) : Node<'msg> =
  let id = "ca-chart-" + kindSlug kind
  let temporal = state.XMode = XAxisMode.Temporal
  let labels = dataLabelsOption state.DataLabels
  let lineLegend = Some state.Legend

  // `EndsWithSeries` is admitted only on single-panel Line/Area charts (FUARAN172);
  // multi-series/slice kinds fall back to `Right`, and `ChartMarks` kinds omit `LegendPosition`.
  let nonLineLegend =
    match state.Legend with
    | ChartLegendPosition.EndsWithSeries -> Some ChartLegendPosition.Right
    | other -> Some other

  let yScale = valueScaleOption state.ValueScale
  let curve = curveOption state.Curve

  let spec: ChartSpec<'msg> =
    match kind with
    | ChartKind.Bar ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Bar
          Source = telemetrySource
          XField = "month"
          YFields = [ "wind"; "solar"; "hydro" ]
          Stacked = state.Stacked
          Orientation = state.Orientation
          SortBy = sortOption state.Sort
          LegendPosition = nonLineLegend
          DataLabels = labels
          Exportable = state.Exportable
          XTitle = Some(TextSource.Literal "Month")
          YTitle = Some(TextSource.Literal "Generation (GWh)")
          Title =
            Some(
              TextSource.Literal(
                if state.Stacked then
                  "Bar · Stacked Monthly Mix"
                else
                  "Bar · Grouped Monthly Mix"
              )
            )
          Subtitle = Some(TextSource.Literal "Clean-grid output by source (GWh)")
          Annotations = Some [ ChartAnnotation.ReferenceLine(240.0, Some(TextSource.Literal "Target")) ] }

    | ChartKind.Line ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Line
          Source = telemetrySource
          XField = if temporal then "date" else "month"
          YFields = [ "wind"; "solar"; "hydro" ]
          Stacked = false
          XScale = if temporal then Some ChartXScale.Temporal else None
          YScale = yScale
          Curve = curve
          Markers = state.Markers
          SortBy = if temporal then None else sortOption state.Sort
          LegendPosition = lineLegend
          DataLabels = labels
          Exportable = state.Exportable
          XTitle = if temporal then None else Some(TextSource.Literal "Month")
          YTitle = Some(TextSource.Literal "Generation (GWh)")
          Title =
            Some(
              TextSource.Literal(
                if temporal then
                  "Line · Temporal Trajectory"
                else
                  "Line · Monthly Trajectory"
              )
            )
          Subtitle = Some(TextSource.Literal "Wind, solar, and hydro curves") }

    | ChartKind.Area ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Area
          Source = telemetrySource
          XField = if temporal then "date" else "month"
          YFields = [ "wind"; "solar"; "hydro" ]
          Stacked = state.Stacked
          XScale = if temporal then Some ChartXScale.Temporal else None
          Curve = curve
          Markers = state.Markers
          SortBy = if temporal then None else sortOption state.Sort
          LegendPosition = lineLegend
          DataLabels = labels
          Exportable = state.Exportable
          XTitle = if temporal then None else Some(TextSource.Literal "Month")
          YTitle = Some(TextSource.Literal "Generation (GWh)")
          Title =
            Some(
              TextSource.Literal(
                if state.Stacked then
                  "Area · Cumulative Supply"
                else
                  "Area · Overlaid Supply"
              )
            )
          Subtitle = Some(TextSource.Literal "Translucent wash with full-contrast edges") }

    | ChartKind.Scatter ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Scatter
          Source = telemetrySource
          XField = if temporal then "date" else "demand"
          YFields = [ "wind"; "solar" ]
          Stacked = false
          XScale = if temporal then Some ChartXScale.Temporal else None
          YScale = yScale
          SizeField = Some "capacity"
          SortBy = None
          LegendPosition = nonLineLegend
          DataLabels = None
          Exportable = state.Exportable
          XTitle =
            if temporal then
              None
            else
              Some(TextSource.Literal "Grid demand (GW)")
          YTitle = Some(TextSource.Literal "Output (GWh)")
          Title =
            Some(
              TextSource.Literal(
                if temporal then
                  "Scatter · Dated Bubble Output"
                else
                  "Scatter · Demand vs Output"
              )
            )
          Subtitle = Some(TextSource.Literal "Bubble area encodes installed capacity (MW)") }

    | ChartKind.Pie ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Pie
          Source = telemetrySource
          XField = "month"
          YFields = [ "total" ]
          Stacked = false
          XScale = None
          SortBy = sortOption state.Sort
          LegendPosition = nonLineLegend
          DataLabels = None
          Exportable = state.Exportable
          Title = Some(TextSource.Literal "Pie · Half-Year Output Share")
          Subtitle = Some(TextSource.Literal "Total clean generation by month (GWh)") }

    | ChartKind.Donut ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Donut
          Source = telemetrySource
          XField = "month"
          YFields = [ "total" ]
          InnerRadius = Some 0.65
          CentreLabel = Some(TextSource.Literal "H1 GWh")
          SortBy = sortOption state.Sort
          LegendPosition = nonLineLegend
          DataLabels = labels
          Exportable = state.Exportable
          Title = Some(TextSource.Literal "Donut · Half-Year Output Ring")
          Subtitle = Some(TextSource.Literal "InnerRadius 0.65 with formatted total in the ring") }

    | ChartKind.Histogram ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Histogram
          Source = windHistogramSource
          XField = "from"
          BinEndField = Some "to"
          YFields = [ "hours" ]
          LegendPosition = nonLineLegend
          DataLabels = labels
          Exportable = state.Exportable
          XTitle = Some(TextSource.Literal "Hourly wind output bin (MW)")
          YTitle = Some(TextSource.Literal "Hours in H1")
          Title = Some(TextSource.Literal "Histogram · Wind Output Distribution")
          Subtitle = Some(TextSource.Literal "Equal-width [from, to) MW bins with 160 MW firm goal")
          Annotations = Some [ ChartAnnotation.ReferenceLineX(160.0, Some(TextSource.Literal "Goal")) ] }

    | ChartKind.BoxPlot ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.BoxPlot
          Source = regionalBoxPlotSource
          XField = "region"
          YFields = [ "low"; "q1"; "median"; "q3"; "high" ]
          OutlierField = Some "outlier"
          Orientation = state.Orientation
          YScale = yScale
          Exportable = state.Exportable
          XTitle = Some(TextSource.Literal "Region")
          YTitle = Some(TextSource.Literal "Hourly output (MW)")
          Title = Some(TextSource.Literal "BoxPlot · Regional Output Spread")
          Subtitle = Some(TextSource.Literal "Five-number quartiles per region plus storm-peak outliers") }

    | ChartKind.RangeBar ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.RangeBar
          Source = maintenanceRangeSource
          XField = "asset"
          YFields = [ "start"; "finish" ]
          YScale = Some ChartYScale.Temporal
          Orientation = state.Orientation
          Exportable = state.Exportable
          XTitle = Some(TextSource.Literal "Grid asset")
          YTitle = Some(TextSource.Literal "Outage window (2026)")
          Title = Some(TextSource.Literal "RangeBar · Maintenance Windows")
          Subtitle = Some(TextSource.Literal "Temporal spans per asset lane (North Array carries two windows)") }

    | ChartKind.Treemap ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Treemap
          Source = capacityTreemapSource
          XField = "plant"
          YFields = [ "mw" ]
          GroupField = Some "sector"
          DataLabels = labels
          Exportable = state.Exportable
          Title = Some(TextSource.Literal "Treemap · Installed Clean Capacity")
          Subtitle = Some(TextSource.Literal "Area-proportional MW tiles grouped by sector") }

    | ChartKind.Sankey ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Sankey
          Source = energySankeySource
          XField = "from"
          YFields = [ "to"; "gwh" ]
          DataLabels = labels
          Exportable = state.Exportable
          Title = Some(TextSource.Literal "Sankey · Clean-Grid Energy Flows")
          Subtitle = Some(TextSource.Literal "Acyclic H1 GWh balance from sources through Grid Hub to demand") }

    | ChartKind.Choropleth ->
      let scale = rampScale state.HeatmapScale

      { Defaults.chart<'msg> with
          Kind = ChartKind.Choropleth
          Source = wardChoroplethSource
          XField = "ward"
          YFields = [ "surplus" ]
          Regions = wardRegions
          Scale = Some scale
          WithheldField = Some "withheld"
          DataLabels = labels
          Exportable = state.Exportable
          Title =
            Some(
              TextSource.Literal(
                match state.HeatmapScale with
                | HeatmapScaleMode.Sequential -> "Choropleth · Ward Surplus Map (Sequential)"
                | HeatmapScaleMode.Diverging -> "Choropleth · Ward Surplus Map (Diverging)"
              )
            )
          Subtitle = Some(TextSource.Literal "Highlands island ring; Midlands lake hole & withheld; Valleys absent") }

    | ChartKind.Heatmap ->
      let scale = rampScale state.HeatmapScale

      { Defaults.chart<'msg> with
          Kind = ChartKind.Heatmap
          Source = surplusMatrixSource
          XField = "month"
          YFields = [ "region"; "surplus" ]
          Stacked = false
          XScale = None
          SortBy = None
          Scale = Some scale
          WithheldField = Some "withheld"
          LegendPosition = nonLineLegend
          DataLabels = labels
          Exportable = state.Exportable
          XTitle = Some(TextSource.Literal "Month")
          YTitle = Some(TextSource.Literal "Region")
          Title =
            Some(
              TextSource.Literal(
                match state.HeatmapScale with
                | HeatmapScaleMode.Sequential -> "Heatmap · Regional Surplus (Sequential)"
                | HeatmapScaleMode.Diverging -> "Heatmap · Regional Surplus (Diverging)"
              )
            )
          Subtitle = Some(TextSource.Literal "Coast/Mar absent (null); Midlands/May withheld by gate") }

  Fuaran.chart id spec

// ─── Layout diagnostics measurement (Charts.tryLowerWithDiagnostics) ─────────

type KindDiagnosticsSummary =
  { Kind: ChartKind
    PlotAreaFraction: float
    XLabelRung: string
    LegendPlacement: string
    Compromises: int
    FindingCodes: string list }

let private placementText (pos: ChartLegendPosition) : string =
  match pos with
  | ChartLegendPosition.Right -> "Right"
  | ChartLegendPosition.Top -> "Top"
  | ChartLegendPosition.Bottom -> "Bottom"
  | ChartLegendPosition.None -> "None"
  | ChartLegendPosition.EndsWithSeries -> "EndsWithSeries"

let measureDiagnostics (state: AtlasState) (kind: ChartKind) : Result<KindDiagnosticsSummary, string> =
  let node: Node<obj> = buildChartNode state kind

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      match
        Charts.tryLowerWithDiagnostics Charts.ChartLimits.defaults Charts.ChartStyle.defaults spec (Seq.toList rows)
      with
      | Ok(_, diag) ->
        let compromises =
          diag.TruncatedCategoryLabels
          + diag.TruncatedTickLabels
          + diag.TruncatedLegendLabels
          + diag.SuppressedDataLabels
          + diag.SuppressedAnnotationLabels
          + diag.HiddenLegendEntries

        Ok
          { Kind = kind
            PlotAreaFraction = diag.PlotAreaFraction
            XLabelRung = diag.XLabelRung
            LegendPlacement = placementText diag.LegendPlacement
            Compromises = compromises
            FindingCodes = diag.Findings |> List.map _.Code }
      | Error refusal -> Error(Charts.describeRefusal refusal)
    | _ -> Error "source not resolved"
  | _ -> Error "not a Chart node"

// ─── Pure Fuaran.UI layout helpers ───────────────────────────────────────────

let private uiButton (id: string) (label: string) (active: bool) (msg: 'msg) : Node<'msg> =
  let ctor =
    if active then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCard (id: string) (heading: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private uiBadge (id: string) (tone: ToneVariant) (label: string) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiFact (id: string) (label: string) (value: string) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  Fuaran.table
    id
    { Defaults.table<'msg> with
        Headers = headers |> List.map TextSource.Literal
        Rows = rows |> List.map (List.map TextSource.Literal) }

/// Build either the responsive 13-chart atlas grid or a single focused chart card.
let buildAtlasTree (state: AtlasState) : Node<'msg> =
  let cardFor (kind: ChartKind) =
    let slug = kindSlug kind

    uiCard
      ("ca-card-" + slug)
      (kindLabel kind)
      [ buildChartNode state kind; Fuaran.text ("ca-note-" + slug) (kindNote kind) ]

  match state.Focus with
  | AtlasFocus.AllThirteen ->
    Fuaran.box
      "ca-atlas-grid"
      { Defaults.box<'msg> with
          Layout = LayoutMode.Grid(2, Some "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))", Some 16)
          Role = BoxRole.Group
          Children = allKinds |> List.map cardFor }
  | AtlasFocus.Single kind -> cardFor kind

// ─── Interactive showcase page ───────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | SetFocus of AtlasFocus
  | SetStacked of bool
  | SetOrientation of Orientation
  | SetSort of SortOrder
  | SetXMode of XAxisMode
  | SetValueScale of ValueScaleMode
  | SetCurve of CurveMethod
  | SetMarkers of bool
  | SetLegend of ChartLegendPosition
  | SetDataLabels of ChartDataLabels
  | SetHeatmapScale of HeatmapScaleMode
  | SetExportable of bool
  | Reset

let private paletteFindings: Palette.PaletteFinding list =
  Palette.validate Defaults.charts
  @ Charts.ChartStyle.rampFindings Charts.ChartStyle.defaults

let private controlGroup (id: string) (label: string) (buttons: Node<Msg> list) : Node<Msg> =
  uiRow id 6 (uiBadge (id + "-label") ToneVariant.Default label :: buttons)

let private controlsTree (state: AtlasState) : Node<Msg> =
  let focusRow =
    controlGroup
      "ca-focus-row"
      "Focus"
      (uiButton
        "ca-focus-all"
        "All 13 kinds"
        (state.Focus = AtlasFocus.AllThirteen)
        (Msg.SetFocus AtlasFocus.AllThirteen)
       :: (allKinds
           |> List.map (fun k ->
             uiButton
               ("ca-focus-" + kindSlug k)
               (kindLabel k)
               (state.Focus = AtlasFocus.Single k)
               (Msg.SetFocus(AtlasFocus.Single k)))))

  let encodingRow =
    uiRow
      "ca-encoding-row"
      14
      [ controlGroup
          "ca-stack-group"
          "Bar / Area"
          [ uiButton "ca-stack-on" "Stacked" state.Stacked (Msg.SetStacked true)
            uiButton "ca-stack-off" "Unstacked" (not state.Stacked) (Msg.SetStacked false) ]
        controlGroup
          "ca-orient-group"
          "Orientation"
          [ uiButton
              "ca-orient-v"
              "Vertical"
              (state.Orientation = Orientation.Vertical)
              (Msg.SetOrientation Orientation.Vertical)
            uiButton
              "ca-orient-h"
              "Horizontal"
              (state.Orientation = Orientation.Horizontal)
              (Msg.SetOrientation Orientation.Horizontal) ]
        controlGroup
          "ca-sort-group"
          "Sort"
          [ uiButton "ca-sort-src" "Source" (state.Sort = SortOrder.SourceOrder) (Msg.SetSort SortOrder.SourceOrder)
            uiButton "ca-sort-desc" "Total desc" (state.Sort = SortOrder.TotalDesc) (Msg.SetSort SortOrder.TotalDesc)
            uiButton "ca-sort-asc" "Total asc" (state.Sort = SortOrder.TotalAsc) (Msg.SetSort SortOrder.TotalAsc) ]
        controlGroup
          "ca-xscale-group"
          "X scale"
          [ uiButton
              "ca-x-cat"
              "Category / Numeric"
              (state.XMode = XAxisMode.CategoryOrNumeric)
              (Msg.SetXMode XAxisMode.CategoryOrNumeric)
            uiButton
              "ca-x-temp"
              "Temporal (ISO dates)"
              (state.XMode = XAxisMode.Temporal)
              (Msg.SetXMode XAxisMode.Temporal) ] ]

  let scaleAndCurveRow =
    uiRow
      "ca-scale-curve-row"
      14
      [ controlGroup
          "ca-yscale-group"
          "Y scale (Line / Scatter / BoxPlot)"
          [ uiButton
              "ca-y-zero"
              "IncludeZero"
              (state.ValueScale = ValueScaleMode.IncludeZero)
              (Msg.SetValueScale ValueScaleMode.IncludeZero)
            uiButton
              "ca-y-fit"
              "FitData"
              (state.ValueScale = ValueScaleMode.FitData)
              (Msg.SetValueScale ValueScaleMode.FitData)
            uiButton
              "ca-y-log"
              "Log10"
              (state.ValueScale = ValueScaleMode.Log10)
              (Msg.SetValueScale ValueScaleMode.Log10) ]
        controlGroup
          "ca-curve-group"
          "Line / Area curve"
          [ uiButton "ca-curve-lin" "Linear" (state.Curve = CurveMethod.Linear) (Msg.SetCurve CurveMethod.Linear)
            uiButton
              "ca-curve-cubic"
              "MonotoneCubic"
              (state.Curve = CurveMethod.MonotoneCubic)
              (Msg.SetCurve CurveMethod.MonotoneCubic)
            uiButton "ca-markers" "Markers" state.Markers (Msg.SetMarkers(not state.Markers)) ] ]

  let chromeRow =
    uiRow
      "ca-chrome-row"
      14
      [ controlGroup
          "ca-legend-group"
          "Legend"
          [ uiButton
              "ca-leg-right"
              "Right"
              (state.Legend = ChartLegendPosition.Right)
              (Msg.SetLegend ChartLegendPosition.Right)
            uiButton "ca-leg-top" "Top" (state.Legend = ChartLegendPosition.Top) (Msg.SetLegend ChartLegendPosition.Top)
            uiButton
              "ca-leg-bottom"
              "Bottom"
              (state.Legend = ChartLegendPosition.Bottom)
              (Msg.SetLegend ChartLegendPosition.Bottom)
            uiButton
              "ca-leg-ends"
              "EndsWithSeries"
              (state.Legend = ChartLegendPosition.EndsWithSeries)
              (Msg.SetLegend ChartLegendPosition.EndsWithSeries)
            uiButton
              "ca-leg-none"
              "None"
              (state.Legend = ChartLegendPosition.None)
              (Msg.SetLegend ChartLegendPosition.None) ]
        controlGroup
          "ca-labels-group"
          "Labels"
          [ uiButton "ca-lbl-off" "Off" (state.DataLabels = ChartDataLabels.Off) (Msg.SetDataLabels ChartDataLabels.Off)
            uiButton
              "ca-lbl-ends"
              "Ends"
              (state.DataLabels = ChartDataLabels.Ends)
              (Msg.SetDataLabels ChartDataLabels.Ends) ]
        controlGroup
          "ca-ramp-group"
          "Map / Heatmap ramp"
          [ uiButton
              "ca-ramp-div"
              "Diverging (0)"
              (state.HeatmapScale = HeatmapScaleMode.Diverging)
              (Msg.SetHeatmapScale HeatmapScaleMode.Diverging)
            uiButton
              "ca-ramp-seq"
              "Sequential"
              (state.HeatmapScale = HeatmapScaleMode.Sequential)
              (Msg.SetHeatmapScale HeatmapScaleMode.Sequential) ]
        controlGroup
          "ca-export-group"
          "Export"
          [ uiButton "ca-export-toggle" "CSV / SVG menu" state.Exportable (Msg.SetExportable(not state.Exportable)) ]
        Fuaran.tertiaryButton
          "ca-reset"
          { Defaults.button<Msg> with
              Label = TextSource.Literal "Reset"
              OnClick = Action.dispatch Msg.Reset } ]

  let temporalNote =
    if state.XMode = XAxisMode.Temporal && state.Sort <> SortOrder.SourceOrder then
      [ Fuaran.callout
          "ca-temporal-note"
          { Defaults.callout with
              Heading = Some(TextSource.Literal "Temporal X scale orders by date")
              Body =
                TextSource.Literal
                  "On Line and Area, switching to Temporal binds the DateType column and clears SortBy automatically (Bar, Pie, and Donut stay categorical and keep the active sort)." }
        |> Node.withTone ToneVariant.Info ]
    else
      []

  uiStack "ca-controls-root" 10 ([ focusRow; encodingRow; scaleAndCurveRow; chromeRow ] @ temporalNote)

let private diagnosticsTable (state: AtlasState) : Node<Msg> =
  let visibleKinds =
    match state.Focus with
    | AtlasFocus.AllThirteen -> allKinds
    | AtlasFocus.Single k -> [ k ]

  let rows =
    visibleKinds
    |> List.map (fun k ->
      match measureDiagnostics state k with
      | Ok d ->
        let findingsText =
          if List.isEmpty d.FindingCodes then
            "0 findings (clean)"
          else
            String.concat ", " d.FindingCodes

        [ kindLabel k
          sprintf "%.1f%%" (d.PlotAreaFraction * 100.0)
          d.XLabelRung
          d.LegendPlacement
          string d.Compromises
          findingsText ]
      | Error err -> [ kindLabel k; "–"; "–"; "–"; "–"; "Refused: " + err ])

  uiTable
    "ca-diagnostics-table"
    [ "ChartKind"
      "Plot share"
      "X-label rung"
      "Legend placed"
      "Cut / hidden"
      "Legibility findings" ]
    rows

let private harmonyTree () : Node<Msg> =
  let style = Charts.ChartStyle.defaults
  let gateClean = List.isEmpty paletteFindings

  let statusRow =
    uiRow
      "ca-harmony-facts"
      12
      [ uiBadge
          "ca-palette-gate"
          (if gateClean then
             ToneVariant.Success
           else
             ToneVariant.Critical)
          (if gateClean then
             "ChartPalette & ramp gates passed (0 findings)"
           else
             sprintf "%d palette finding(s)" paletteFindings.Length)
        uiFact "ca-fact-series" "Categorical series" (sprintf "%d CVD-validated hex slots" style.Palette.Length) true
        uiFact
          "ca-fact-ramps"
          "Colour ramps"
          (sprintf "%d sequential · %d diverging bins" style.SequentialRamp.Length style.DivergingRamp.Length)
          false
        uiFact "ca-fact-chrome" "Chrome ink" (sprintf "%s (surface-relative light & dark)" style.Ink) false ]

  let swatchRows =
    [ [ "Categorical series (8)"
        String.concat "  " (Array.toList style.Palette)
        "OKLCH lightness band (light + dark), C >= 0.10, protan/deutan ΔE >= 6.0, normal ΔE >= 15.0" ]
      [ "Sequential ramp (5)"
        String.concat "  " (Array.toList style.SequentialRamp)
        "OKLab step ΔE >= 6.0 (full + CVD) and WCAG >= 4.5:1 against RampLabelInk "
        + style.RampLabelInk ]
      [ "Diverging ramp (7)"
        String.concat "  " (Array.toList style.DivergingRamp)
        "Odd-count midpoint ramp; OKLab step ΔE >= 6.0 and WCAG >= 4.5:1 against "
        + style.RampLabelInk ] ]

  uiStack
    "ca-harmony-root"
    10
    [ statusRow
      uiTable "ca-harmony-table" [ "Token family"; "Hex stops"; "Validated harmony gate" ] swatchRows ]

let private init (_flags: string) : AtlasState * Step<Msg, NoEffect> list = defaultState, []

let private update (msg: Msg) (state: AtlasState) : AtlasState * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetFocus focus -> { state with Focus = focus }, []
  | Msg.SetStacked stacked -> { state with Stacked = stacked }, []
  | Msg.SetOrientation o -> { state with Orientation = o }, []
  | Msg.SetSort sort -> { state with Sort = sort }, []
  | Msg.SetXMode mode -> { state with XMode = mode }, []
  | Msg.SetValueScale vs -> { state with ValueScale = vs }, []
  | Msg.SetCurve c -> { state with Curve = c }, []
  | Msg.SetMarkers m -> { state with Markers = m }, []
  | Msg.SetLegend legend -> { state with Legend = legend }, []
  | Msg.SetDataLabels labels -> { state with DataLabels = labels }, []
  | Msg.SetHeatmapScale scale -> { state with HeatmapScale = scale }, []
  | Msg.SetExportable ex -> { state with Exportable = ex }, []
  | Msg.Reset -> defaultState, []

let private pageView (state: AtlasState) : Node<Msg> =
  let atlasNode: Node<Msg> = buildAtlasTree state

  let wireTargetNode, wireLabel =
    match state.Focus with
    | AtlasFocus.AllThirteen -> atlasNode, "Canonical wire JSON — all thirteen Chart nodes with embedded data"
    | AtlasFocus.Single kind ->
      buildChartNode state kind,
      sprintf "Canonical wire JSON — focused %s ChartSpec with embedded data" (kindLabel kind)

  Exhibit.shellTree
    "chart-atlas"
    "The Chart Atlas"
    "All thirteen pure-SVG chart kinds — Bar, Line, Area, Scatter, Pie, Donut, Histogram, BoxPlot, RangeBar, Treemap, Sankey, Choropleth, and Heatmap — driven by clean-grid datasets with zero third-party charting libraries. Switch focus, stacking, orientation, declarative sort order, temporal ISO-date scales, FitData/Log10 value axes, monotone-cubic curves, inline EndsWithSeries labels, CSV/SVG export, and Choropleth/Heatmap ramps while inspecting live ChartLayoutDiagnostics and the compact canonical wire behind every figure."
    [ ExhibitPatterns.region
        "ca-controls-panel"
        "Declarative chart controls"
        "Every control below is a typed Fuaran.UI node updating the declarative ChartSpec fields; no charting library is imported or configured imperatively."
        [ controlsTree state ]
      ExhibitPatterns.technicalAtlas
        "ca-atlas"
        (ExhibitPatterns.region
          "ca-atlas-panel"
          (match state.Focus with
           | AtlasFocus.AllThirteen -> "All thirteen pure-SVG ChartKinds over clean-grid datasets"
           | AtlasFocus.Single kind -> sprintf "Focused view — %s chart" (kindLabel kind))
          "Each chart carries its data on the wire, lowers deterministically to a DrawingSpec, and renders as inline SVG with accessible data tables."
          [ atlasNode ])
        [ ExhibitPatterns.region
            "ca-diagnostics-panel"
            "Live ChartLayoutDiagnostics inspector"
            "Measured in one pass by Charts.tryLowerWithDiagnostics: plot-area share, X-label tilt rung, resolved legend placement, and any legibility findings."
            [ diagnosticsTable state ]
          ExhibitPatterns.region
            "ca-harmony-panel"
            "Theme-token colour harmony & ramp gates"
            "Series colours and Choropleth/Heatmap ramps are literal hex validated at install by Fuaran.UI.ChartPalette, while axes, gridlines, and labels ink from currentColor."
            [ harmonyTree () ] ]
      Exhibit.wireDrawerTree "ca-wire" wireLabel (CJson.encodeNode wireTargetNode) ]
    [ Exhibit.Claim.Verified
        "All thirteen ChartKind variants (Bar, Line, Area, Scatter, Pie, Donut, Histogram, BoxPlot, RangeBar, Treemap, Sankey, Choropleth, and Heatmap) lower through Fuaran.UI.Charts and render as inline SVG via Fuaran.UI.Renderer with zero third-party charting libraries and zero network egress."
      Exhibit.Claim.Verified
        "Both Heatmap (Coast/Mar absent, Midlands/May withheld) and Choropleth (Highlands island ring, Midlands lake hole + WithheldField gate, Valleys absent ward) strip withheld values before scale binning so sentinel numbers never reach the SVG or colour key."
      Exhibit.Claim.Verified
        "Charts.tryLowerWithDiagnostics measures every visible chart's plot-area fraction, X-label rung, legend placement, and legibility findings live from the exact lowering pass that produced the SVG."
      Exhibit.Claim.Verified
        "Theme-token colour harmony is measured live by Fuaran.UI.ChartPalette.validate (OKLCH lightness band, chroma floor, and protan/deutan ΔE across light and dark surfaces) and ChartStyle.rampFindings (OKLab step separation and AA label contrast on both ramps)."
      Exhibit.Claim.Limit
        "Charts here render with the corpus-pinned ChartStyle.defaults rather than installing a custom runtime brand palette; live theme-palette installation and refusal diagnostics are demonstrated in Bring Your Own Tokens."
      Exhibit.Claim.Limit
        "Interactive chart handles and viewport/brush zooming have dedicated exhibits in Visualisation (Draggable Chart Handles and Zoom, Brush & High-Density Canvas)." ]

let private componentSpec: Component<string, AtlasState, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun state -> TreeView.ofTree (pageView state))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
