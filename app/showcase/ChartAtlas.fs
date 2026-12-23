module Fuaran.Showcase.ChartAtlas

// ============================================================================
//  The Chart Atlas — all six pure-SVG `ChartKind` variants (`Bar`, `Line`,
//  `Area`, `Scatter`, `Pie`, and `Heatmap`) over one coherent clean-grid
//  telemetry dataset, authored as 100% pure `Fuaran.UI` nodes.
//
//  Every figure lowers deterministically through `Fuaran.UI.Charts` into a
//  canonical `DrawingSpec` and renders as inline SVG with zero third-party
//  charting libraries and zero network egress. Interactive toggles update the
//  declarative `ChartSpec` values (stacking, row sort order, temporal vs
//  category/numeric X scale, legend placement, data labels, and sequential vs
//  diverging heatmap scale). With labels on, a stacked bar writes each stack's
//  total at its cap, a grouped bar every cap value or (when the widest will not
//  fit its slot) none, a line or an area each series' last value beside its end
//  point, and a heatmap each cell's value.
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

// ─── Shared clean-grid telemetry dataset ─────────────────────────────────────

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

// ─── 2D regional surplus matrix slice for Heatmap ────────────────────────────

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
  | AllSix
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

type AtlasState =
  { Focus: AtlasFocus
    Stacked: bool
    Sort: SortOrder
    Legend: ChartLegendPosition
    XMode: XAxisMode
    DataLabels: ChartDataLabels
    HeatmapScale: HeatmapScaleMode }

let defaultState: AtlasState =
  { Focus = AtlasFocus.AllSix
    Stacked = true
    Sort = SortOrder.SourceOrder
    Legend = ChartLegendPosition.Right
    XMode = XAxisMode.CategoryOrNumeric
    DataLabels = ChartDataLabels.Off
    HeatmapScale = HeatmapScaleMode.Diverging }

let allKinds: ChartKind list =
  [ ChartKind.Bar
    ChartKind.Line
    ChartKind.Area
    ChartKind.Scatter
    ChartKind.Pie
    ChartKind.Heatmap ]

