module Fuaran.Showcase.ChartHandles

// ============================================================================
//  Draggable Chart Handles — `ChartSpec.Handles` (Phase 3129) in pure
//  `Fuaran.UI` + `Fuaran.MVU`.
//
//  Every handle on a chart holds one plain number or ISO date under a `State`
//  key of its own, in the data's own units:
//
//    • `Fuaran.movablePoint` drags individual `ChartSeriesRole.Forecast` bar
//      caps (`Q3` and `Q4`) while `Fuaran.movableLine` drags a quarterly
//      revenue goal across the plot. Paired `Slider` controls bind the exact
//      same `State` keys, and a downstream `Binding.Transform` grid + headline
//      metrics read those keys as `TransformParam`s to recompute the annual
//      forecast and goal surplus live.
//    • `Fuaran.movableLine` on a `ChartYScale.Log10` tail-latency curve
//      (`p50` through `p99.9`, 6.5 ms to 920 ms) lowers with an invertible
//      `DrawingScaleKind.Log10` coordinate map so dragging the SLA threshold
//      line writes exact milliseconds back to `StateStore` and re-filters the
//      breaching-quantiles table.
//    • `Fuaran.movableMarker` drags a vertical cutover date across a
//      `ChartXScale.Temporal` rollout curve, sharing one ISO-date `State` key
//      with a `DateTime` picker and a post-cutover milestone table.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── State keys shared between chart handles, form controls & pipelines ──────

[<Literal>]
let Q3PlanKey = "ch.plan.q3"

[<Literal>]
let Q4PlanKey = "ch.plan.q4"

[<Literal>]
let GoalKey = "ch.plan.goal"

[<Literal>]
let SlaBudgetKey = "ch.latency.sla"

[<Literal>]
let P99TargetKey = "ch.latency.p99"

[<Literal>]
let CutoverDateKey = "ch.rollout.cutover"

let defaultQ3Plan = 168.0
let defaultQ4Plan = 184.0
let defaultGoal = 160.0
let defaultSlaMs = 150.0
let defaultP99Ms = 240.0
let defaultCutoverIso = "2026-03-28"

// ─── 1. Quarterly Forecast Plan (`movablePoint` + `movableLine`) ─────────────

type PlanRow =
  { Quarter: string
    PriorYear: float
    Plan: float }

let planRows: PlanRow list =
  [ { Quarter = "Q1"
      PriorYear = 128.0
      Plan = 142.0 }
    { Quarter = "Q2"
      PriorYear = 136.0
      Plan = 158.0 }
    { Quarter = "Q3"
      PriorYear = 144.0
      Plan = defaultQ3Plan }
    { Quarter = "Q4"
      PriorYear = 156.0
      Plan = defaultQ4Plan } ]

let planTable: Table =
  let col build name pick =
    build name (planRows |> List.map pick |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "quarter" StringType
        Field.create "prior" FloatType
        Field.create "plan" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "quarter" _.Quarter
        col Fuaran.Core.Column.ofFloats "prior" _.PriorYear
        col Fuaran.Core.Column.ofFloats "plan" _.Plan ] }

let private planParams: TransformParam list =
  [ binding.param "q3" (Binding.State(Q3PlanKey, Some(JFloat defaultQ3Plan)))
    binding.param "q4" (Binding.State(Q4PlanKey, Some(JFloat defaultQ4Plan)))
    binding.param "goal" (Binding.State(GoalKey, Some(JFloat defaultGoal))) ]

/// Substitute the live `Q3` and `Q4` handle values into `effective_plan` and
/// compute `surplus` against the draggable `goal` line.
let private effectivePlanExpr: ColExpr =
  Case(
    [ Binary(Eq, Col "quarter", ColExpr.Lit(Str "Q3")), ColExpr.Param "q3"
      Binary(Eq, Col "quarter", ColExpr.Lit(Str "Q4")), ColExpr.Param "q4" ],
    Col "plan"
  )

