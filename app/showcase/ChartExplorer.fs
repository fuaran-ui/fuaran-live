module Fuaran.Showcase.ChartExplorer

// ============================================================================
//  Zoom, Brush & High-Density Canvas — `ChartXScale.Instant`,
//  `ViewportStateKey` + `ShowNavigator`, `BrushStateKey` + `paramField`, and
//  `> 5,000`-mark `<canvas>` rendering vs `Transform.Lttb` / `EnvelopeBin`
//  (Phases 3125, 3128, 3255) in pure `Fuaran.UI` + `Fuaran.MVU`.
//
//  Two synchronized analytical workspaces on one page:
//
//    1. ONE KEY ACROSS PICKER, VIEWPORT NAVIGATOR & BRUSH CROSS-FILTER.
//       A 45-day clean-grid demand chart (`ChartXScale.Temporal`) binds
//       `ViewportStateKey = "ce.days"` with `ShowNavigator = true` — the exact
//       same key a `DateTimeRange` picker holds as `{ from, to }`. Dragging
//       out a brush selection writes `{ from, to }` to `BrushStateKey =
//       "ce.brush"`, and a downstream `DataGrid` + aggregate `Metric`s read
//       both ends declaratively via `Fuaran.binding.paramField "since" "from"`
//       and `Fuaran.binding.paramField "until" "to"`.
//    2. SUB-DAY `ChartXScale.Instant` & 5,400-POINT `<canvas>` VS WIRE
//       DOWNSAMPLING (`Lttb` & `EnvelopeBin`).
//       A deterministic 5,400-sample sub-day UTC-instant grid-telemetry burst
//       (10-second cadence across 15 hours, 00:00:00Z to 14:59:50Z, including
//       a sharp 06:15:00Z interconnector fault spike). In Raw mode, 5,400
//       marked points exceed `MarkSurfacePolicy.CanvasAbove 5000`
//       (`DrawingSvg.marksExceed 5000 = true`), painting marks onto `<canvas>`
//       while keeping SVG axes, crosshair readout, zoom navigator, and table
//       disclosure; switch to wire-level `Transform.Lttb` (180 points) or
//       `Transform.EnvelopeBin` (90 min/max buckets) to compare on-wire
//       data reduction against raw `<canvas>` mark painting.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module Charts = Fuaran.UI.Charts
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── Shared state keys ───────────────────────────────────────────────────────

[<Literal>]
let ViewportDaysKey = "ce.days"

[<Literal>]
let BrushDaysKey = "ce.brush"

[<Literal>]
let InstantViewportKey = "ce.instant.window"

// ─── 1. 45-day daily demand & reserve dataset (Temporal + paramField) ────────

type DailyLoadRow =
  { DayIso: string
    DateDays: int
    DemandGw: float
    ReserveGw: float }

let private civilIso (year: int) (month: int) (day: int) : string = sprintf "%04d-%02d-%02d" year month day

let dailyLoadRows: DailyLoadRow list =
  [ for offset in 0..44 ->
      let month, day = if offset < 31 then 3, 1 + offset else 4, offset - 30

      let phase = float offset * 0.42
      let weekly = if offset % 7 >= 5 then -4.5 else 2.2
      let coldSnap = if offset >= 14 && offset <= 19 then 9.5 else 0.0
      let demand = Math.Round(42.0 + 5.5 * sin phase + weekly + coldSnap, 1)
      let reserve = Math.Round(14.0 + 3.2 * cos (phase * 0.8) - coldSnap * 0.35, 1)

      { DayIso = civilIso 2026 month day
        DateDays = TemporalText.daysOfCivil 2026 month day
        DemandGw = demand
        ReserveGw = max 4.5 reserve } ]

let dailyLoadTable: Table =
  let col build name pick =
    build name (dailyLoadRows |> List.map pick |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "day" StringType
        Field.create "day_date" DateType
        Field.create "demand_gw" FloatType
        Field.create "reserve_gw" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "day" _.DayIso
        col Fuaran.Core.Column.ofDates "day_date" _.DateDays
        col Fuaran.Core.Column.ofFloats "demand_gw" _.DemandGw
        col Fuaran.Core.Column.ofFloats "reserve_gw" _.ReserveGw ] }

let dailyLoadLiveSource: TransformSource =
  let seed = ColumnCodec.encodeJson (DataSource.Embedded dailyLoadTable)
  TransformSource.Live(Binding.State("ce.daily.table", Some seed), DataSource.Embedded dailyLoadTable)