let kindSlug (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar -> "bar"
  | ChartKind.Line -> "line"
  | ChartKind.Area -> "area"
  | ChartKind.Scatter -> "scatter"
  | ChartKind.Pie -> "pie"
  | ChartKind.Heatmap -> "heatmap"
  | ChartKind.Donut -> "donut"
  | ChartKind.Histogram -> "histogram"
  | ChartKind.BoxPlot -> "boxplot"
  | ChartKind.RangeBar -> "rangebar"
  | ChartKind.Treemap -> "treemap"
  | ChartKind.Sankey -> "sankey"
  | ChartKind.Choropleth -> "choropleth"

let kindLabel (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar -> "Bar"
  | ChartKind.Line -> "Line"
  | ChartKind.Area -> "Area"
  | ChartKind.Scatter -> "Scatter"
  | ChartKind.Pie -> "Pie"
  | ChartKind.Heatmap -> "Heatmap"
  | ChartKind.Donut -> "Donut"
  | ChartKind.Histogram -> "Histogram"
  | ChartKind.BoxPlot -> "BoxPlot"
  | ChartKind.RangeBar -> "RangeBar"
  | ChartKind.Treemap -> "Treemap"
  | ChartKind.Sankey -> "Sankey"
  | ChartKind.Choropleth -> "Choropleth"

let kindNote (kind: ChartKind) : string =
  match kind with
  | ChartKind.Bar -> "Grouped or stacked monthly mix with a 240 GWh reference line and declarative row sort."
  | ChartKind.Line ->
    "Multi-series trajectory switching cleanly between categorical months and a continuous ISO-date temporal axis."
  | ChartKind.Area ->
    "Translucent area bands with full-contrast series edges, toggling stacked cumulative supply vs overlaid bands."
  | ChartKind.Scatter ->
    "Numeric demand vs output (or dated temporal X) with bubble area encoding installed capacity (MW)."
  | ChartKind.Pie ->
    "Single-series polar share over total monthly generation, honouring declarative row sort and legend edge."
  | ChartKind.Heatmap ->
    "Binned 2D region × month surplus grid: Coast/Mar is absent (null outline), Midlands/May is withheld by gate."
  | ChartKind.Donut -> "Polar share ring with configurable inner radius and optional centre total label."
  | ChartKind.Histogram -> "Pre-binned continuous intervals over equal-width [from, to) buckets."
  | ChartKind.BoxPlot -> "Five-number summary boxes and whiskers per group with explicit outlier points."
  | ChartKind.RangeBar -> "Start-to-end spans along numerical, calendar-date, or UTC-instant lanes."
  | ChartKind.Treemap -> "Area-proportional tiles arranged in at most one grouping level."
  | ChartKind.Sankey -> "Directed acyclic node-to-node flows weighted by conserved quantity."
  | ChartKind.Choropleth ->
    "Region polygons shaded by sequential or diverging binned scale with absent/withheld states."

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

/// Construct a validated, self-contained `Chart` node for `kind` under `state`.
let buildChartNode (state: AtlasState) (kind: ChartKind) : Node<'msg> =
  let id = "ca-chart-" + kindSlug kind
  let temporal = state.XMode = XAxisMode.Temporal
  let labels = dataLabelsOption state.DataLabels
  let legend = Some state.Legend

  let spec: ChartSpec<'msg> =
    match kind with
    | ChartKind.Bar ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Bar
          Source = telemetrySource
          XField = "month"
          YFields = [ "wind"; "solar"; "hydro" ]
          Stacked = state.Stacked
          SortBy = sortOption state.Sort
          LegendPosition = legend
          DataLabels = labels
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
          SortBy = if temporal then None else sortOption state.Sort
          LegendPosition = legend
          DataLabels = labels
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
          SortBy = if temporal then None else sortOption state.Sort
          LegendPosition = legend
          DataLabels = labels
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
          SizeField = Some "capacity"
          SortBy = None
          LegendPosition = legend
          DataLabels = None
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
          LegendPosition = legend
          DataLabels = None
          Title = Some(TextSource.Literal "Pie · Half-Year Output Share")
          Subtitle = Some(TextSource.Literal "Total clean generation by month (GWh)") }

    | ChartKind.Heatmap ->
      let scale =
        match state.HeatmapScale with
        | HeatmapScaleMode.Sequential -> ChartScale.Sequential(None, None)
        | HeatmapScaleMode.Diverging -> ChartScale.Diverging(Some 0.0, None, None)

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
          LegendPosition = legend
          DataLabels = labels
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

    | _ ->
      { Defaults.chart<'msg> with
          Kind = ChartKind.Donut
          Source = telemetrySource
          XField = "month"
          YFields = [ "total" ]
          LegendPosition = legend
          Title = Some(TextSource.Literal(kindLabel kind)) }

  Fuaran.chart id spec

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

/// Build either the full 2-column 6-chart atlas grid or a single focused chart card.
let buildAtlasTree (state: AtlasState) : Node<'msg> =
  let cardFor (kind: ChartKind) =
    let slug = kindSlug kind

    uiCard
      ("ca-card-" + slug)
      (kindLabel kind)
      [ buildChartNode state kind; Fuaran.text ("ca-note-" + slug) (kindNote kind) ]

  match state.Focus with
  | AtlasFocus.AllSix ->
    Fuaran.box
      "ca-atlas-grid"
      { Defaults.box<'msg> with
          Layout = LayoutMode.Grid(2, None, Some 16)
          Role = BoxRole.Group
          Children = allKinds |> List.map cardFor }
  | AtlasFocus.Single kind -> cardFor kind

// ─── Interactive showcase page ───────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | SetFocus of AtlasFocus
  | SetStacked of bool
  | SetSort of SortOrder
  | SetXMode of XAxisMode
  | SetLegend of ChartLegendPosition
  | SetDataLabels of ChartDataLabels
  | SetHeatmapScale of HeatmapScaleMode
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
      (uiButton "ca-focus-all" "Show all six" (state.Focus = AtlasFocus.AllSix) (Msg.SetFocus AtlasFocus.AllSix)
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
          "Heatmap scale"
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
                  "On Line and Area, switching to Temporal binds the DateType column and clears SortBy automatically (Bar and Pie stay categorical and keep the active sort)." }
        |> Node.withTone ToneVariant.Info ]
    else
      []

  uiStack "ca-controls-root" 10 ([ focusRow; encodingRow; chromeRow ] @ temporalNote)

let private capabilityTable (state: AtlasState) : Node<Msg> =
  let temporal = state.XMode = XAxisMode.Temporal

  let sortText =
    match state.Sort with
    | SortOrder.SourceOrder -> "Source order"
    | SortOrder.TotalDesc -> "total desc"
    | SortOrder.TotalAsc -> "total asc"

  let legendText =
    match state.Legend with
    | ChartLegendPosition.Right -> "Right column"
    | ChartLegendPosition.Top -> "Top band"
    | ChartLegendPosition.Bottom -> "Bottom band"
    | ChartLegendPosition.None -> "Hidden"
    | ChartLegendPosition.EndsWithSeries -> "Ends with series"

  let rows =
    [ [ "Bar"
        "month (category)"
        "wind, solar, hydro"
        (if state.Stacked then "Stacked" else "Grouped")
        sortText
        "ReferenceLine @ 240; " + legendText ]
      [ "Line"
        (if temporal then "date (Temporal)" else "month (category)")
        "wind, solar, hydro"
        "Unstacked"
        (if temporal then "Date order" else sortText)
        legendText ]
      [ "Area"
        (if temporal then "date (Temporal)" else "month (category)")
        "wind, solar, hydro"
        (if state.Stacked then "Stacked" else "Overlaid")
        (if temporal then "Date order" else sortText)
        legendText ]
      [ "Scatter"
        (if temporal then "date (Temporal)" else "demand (numeric)")
        "wind, solar"
        "Unstacked"
        "Continuous X"
        "SizeField = capacity; " + legendText ]
      [ "Pie"
        "month (polar slices)"
        "total (single series)"
        "Unstacked"
        sortText
        legendText ]
      [ "Heatmap"
        "month × region (2D grid)"
        "region, surplus"
        "Binned ramp"
        "Grid order"
        (match state.HeatmapScale with
         | HeatmapScaleMode.Diverging -> "Diverging (mid 0); null + withheld"
         | HeatmapScaleMode.Sequential -> "Sequential; null + withheld") ] ]

  uiTable
    "ca-capability-table"
    [ "ChartKind"
      "X axis"
      "Y fields"
      "Stacking"
      "Row order"
      "Active channels" ]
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
          "Heatmap ramps"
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
  | Msg.SetSort sort -> { state with Sort = sort }, []
  | Msg.SetXMode mode -> { state with XMode = mode }, []
  | Msg.SetLegend legend -> { state with Legend = legend }, []
  | Msg.SetDataLabels labels -> { state with DataLabels = labels }, []
  | Msg.SetHeatmapScale scale -> { state with HeatmapScale = scale }, []
  | Msg.Reset -> defaultState, []