let planDerivedPipeline: Transform list =
  [ Derive("effective_plan", effectivePlanExpr)
    Derive("surplus", Binary(Sub, Col "effective_plan", ColExpr.Param "goal")) ]

let private annualTotalPipeline: Transform list =
  planDerivedPipeline
  @ [ GroupBy(
        [],
        [ { Name = "annual_plan"
            Fn = Sum
            Of = "effective_plan"
            Weight = None } ]
      ) ]

let private annualSurplusPipeline: Transform list =
  planDerivedPipeline
  @ [ GroupBy(
        [],
        [ { Name = "net_surplus"
            Fn = Sum
            Of = "surplus"
            Weight = None } ]
      ) ]

let private liveSource (stateKey: string) (tbl: Table) : TransformSource =
  let seed = ColumnCodec.encodeJson (DataSource.Embedded tbl)
  TransformSource.Live(Binding.State(stateKey, Some seed), DataSource.Embedded tbl)

let private planSource: TransformSource = liveSource "ch.plan.table" planTable

let private stepping (step: float) (h: ChartHandle) : ChartHandle = { h with Step = Some step }

let buildPlanChartNode () : Node<'msg> =
  Fuaran.chart
    "chd-plan-chart"
    { Defaults.chart<'msg> with
        Kind = ChartKind.Bar
        Source = Binding.Transform(planSource, [], None)
        XField = "quarter"
        YFields = []
        Stacked = false
        Series =
          Some
            [ { Defaults.chartSeries "prior" with
                  Label = Some(TextSource.Literal "Prior year")
                  Role = Some ChartSeriesRole.Comparison }
              { Defaults.chartSeries "plan" with
                  Label = Some(TextSource.Literal "2026 forecast plan")
                  Role = Some ChartSeriesRole.Forecast } ]
        Handles =
          [ Fuaran.movableLine "Quarterly goal ($k)" GoalKey (90.0, 240.0) defaultGoal
            |> stepping 5.0
            Fuaran.movablePoint "Q3 forecast ($k)" Q3PlanKey (90.0, 250.0) "plan" "Q3"
            |> stepping 2.0
            Fuaran.movablePoint "Q4 forecast ($k)" Q4PlanKey (90.0, 250.0) "plan" "Q4"
            |> stepping 2.0 ]
        XTitle = Some(TextSource.Literal "Quarter")
        YTitle = Some(TextSource.Literal "Revenue ($k)")
        Title = Some(TextSource.Literal "Quarterly Plan · Draggable Bar Caps & Goal Line")
        Subtitle = Some(TextSource.Literal "Drag Q3 or Q4 forecast caps or the horizontal goal line") }

// ─── 2. Logarithmic Tail-Latency SLA (`movableLine` + `movablePoint` on Log10) ───

type LatencyRow = { Quantile: string; LatencyMs: float }

let latencyRows: LatencyRow list =
  [ { Quantile = "p50"; LatencyMs = 6.5 }
    { Quantile = "p75"; LatencyMs = 14.0 }
    { Quantile = "p90"; LatencyMs = 32.0 }
    { Quantile = "p95"; LatencyMs = 78.0 }
    { Quantile = "p99"
      LatencyMs = defaultP99Ms }
    { Quantile = "p99.9"
      LatencyMs = 920.0 } ]

let latencyTable: Table =
  let col build name pick =
    build name (latencyRows |> List.map pick |> Vector.ofList) AllValid

  { Schema = [ Field.create "quantile" StringType; Field.create "latency_ms" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "quantile" _.Quantile
        col Fuaran.Core.Column.ofFloats "latency_ms" _.LatencyMs ] }

let private latencyParams: TransformParam list =
  [ binding.param "sla" (Binding.State(SlaBudgetKey, Some(JFloat defaultSlaMs)))
    binding.param "p99" (Binding.State(P99TargetKey, Some(JFloat defaultP99Ms))) ]