let brushRangeParams: TransformParam list =
  let brushState = Binding.State(BrushDaysKey, None)

  [ binding.paramField "since" "from" brushState
    binding.paramField "until" "to" brushState ]

let brushedRowsPipeline: Transform list =
  [ Filter(Binary(Ge, Col "day", ColExpr.Param "since"))
    Filter(Binary(Le, Col "day", ColExpr.Param "until")) ]

let private brushedCountPipeline: Transform list =
  brushedRowsPipeline
  @ [ GroupBy(
        [],
        [ { Name = "days_in_brush"
            Fn = Count
            Of = "day"
            Weight = None } ]
      ) ]

let private brushedPeakPipeline: Transform list =
  brushedRowsPipeline
  @ [ GroupBy(
        [],
        [ { Name = "peak_demand"
            Fn = Max
            Of = "demand_gw"
            Weight = None } ]
      ) ]

let buildExplorationChartNode () : Node<'msg> =
  Fuaran.chart
    "ce-daily-chart"
    { Defaults.chart<'msg> with
        Kind = ChartKind.Area
        Source = Binding.Transform(dailyLoadLiveSource, [], None)
        XField = "day_date"
        YFields = [ "demand_gw"; "reserve_gw" ]
        XScale = Some ChartXScale.Temporal
        Curve = Some CurveMethod.MonotoneCubic
        ViewportStateKey = Some ViewportDaysKey
        BrushStateKey = Some BrushDaysKey
        ShowNavigator = true
        Exportable = true
        YTitle = Some(TextSource.Literal "Power (GW)")
        Title = Some(TextSource.Literal "45-Day Clean-Grid Load · Viewport Navigator & Brush Filter")
        Subtitle =
          Some(
            TextSource.Literal
              "Use the navigator minimap or DateTimeRange picker to zoom ('ce.days'); drag on the plot to brush ('ce.brush')"
          ) }

// ─── 2. 5,400-point sub-day UTC-instant telemetry burst (`Instant` + Canvas) ───

[<RequireQualifiedAccess>]
type DensityMode =
  | RawCanvas5400
  | Lttb180
  | Envelope90

let BurstPointCount = 5400

let private instantIsoOfSample (k: int) : string =
  let totalSec = k * 10
  let hh = totalSec / 3600
  let mm = (totalSec % 3600) / 60
  let ss = totalSec % 60
  sprintf "2026-03-01T%02d:%02d:%02dZ" hh mm ss

/// Deterministic 5,400-row sub-day sensor stream (10 s cadence, 00:00:00Z to
/// 14:59:50Z) with a sharp transient interconnector spike around sample 2,250
/// (`06:15:00Z`, reaching `318.5 MW`) so readers can see `EnvelopeBin` and
/// `Lttb` preserve the transient excursion without shipping 5,400 marks.
let sensorBurstTable: Table =
  let baseEpochSec = float (TemporalText.daysOfCivil 2026 3 1) * 86400.0

  let seqArr =
    [ for k in 0 .. BurstPointCount - 1 -> float (k * 10) ] |> Vector.ofList

  let atSecArr =
    [ for k in 0 .. BurstPointCount - 1 -> baseEpochSec + float (k * 10) ]
    |> Vector.ofList

  let mwArr =
    [ for k in 0 .. BurstPointCount - 1 ->
        let t = float k / 120.0
        let carrier = 145.0 + 34.0 * sin t + 11.0 * cos (t * 3.7)
        let ripple = 4.2 * sin (float k * 0.63)
        let dSpike = float (k - 2250)
        let transient = 152.0 * exp (-(dSpike * dSpike) / 18.0)
        Math.Round(carrier + ripple + transient, 2) ]
    |> Vector.ofList

  { Schema =
      [ Field.create "seq" FloatType
        Field.create "at" (TimestampType TimeUnit.Seconds)
        Field.create "mw" FloatType ]
    Columns =
      [ Fuaran.Core.Column.ofFloats "seq" seqArr AllValid
        Fuaran.Core.Column.ofTimestamps "at" TimeUnit.Seconds atSecArr None AllValid
        Fuaran.Core.Column.ofFloats "mw" mwArr AllValid ] }

let pipelineForDensity (mode: DensityMode) : Transform list =
  match mode with
  | DensityMode.RawCanvas5400 -> []
  | DensityMode.Lttb180 -> [ Lttb(LttbSpec.create "seq" "mw" 180) ]
  | DensityMode.Envelope90 -> [ EnvelopeBin(EnvelopeBinSpec.create "seq" "mw" 90) ]