let private pageView (state: AtlasState) : Node<Msg> =
  let atlasNode: Node<Msg> = buildAtlasTree state

  let wireTargetNode, wireLabel =
    match state.Focus with
    | AtlasFocus.AllSix -> atlasNode, "Canonical wire JSON — all six Chart nodes with embedded typed tables"
    | AtlasFocus.Single kind ->
      buildChartNode state kind,
      sprintf "Canonical wire JSON — focused %s ChartSpec with embedded typed table" (kindLabel kind)

  Exhibit.shellTree
    "chart-atlas"
    "The Chart Atlas"
    "Six pure-SVG chart kinds — Bar, Line, Area, Scatter, Pie, and Heatmap — driven by one shared clean-grid telemetry dataset with zero third-party charting libraries. Switch focus, stacking, declarative sort order, temporal ISO-date scales, legend edges, data labels (a stacked bar's totals, a line's or an area's end values, a heatmap's cells), and heatmap ramps while inspecting the compact canonical wire behind every figure."
    // The controls are a full-width band over the atlas, so the six charts keep
    // the whole width of the page; the matrix and the gates read beside each other below.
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
           | AtlasFocus.AllSix -> "All six pure-SVG ChartKinds over one shared dataset"
           | AtlasFocus.Single kind -> sprintf "Focused view — %s chart" (kindLabel kind))
          "Each chart binds the embedded Fuaran.Core.Table directly on the wire, lowers deterministically to a DrawingSpec, and renders as inline SVG."
          [ atlasNode ])
        [ ExhibitPatterns.region
            "ca-matrix-panel"
            "Active ChartSpec channel matrix"
            "How the current toggles map onto each ChartKind while satisfying every PreEmitValidate rule."
            [ capabilityTable state ]
          ExhibitPatterns.region
            "ca-harmony-panel"
            "Theme-token colour harmony & ramp gates"
            "Series colours and heatmap ramps are literal hex validated at install by Fuaran.UI.ChartPalette, while axes, gridlines, and labels ink from currentColor."
            [ harmonyTree () ] ]
      Exhibit.wireDrawerTree "ca-wire" wireLabel (CJson.encodeNode wireTargetNode) ]
    [ Exhibit.Claim.Verified
        "All six ChartKind variants (Bar, Line, Area, Scatter, Pie, Heatmap) lower through Fuaran.UI.Charts and render as inline SVG via Fuaran.UI.Renderer with zero third-party charting libraries and zero network egress."
      Exhibit.Claim.Verified
        "The H1 telemetry table (carrying a typed DateType column) rides the wire inside Binding.Transform, and the 2D regional surplus matrix rides as canonical Binding.Static rows with an omitted absent cell (Coast/Mar) and a boolean WithheldField gate (Midlands/May); all six charts pass PreEmitValidate.validate cleanly."
      Exhibit.Claim.Verified
        "Every control button, badge, fact readout, capability table, and chart card on this page is rendered as a typed Fuaran.UI node — toggling stacking, sort order, temporal X scale, legend placement, endpoint data labels, and heatmap scale rewrites the declarative ChartSpec values."
      Exhibit.Claim.Verified
        "Theme-token colour harmony is measured live by Fuaran.UI.ChartPalette.validate (OKLCH lightness band, chroma floor, and protan/deutan ΔE across light and dark surfaces) and ChartStyle.rampFindings (OKLab step separation and AA label contrast on both heatmap ramps)."
      Exhibit.Claim.Limit
        "Charts here render with the corpus-pinned ChartStyle.defaults rather than installing a custom runtime brand palette; live theme-palette installation and refusal diagnostics are demonstrated in Bring Your Own Tokens."
      Exhibit.Claim.Limit
        "Cross-filtering clicks between charts are not wired in this atlas; declarative chart-to-chart selection filtering is demonstrated in Linked Brushing." ]

let private componentSpec: Component<string, AtlasState, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun state -> TreeView.ofTree (pageView state))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