let private effectiveLatencyExpr: ColExpr =
  Case([ Binary(Eq, Col "quantile", ColExpr.Lit(Str "p99")), ColExpr.Param "p99" ], Col "latency_ms")

let latencyBreachPipeline: Transform list =
  [ Derive("effective_ms", effectiveLatencyExpr)
    Derive("headroom_ms", Binary(Sub, ColExpr.Param "sla", Col "effective_ms"))
    Filter(Binary(Gt, Col "effective_ms", ColExpr.Param "sla")) ]

let private latencySource: TransformSource =
  liveSource "ch.latency.table" latencyTable

let buildLatencyChartNode () : Node<'msg> =
  Fuaran.chart
    "chd-latency-chart"
    { Defaults.chart<'msg> with
        Kind = ChartKind.Line
        Source = Binding.Transform(latencySource, [], None)
        XField = "quantile"
        YFields = [ "latency_ms" ]
        YScale = Some ChartYScale.Log10
        Markers = true
        Handles =
          [ Fuaran.movableLine "SLA budget (ms)" SlaBudgetKey (2.0, 2000.0) defaultSlaMs
            Fuaran.movablePoint "p99 knot (ms)" P99TargetKey (20.0, 1500.0) "latency_ms" "p99" ]
        XTitle = Some(TextSource.Literal "Percentile")
        YTitle = Some(TextSource.Literal "Response latency (ms, Log10)")
        Title = Some(TextSource.Literal "Tail Latency · Logarithmic Y Scale & SLA Handle")
        Subtitle = Some(TextSource.Literal "Dragging on Log10 inverts exponentially into exact milliseconds") }

// ─── 3. Temporal Rollout Cutover (`movableMarker` on ChartXScale.Temporal) ───

type RolloutRow =
  { DayIso: string
    DateDays: int
    ActiveTenants: float
    Milestone: string }

let rolloutRows: RolloutRow list =
  [ { DayIso = "2026-03-01"
      DateDays = TemporalText.daysOfCivil 2026 3 1
      ActiveTenants = 18.0
      Milestone = "Canary ring" }
    { DayIso = "2026-03-10"
      DateDays = TemporalText.daysOfCivil 2026 3 10
      ActiveTenants = 42.0
      Milestone = "EU-West cohort" }
    { DayIso = "2026-03-19"
      DateDays = TemporalText.daysOfCivil 2026 3 19
      ActiveTenants = 86.0
      Milestone = "Billing migration" }
    { DayIso = "2026-03-28"
      DateDays = TemporalText.daysOfCivil 2026 3 28
      ActiveTenants = 148.0
      Milestone = "Default v2 cutover" }
    { DayIso = "2026-04-08"
      DateDays = TemporalText.daysOfCivil 2026 4 8
      ActiveTenants = 215.0
      Milestone = "Enterprise SSO wave" }
    { DayIso = "2026-04-18"
      DateDays = TemporalText.daysOfCivil 2026 4 18
      ActiveTenants = 276.0
      Milestone = "Legacy v1 sunset" }
    { DayIso = "2026-04-28"
      DateDays = TemporalText.daysOfCivil 2026 4 28
      ActiveTenants = 310.0
      Milestone = "Full fleet steady-state" } ]

let rolloutTable: Table =
  let col build name pick =
    build name (rolloutRows |> List.map pick |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "day" StringType
        Field.create "day_date" DateType
        Field.create "tenants" FloatType
        Field.create "milestone" StringType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "day" _.DayIso
        col Fuaran.Core.Column.ofDates "day_date" _.DateDays
        col Fuaran.Core.Column.ofFloats "tenants" _.ActiveTenants
        col Fuaran.Core.Column.ofStrs "milestone" _.Milestone ] }

let private rolloutSource: TransformSource =
  liveSource "ch.rollout.table" rolloutTable

let private rolloutParams: TransformParam list =
  [ binding.param "cutover" (Binding.State(CutoverDateKey, Some(JStr defaultCutoverIso))) ]