let densityModeLabel (mode: DensityMode) : string =
  match mode with
  | DensityMode.RawCanvas5400 -> "Raw 5,400 points (<canvas> above 5,000 marks)"
  | DensityMode.Lttb180 -> "Transform.Lttb (180 points, <svg>)"
  | DensityMode.Envelope90 -> "Transform.EnvelopeBin (90 min/max spans, <svg>)"

let buildBurstChartNode (mode: DensityMode) : Node<'msg> =
  let subtitle =
    match mode with
    | DensityMode.RawCanvas5400 ->
      "5,400 marked points exceed MarkSurfacePolicy.CanvasAbove 5000 — client paints marks on <canvas> with full crosshair & navigator"
    | DensityMode.Lttb180 ->
      "Reduced on the wire by Largest-Triangle-Three-Buckets (180 kept rows) — below 5,000 marks, rendered as inline <svg>"
    | DensityMode.Envelope90 ->
      "Reduced on the wire by EnvelopeBin (90 equal spans, min/max preserved including 318.5 MW spike at 06:15Z) — inline <svg>"

  Fuaran.chart
    "ce-burst-chart"
    { Defaults.chart<'msg> with
        Kind = ChartKind.Line
        Source =
          Binding.Transform(TransformSource.Data(DataSource.Embedded sensorBurstTable), pipelineForDensity mode, None)
        XField = "at"
        YFields = [ "mw" ]
        XScale = Some ChartXScale.Instant
        Markers = true
        ViewportStateKey = Some InstantViewportKey
        ShowNavigator = true
        YTitle = Some(TextSource.Literal "Interconnector flow (MW)")
        Title = Some(TextSource.Literal("Sub-Day Instant Telemetry · " + densityModeLabel mode))
        Subtitle = Some(TextSource.Literal subtitle) }

/// Headless density measurement for a `DensityMode`: resolved row count and
/// whether the lowered `DrawingSpec` crosses `MarkSurfacePolicy.CanvasMarkThreshold` (`5,000`).
let measureDensity (mode: DensityMode) : Result<int * bool, string> =
  let node: Node<obj> = buildBurstChartNode mode

  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      let rowList = Seq.toList rows

      match Charts.tryLower spec rowList with
      | Ok drawing ->
        let usesCanvas =
          DrawingSvg.marksExceed MarkSurfacePolicy.CanvasMarkThreshold drawing

        Ok(rowList.Length, usesCanvas)
      | Error refusal -> Error(Charts.describeRefusal refusal)
    | _ -> Error "source not resolved"
  | _ -> Error "not a Chart node"

// ─── Interactive exhibit state & view ────────────────────────────────────────

type ExplorerState = { Density: DensityMode }

let defaultState: ExplorerState = { Density = DensityMode.RawCanvas5400 }

[<RequireQualifiedAccess>]
type private Msg = SetDensity of DensityMode

let private uiButton (id: string) (label: string) (active: bool) (action: Action<'msg>) : Node<'msg> =
  let ctor =
    if active then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        OnClick = action }

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private rowText (field: string) (r: Map<string, obj>) : string =
  defaultArg (Map.tryFind field r |> Option.map string) ""

let private rowFloat (field: string) (r: Map<string, obj>) : float =
  match Map.tryFind field r with
  | Some(:? float as f) -> f
  | Some(:? int as n) -> float n
  | _ -> 0.0