let rolloutPostCutoverPipeline: Transform list =
  [ Filter(Binary(Ge, Col "day", ColExpr.Param "cutover")) ]

let buildRolloutChartNode () : Node<'msg> =
  Fuaran.chart
    "chd-rollout-chart"
    { Defaults.chart<'msg> with
        Kind = ChartKind.Line
        Source = Binding.Transform(rolloutSource, [], None)
        XField = "day_date"
        YFields = [ "tenants" ]
        XScale = Some ChartXScale.Temporal
        Curve = Some CurveMethod.MonotoneCubic
        Markers = true
        Handles = [ Fuaran.movableMarker "Cutover gate" CutoverDateKey ("2026-03-04", "2026-04-24") defaultCutoverIso ]
        YTitle = Some(TextSource.Literal "Migrated tenants")
        Title = Some(TextSource.Literal "Rollout Schedule · Draggable Temporal Event Marker")
        Subtitle = Some(TextSource.Literal "Drag the vertical cutover marker across calendar dates") }

// ─── Complete exhibit page tree ──────────────────────────────────────────────

let private sliderField
  (id: string)
  (label: string)
  (stateKey: string)
  (defaultVal: float)
  (minVal: float)
  (maxVal: float)
  (stepVal: float)
  (unitLabel: string)
  : FormField<'msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind =
      FormFieldKind.sliderControl (
        Binding.State(stateKey, Some defaultVal),
        minVal,
        maxVal,
        step = stepVal,
        unit = unitLabel
      )
    Required = false
    Help = Some(TextSource.Literal(sprintf "Bound to State key '%s'" stateKey))
    Rule = None
    Affordance = None }

let private resetAllAction<'msg> : Action<'msg> =
  Action.chain
    [ Action.setState Q3PlanKey (JFloat defaultQ3Plan)
      Action.setState Q4PlanKey (JFloat defaultQ4Plan)
      Action.setState GoalKey (JFloat defaultGoal)
      Action.setState SlaBudgetKey (JFloat defaultSlaMs)
      Action.setState P99TargetKey (JFloat defaultP99Ms)
      Action.setState CutoverDateKey (JStr defaultCutoverIso) ]

let private rowText (field: string) (r: Map<string, obj>) : string =
  defaultArg (Map.tryFind field r |> Option.map string) ""

let private rowFloat (field: string) (r: Map<string, obj>) : float =
  match Map.tryFind field r with
  | Some(:? float as f) -> f
  | Some(:? int as n) -> float n
  | _ -> 0.0