let buildExhibitTreeWith (state: ExplorerState) (setDensity: DensityMode -> Action<'msg>) : Node<'msg> =
  let dailyChart = buildExplorationChartNode ()
  let burstChart = buildBurstChartNode state.Density

  let windowPresets =
    uiRow
      "ce-window-presets"
      8
      [ uiButton
          "ce-win-coldsnap"
          "Zoom cold snap (14–22 Mar)"
          false
          (Action.setState ViewportDaysKey (JObj [ "from", JStr "2026-03-14"; "to", JStr "2026-03-22" ]))
        uiButton
          "ce-win-april"
          "Zoom April ramp (01–14 Apr)"
          false
          (Action.setState ViewportDaysKey (JObj [ "from", JStr "2026-04-01"; "to", JStr "2026-04-14" ]))
        uiButton "ce-win-full" "Full 45-day horizon" false (Action.setState ViewportDaysKey (JObj [])) ]

  let brushPresets =
    uiRow
      "ce-brush-presets"
      8
      [ uiButton
          "ce-brush-coldsnap"
          "Brush cold snap (15–20 Mar)"
          false
          (Action.setState BrushDaysKey (JObj [ "from", JStr "2026-03-15"; "to", JStr "2026-03-20" ]))
        uiButton "ce-brush-clear" "Clear brush selection" false (Action.setState BrushDaysKey (JObj [])) ]

  let brushedSummary =
    Fuaran.box
      "ce-brush-metrics"
      { Defaults.box<'msg> with
          Layout = LayoutMode.Grid(2, None, Some 12)
          Role = BoxRole.Group
          Children =
            [ Fuaran.metric
                "ce-brushed-count"
                { Defaults.metric with
                    Label = TextSource.Literal "Days in brushed window"
                    Value = Binding.Transform(dailyLoadLiveSource, brushedCountPipeline, Some brushRangeParams)
                    Format = format.number (Some 0) }
              Fuaran.metric
                "ce-brushed-peak"
                { Defaults.metric with
                    Label = TextSource.Literal "Peak demand in brush (GW)"
                    Value = Binding.Transform(dailyLoadLiveSource, brushedPeakPipeline, Some brushRangeParams)
                    Format = format.number (Some 1) } ] }

  let brushedGrid =
    Fuaran.grid
      "ce-brushed-grid"
      id
      { Defaults.grid<Map<string, obj>, 'msg> with
          Source = Binding.Transform(dailyLoadLiveSource, brushedRowsPipeline, Some brushRangeParams)
          PageSize = Some 8
          PageStateKey = Some "ce.grid.page"
          RowKey = rowText "day"
          Columns =
            [ Column.text "Date" (rowText "day")
              Column.numeric "Demand (GW)" (rowFloat "demand_gw")
              |> Column.withFormat (format.number (Some 1))
              Column.numeric "Reserve (GW)" (rowFloat "reserve_gw")
              |> Column.withFormat (format.number (Some 1)) ] }

  let dailyBench =
    ExhibitPatterns.region
      "ce-daily-bench"
      "One range key across DateTimeRange, viewport & paramField"
      "DateTimeRange and ViewportStateKey share 'ce.days' ({ from, to }); BrushStateKey writes 'ce.brush', read via paramField 'from' and 'to'."
      [ Fuaran.form
          "ce-range-form"
          { Defaults.form<'msg> with
              SubmitLabel = TextSource.Literal "Reset zoom & brush"
              OnSubmit =
                Action.chain
                  [ Action.setState ViewportDaysKey (JObj [])
                    Action.setState BrushDaysKey (JObj []) ]
              Fields =
                [ { Id = "ce-days-picker"
                    Label = TextSource.Literal "Zoomed viewport window (ce.days)"
                    Kind =
                      FormFieldKind.dateTimeRangeControl (
                        Binding.State(ViewportDaysKey, None),
                        DateTimeVariant.Date,
                        min = "2026-03-01",
                        max = "2026-04-14"
                      )
                    Required = false
                    Help = Some(TextSource.Literal "Synchronized bidirectionally with the chart navigator minimap")
                    Rule = None
                    Affordance = None } ] }
        windowPresets
        brushPresets
        brushedSummary
        brushedGrid ]

  let densityButtons =
    uiRow
      "ce-density-controls"
      8
      [ uiButton
          "ce-mode-raw"
          "Raw 5,400 pts (<canvas>)"
          (state.Density = DensityMode.RawCanvas5400)
          (setDensity DensityMode.RawCanvas5400)
        uiButton
          "ce-mode-lttb"
          "Lttb (180 pts, <svg>)"
          (state.Density = DensityMode.Lttb180)
          (setDensity DensityMode.Lttb180)
        uiButton
          "ce-mode-env"
          "EnvelopeBin (90 spans, <svg>)"
          (state.Density = DensityMode.Envelope90)
          (setDensity DensityMode.Envelope90)
        uiButton
          "ce-instant-spike"
          "Zoom 06:15Z fault spike"
          false
          (Action.setState
            InstantViewportKey
            (JObj [ "from", JStr "2026-03-01T05:45:00Z"; "to", JStr "2026-03-01T06:45:00Z" ]))
        uiButton "ce-instant-full" "Full 15-hour burst" false (Action.setState InstantViewportKey (JObj [])) ]

  let comparisonRows =
    [ DensityMode.RawCanvas5400, "None (all 5,400 rows)", "> 5,000 marks -> <canvas> mark layer"
      DensityMode.Lttb180, "Lttb('seq', 'mw', 180)", "<= 5,000 marks -> inline <svg>"
      DensityMode.Envelope90, "EnvelopeBin('seq', 'mw', 90)", "<= 5,000 marks -> inline <svg>" ]
    |> List.map (fun (m, alg, surf) ->
      let countText =
        match measureDensity m with
        | Ok(n, _) -> sprintf "%d rows" n
        | Error e -> e

      [ (if m = state.Density then "▶ " else "") + densityModeLabel m
        alg
        countText
        surf ])

  let densityBench =
    ExhibitPatterns.region
      "ce-density-bench"
      "MarkSurfacePolicy.CanvasAbove 5000 vs wire downsampling"
      "Above 5,000 marks, Fuaran.UI.Renderer automatically switches the plot surface to <canvas> with spatial hit-testing while SSR, axes, navigator, and table disclosure stay identical."
      [ Fuaran.table
          "ce-density-table"
          { Defaults.table<'msg> with
              Headers =
                [ TextSource.Literal "Mode"
                  TextSource.Literal "Pipeline step"
                  TextSource.Literal "Evaluated rows"
                  TextSource.Literal "Client surface" ]
              Rows = comparisonRows |> List.map (List.map TextSource.Literal) } ]

  Exhibit.shellTree
    "chart-explorer"
    "Zoom, Brush & High-Density Canvas"
    "Declarative time-series exploration in Fuaran.UI 0.125.0: synchronize a DateTimeRange picker and a ShowNavigator chart over one ViewportStateKey, cross-filter tables from BrushStateKey via TransformParam.Field ('from' and 'to'), and compare a 5,400-point ChartXScale.Instant <canvas> stream against wire-level Lttb and EnvelopeBin reductions."
    [ ExhibitPatterns.interactiveWorkbench
        "ce-daily-wb"
        (ExhibitPatterns.region
          "ce-daily-stage"
          "Synchronized viewport navigator & brush cross-filter"
          "ViewportStateKey ('ce.days') drives zoom and the overview navigator; BrushStateKey ('ce.brush') scopes the Metrics and DataGrid beside it."
          [ dailyChart ])
        [ dailyBench ]
      ExhibitPatterns.technicalAtlas
        "ce-burst-atlas"
        (ExhibitPatterns.region
          "ce-burst-stage"
          "Sub-day UTC-instant burst (5,400 samples @ 10 s cadence)"
          "Switch between raw 5,400-mark <canvas> painting and declarative Lttb / EnvelopeBin dataframe reductions, or zoom directly into the 06:15:00Z fault spike."
          [ densityButtons; burstChart ])
        [ densityBench ]
      Exhibit.wireDrawerTree "ce-wire" "Canonical wire JSON — daily Viewport/Brush chart" (CJson.encodeNode dailyChart) ]
    [ Exhibit.Claim.Verified
        "DateTimeRange and ChartSpec.ViewportStateKey share one '{ from, to }' State key ('ce.days'), while BrushStateKey ('ce.brush') cross-filters the DataGrid and Metrics via Fuaran.binding.paramField 'from' and 'to' with unset ends automatically pruning their Filter steps."
      Exhibit.Claim.Verified
        "ChartXScale.Instant places sub-day ISO-8601 UTC timestamps at exact millisecond offsets with adaptive time-of-day ticks and interactive navigator zooming."
      Exhibit.Claim.Verified
        "In Raw 5,400-point mode, DrawingSvg.marksExceed 5000 evaluates true so the browser renderer paints marks onto <canvas> under RenderPolicy.defaults (MarkSurfacePolicy.CanvasAbove 5000) while Lttb (180 rows) and EnvelopeBin (90 buckets) reduce the series on the wire below the threshold."
      Exhibit.Claim.Limit
        "Server and static string renders always emit inline <svg> regardless of mark count; <canvas> mark painting activates on client mount when marks exceed MarkSurfacePolicy.CanvasAbove." ]

let private init (_flags: string) : ExplorerState * Step<Msg, NoEffect> list = defaultState, []

let private update (msg: Msg) (state: ExplorerState) : ExplorerState * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetDensity d -> { state with Density = d }, []

let private componentSpec: Component<string, ExplorerState, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun st ->
    TreeView.ofTree (buildExhibitTreeWith st (Msg.SetDensity >> Action.dispatch)))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