let buildExhibitTree () : Node<'msg> =
  let planChart = buildPlanChartNode ()
  let latencyChart = buildLatencyChartNode ()
  let rolloutChart = buildRolloutChartNode ()

  let planMetrics =
    Fuaran.box
      "chd-plan-metrics"
      { Defaults.box<'msg> with
          Layout = LayoutMode.Grid(2, None, Some 12)
          Role = BoxRole.Group
          Children =
            [ Fuaran.metric
                "chd-annual-plan"
                { Defaults.metric with
                    Label = TextSource.Literal "Annual forecast plan ($k)"
                    Value = Binding.Transform(planSource, annualTotalPipeline, Some planParams)
                    Format = format.number (Some 1) }
              Fuaran.metric
                "chd-annual-surplus"
                { Defaults.metric with
                    Label = TextSource.Literal "Net surplus vs goal ($k)"
                    Value = Binding.Transform(planSource, annualSurplusPipeline, Some planParams)
                    Format = format.number (Some 1) } ] }

  let planGrid =
    Fuaran.grid
      "chd-plan-grid"
      id
      { Defaults.grid<Map<string, obj>, 'msg> with
          Source = Binding.Transform(planSource, planDerivedPipeline, Some planParams)
          RowKey = rowText "quarter"
          Columns =
            [ Column.text "Quarter" (rowText "quarter")
              Column.numeric "Prior ($k)" (rowFloat "prior")
              |> Column.withFormat (format.number (Some 0))
              Column.numeric "Plan ($k)" (rowFloat "effective_plan")
              |> Column.withFormat (format.number (Some 0))
              Column.numeric "Vs goal ($k)" (rowFloat "surplus")
              |> Column.withFormat (format.number (Some 0)) ] }

  let planControls =
    ExhibitPatterns.region
      "chd-plan-bench"
      "Shared StateStore controls & live derivation"
      "Each slider binds the exact State key the chart handle writes. Dragging either the bar cap or the slider updates both and re-evaluates the pipeline below."
      [ Fuaran.form
          "chd-plan-form"
          { Defaults.form<'msg> with
              SubmitLabel = TextSource.Literal "Reset all handles to defaults"
              OnSubmit = resetAllAction
              Fields =
                [ sliderField "chd-q3-slider" "Q3 forecast cap" Q3PlanKey defaultQ3Plan 90.0 250.0 2.0 "$k"
                  sliderField "chd-q4-slider" "Q4 forecast cap" Q4PlanKey defaultQ4Plan 90.0 250.0 2.0 "$k"
                  sliderField "chd-goal-slider" "Quarterly goal line" GoalKey defaultGoal 90.0 240.0 5.0 "$k" ] }
        planMetrics
        planGrid ]

  let latencyGrid =
    Fuaran.grid
      "chd-latency-grid"
      id
      { Defaults.grid<Map<string, obj>, 'msg> with
          Source = Binding.Transform(latencySource, latencyBreachPipeline, Some latencyParams)
          RowKey = rowText "quantile"
          Columns =
            [ Column.text "Breaching quantile" (rowText "quantile")
              Column.numeric "Latency (ms)" (rowFloat "effective_ms")
              |> Column.withFormat (format.number (Some 1))
              Column.numeric "SLA headroom (ms)" (rowFloat "headroom_ms")
              |> Column.withFormat (format.number (Some 1)) ] }

  let latencyBench =
    ExhibitPatterns.region
      "chd-latency-bench"
      "Log10 scale inversion & SLA breach filter"
      "On a logarithmic axis, equal pixel steps multiply rather than add. DrawingScaleKind.Log10 inverts pointer Y back into milliseconds and filters quantiles above the SLA line."
      [ Fuaran.form
          "chd-latency-form"
          { Defaults.form<'msg> with
              SubmitLabel = TextSource.Literal "Reset SLA budget (150 ms)"
              OnSubmit =
                Action.chain
                  [ Action.setState SlaBudgetKey (JFloat defaultSlaMs)
                    Action.setState P99TargetKey (JFloat defaultP99Ms) ]
              Fields =
                [ sliderField "chd-sla-slider" "SLA budget line" SlaBudgetKey defaultSlaMs 2.0 2000.0 5.0 "ms"
                  sliderField "chd-p99-slider" "p99 latency knot" P99TargetKey defaultP99Ms 20.0 1500.0 5.0 "ms" ] }
        latencyGrid ]

  let rolloutGrid =
    Fuaran.grid
      "chd-rollout-grid"
      id
      { Defaults.grid<Map<string, obj>, 'msg> with
          Source = Binding.Transform(rolloutSource, rolloutPostCutoverPipeline, Some rolloutParams)
          RowKey = rowText "day"
          Columns =
            [ Column.text "Date" (rowText "day")
              Column.text "Post-cutover wave" (rowText "milestone")
              Column.numeric "Tenants" (rowFloat "tenants")
              |> Column.withFormat (format.number (Some 0)) ] }

  let rolloutBench =
    ExhibitPatterns.region
      "chd-rollout-bench"
      "Temporal marker & Date picker on one key"
      "Fuaran.movableMarker writes YYYY-MM-DD text to 'ch.rollout.cutover'; the Date picker and the milestone Filter pipeline read the same key."
      [ Fuaran.form
          "chd-rollout-form"
          { Defaults.form<'msg> with
              SubmitLabel = TextSource.Literal "Reset cutover (2026-03-28)"
              OnSubmit = Action.setState CutoverDateKey (JStr defaultCutoverIso)
              Fields =
                [ { Id = "chd-cutover-picker"
                    Label = TextSource.Literal "Cutover gate date"
                    Kind =
                      FormFieldKind.dateTimeControl (
                        Binding.State(CutoverDateKey, Some defaultCutoverIso),
                        DateTimeVariant.Date,
                        min = "2026-03-04",
                        max = "2026-04-24"
                      )
                    Required = false
                    Help = Some(TextSource.Literal(sprintf "Bound to State key '%s'" CutoverDateKey))
                    Rule = None
                    Affordance = None } ] }
        rolloutGrid ]

  let wireSnapshot =
    Fuaran.box
      "chd-wire-bundle"
      { Defaults.box<'msg> with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 12)
          Children = [ planChart; latencyChart; rolloutChart ] }

  Exhibit.shellTree
    "chart-handles"
    "Draggable Chart Handles"
    "A chart with ChartSpec.Handles is an input control as well as a view: readers drag Forecast bar caps (movablePoint), horizontal threshold lines (movableLine, including on logarithmic axes), and dated event markers (movableMarker), writing plain numbers and ISO dates directly to StateStore with zero imperative event code."
    [ ExhibitPatterns.interactiveWorkbench
        "chd-plan-wb"
        (ExhibitPatterns.region
          "chd-plan-stage"
          "Forecast bar caps & reference line (movablePoint + movableLine)"
          "Drag the Q3 or Q4 forecast bar cap or the dashed Goal reference line, or use the keyboard arrow keys on each focusable handle."
          [ planChart ])
        [ planControls ]
      ExhibitPatterns.interactiveWorkbench
        "chd-latency-wb"
        (ExhibitPatterns.region
          "chd-latency-stage"
          "Logarithmic SLA threshold & p99 knot (ChartYScale.Log10)"
          "Both handles operate over a base-10 logarithmic Y axis: pointer coordinates invert through DrawingScaleKind.Log10 into true milliseconds."
          [ latencyChart ])
        [ latencyBench ]
      ExhibitPatterns.interactiveWorkbench
        "chd-rollout-wb"
        (ExhibitPatterns.region
          "chd-rollout-stage"
          "Dated event marker on a continuous calendar axis (movableMarker)"
          "Drag the vertical Cutover gate across March–April 2026 to scope the post-cutover migration waves beside it."
          [ rolloutChart ])
        [ rolloutBench ]
      Exhibit.wireDrawerTree
        "chd-wire"
        "Canonical wire JSON — the three handle-bearing Chart nodes"
        (CJson.encodeNode wireSnapshot) ]
    [ Exhibit.Claim.Verified
        "All three ChartHandleMove forms — ReferenceLine, Point (on Forecast bars and Log10 line knots), and EventMarker (on ChartXScale.Temporal) — lower through Fuaran.UI.Charts into invertible DrawingSpec scales and write directly to StateStore."
      Exhibit.Claim.Verified
        "Sliders, Date pickers, Metrics, and DataGrid Transform pipelines share the exact same State keys as the chart handles, keeping controls, visuals, and derived aggregates synchronized declaratively."
      Exhibit.Claim.Verified
        "On ChartYScale.Log10, handle positions and keyboard nudges map through DrawingScaleKind.Log10 so equal visual steps correspond to exact multiplicative ratios in milliseconds."
      Exhibit.Claim.Limit
        "PreEmitValidate (FUARAN217) intentionally refuses Point handles on stacked series (whose drawn cap height is a sum rather than a single cell) and refuses handles on Pie, Donut, Heatmap, and faceted charts." ]

type private Model = unit
type private Msg = NoOp

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain (fun _ -> (), []) (fun _ () -> (), []) (fun _ -> Map.empty) (fun () ->
    TreeView.ofTree (buildExhibitTree ()))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
