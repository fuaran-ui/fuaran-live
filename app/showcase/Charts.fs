module Fuaran.Showcase.Charts

// ============================================================================
//  Chart-as-data – a LIVE dataframe that is data, not a PNG. Pillar:
//  Visualisation, geometry & 3D.
//
//  The whole page is data end-to-end, computed live in the browser:
//
//    • The source DataFrame is an editable Fuaran `DataGrid` node – not a
//      hand-rolled HTML table. Its cells are typed `Column.editable`; editing
//      one dispatches a real `Action`, so the grid IS the app's data surface.
//    • The chart's `Source` is a `Binding.Transform` – an embedded
//      `Fuaran.Core.DataSource` + a declarative pipeline (the real dataframe
//      algebra) that RIDES THE WIRE. Switch into 0.125.0 Composed Dual-Axis
//      mode (`ChartSpec.Series`) to combine `Actual` revenue bars, `Comparison`
//      target bars, derived `+8%` `Forecast` outlook bars, and a `Secondary`
//      right-axis `Line` plotting derived `margin_pct` (`Y2Title`, `Y2Format`),
//      with per-row `FactField` provenance ids and `Exportable` CSV/SVG output.
//    • Toggle `Normalized` 100%-share stacks on `Bar` or `Area`: when negative
//      `variance` is included (`Q3` revenue < target), `Fuaran.UI.Charts`
//      refuses negative shares aloud rather than silently clamping them.
//    • Every edit and spec transition is folded into a real hash-chained
//      op-stream (`TreeOpDiff` + `HashChain.computeHash`): an append-only
//      provenance log of the typed operations between chart versions.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.Ops.Types
open Fuaran.MVU
open Fuaran.UI.MVU

module Diff = Fuaran.UI.OpStream.Replay.TreeOpDiff

// ─── The page messages + the editable source rows ───────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | SetCell of quarter: string * col: string * value: float
  | SetKind of ChartKind
  | SetComposed of bool
  | SetNormalized of bool
  | SetExportable of bool
  | SetRevenue of bool
  | SetTarget of bool
  | SetVariance of bool
  | AllSeries

type private Row =
  { Quarter: string
    FactId: string
    Revenue: float
    Target: float }

let private initialRows: Row list =
  [ { Quarter = "Q1"
      FactId = "sales-q1"
      Revenue = 120.0
      Target = 100.0 }
    { Quarter = "Q2"
      FactId = "sales-q2"
      Revenue = 150.0
      Target = 140.0 }
    { Quarter = "Q3"
      FactId = "sales-q3"
      Revenue = 90.0
      Target = 130.0 }
    { Quarter = "Q4"
      FactId = "sales-q4"
      Revenue = 175.0
      Target = 160.0 } ]

/// The editable rows as a real `Fuaran.Core.Table` (columnar, null-aware) – the
/// embedded source the chart's `Binding.Transform` computes over.
let private sourceTable (rows: Row list) : Table =
  let column build name (read: Row -> 'T) =
    build name (rows |> List.map read |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "quarter" StringType
        Field.create "fact_id" StringType
        Field.create "revenue" FloatType
        Field.create "target" FloatType ]
    Columns =
      [ column Fuaran.Core.Column.ofStrs "quarter" _.Quarter
        column Fuaran.Core.Column.ofStrs "fact_id" _.FactId
        column Fuaran.Core.Column.ofFloats "revenue" _.Revenue
        column Fuaran.Core.Column.ofFloats "target" _.Target ] }

// ─── Declarative transforms (the real dataframe algebra, on the wire) ────────

/// variance = revenue − target
let private varianceExpr: ColExpr = Binary(Sub, Col "revenue", Col "target")

/// outlook = revenue * 1.08 (projected next-year run rate)
let private outlookExpr: ColExpr =
  Binary(Mul, Col "revenue", ColExpr.Lit(Float 1.08))

/// margin_pct = (revenue − target) / target (plotted on Secondary right axis)
let private marginPctExpr: ColExpr = Binary(Div, varianceExpr, Col "target")

let private buildPipeline (variance: bool) (composed: bool) : Fuaran.Compute.Transform list =
  [ if variance then
      Derive("variance", varianceExpr)
    if composed then
      Derive("outlook", outlookExpr)
      Derive("margin_pct", marginPctExpr) ]

let private titleFor (composed: bool) (normalized: bool) (yFields: string list) : string =
  if composed then
    "Quarterly Actual, Comparison & Forecast + Margin % (Dual Axis)"
  else
    let cap (s: string) =
      if s = "" then
        s
      else
        string (System.Char.ToUpper s.[0]) + s.Substring 1

    let suffix = if normalized then " (100% Share)" else ""

    match yFields |> List.map cap with
    | [] -> ""
    | names -> "Quarterly " + String.concat " vs " names + suffix

let private seriesSpec
  (field: string)
  (label: string)
  (kind: ChartSeriesKind)
  (role: ChartSeriesRole)
  (axis: ChartSeriesAxis)
  : ChartSeriesSpec =
  { Field = field
    Label = Some(TextSource.Literal label)
    Kind = Some kind
    Axis = Some axis
    StackGroup = None
    Interval = None
    Role = Some role
    FactField = None }

/// The semantic `Chart` node. `Source` is a `Binding.Transform` – the embedded
/// source table + the declarative pipeline travel with the node, and the
/// renderer evaluates them client-side (Chart → rows → lowered Drawing → inline
/// SVG).
let private chartNode
  (kind: ChartKind)
  (composed: bool)
  (normalized: bool)
  (exportable: bool)
  (yFields: string list)
  (variance: bool)
  (rows: Row list)
  : Node<Msg> =
  let source =
    Binding.Transform(
      TransformSource.Data(DataSource.Embedded(sourceTable rows)),
      buildPipeline variance composed,
      None
    )

  if composed then
    Fuaran.chart
      "sales-chart"
      { Defaults.chart<Msg> with
          Kind = ChartKind.Bar
          Source = source
          XField = "quarter"
          YFields = []
          FactField = Some "fact_id"
          Exportable = exportable
          YTitle = Some(TextSource.Literal "Revenue ($k)")
          Y2Title = Some(TextSource.Literal "Margin vs target")
          Y2Format = Some(Format.Percent(Some 1))
          Series =
            Some
              [ seriesSpec
                  "revenue"
                  "Revenue (actual)"
                  ChartSeriesKind.Bar
                  ChartSeriesRole.Actual
                  ChartSeriesAxis.Primary
                seriesSpec
                  "target"
                  "Target (comparison)"
                  ChartSeriesKind.Bar
                  ChartSeriesRole.Comparison
                  ChartSeriesAxis.Primary
                seriesSpec
                  "outlook"
                  "Outlook (+8% forecast)"
                  ChartSeriesKind.Bar
                  ChartSeriesRole.Forecast
                  ChartSeriesAxis.Primary
                seriesSpec
                  "margin_pct"
                  "Margin % (right axis)"
                  ChartSeriesKind.Line
                  ChartSeriesRole.Actual
                  ChartSeriesAxis.Secondary ]
          Title = Some(TextSource.Literal(titleFor true false yFields)) }
  else
    let canNormalize = normalized && (kind = ChartKind.Bar || kind = ChartKind.Area)

    Fuaran.chart
      "sales-chart"
      { Defaults.chart<Msg> with
          Kind = kind
          Source = source
          XField = "quarter"
          YFields = yFields
          FactField = Some "fact_id"
          Stacked = canNormalize
          Normalized = canNormalize
          Exportable = exportable
          Title = Some(TextSource.Literal(titleFor false canNormalize yFields)) }

let private cellNum (v: CellValue) : float =
  match v with
  | CellValue.Numeric n -> n
  | _ -> 0.0

let private rowText (field: string) (r: Map<string, obj>) : string =
  defaultArg (Map.tryFind field r |> Option.map string) ""

let private rowFloat (field: string) (r: Map<string, obj>) : float =
  match Map.tryFind field r with
  | Some v -> unbox<float> v
  | None -> 0.0

let private sourceGrid (rows: Row list) : Node<Msg> =
  Fuaran.grid
    "sales-source"
    (fun (r: Row) ->
      Map.ofList
        [ "quarter", box r.Quarter
          "fact_id", box r.FactId
          "revenue", box r.Revenue
          "target", box r.Target ])
    { Defaults.grid<Row, Msg> with
        Source = Binding.Static(Some(Seq.ofList rows))
        RowKey = rowText "quarter"
        Editable = true
        Columns =
          [ Column.text "quarter" (rowText "quarter")
            Column.text "fact_id" (rowText "fact_id")
            Column.numeric "revenue" (rowFloat "revenue")
            |> Column.editable (fun r v -> Action.dispatch (Msg.SetCell(rowText "quarter" r, "revenue", cellNum v)))
            Column.numeric "target" (rowFloat "target")
            |> Column.editable (fun r v -> Action.dispatch (Msg.SetCell(rowText "quarter" r, "target", cellNum v))) ] }

// ─── op-stream rendering (the hash-chained provenance of the edits) ──────────

let private opKind (op: TreeOp<Msg>) : string =
  match op with
  | TreeOp.UpdateProp _ -> "UpdateProp"
  | TreeOp.ReplaceBinding _ -> "ReplaceBinding"
  | TreeOp.EditNode _ -> "EditNode"
  | TreeOp.UpdateStyle _ -> "UpdateStyle"
  | TreeOp.PatchStyle _ -> "PatchStyle"
  | TreeOp.UpdateState _ -> "UpdateState"
  | TreeOp.UpdateAccessibility _ -> "UpdateAccessibility"
  | TreeOp.UpdateTooltip _ -> "UpdateTooltip"
  | TreeOp.InsertChild _ -> "InsertChild"
  | TreeOp.RemoveNode _ -> "RemoveNode"
  | TreeOp.MoveNode _ -> "MoveNode"
  | TreeOp.ReorderChildren _ -> "ReorderChildren"
  | TreeOp.ReplaceRoot _ -> "ReplaceRoot"
  | TreeOp.Batch _ -> "Batch"

let private shortHash (h: string) : string =
  if h.Length > 12 then h.Substring(0, 12) + "…" else h

type private ChainEntry =
  { Seq: int
    Summary: string
    Hash: string
    Prev: string }

// ─── The page ────────────────────────────────────────────────────────────────

type private Plotted =
  { Kind: ChartKind
    Composed: bool
    Normalized: bool
    Exportable: bool
    YFields: string list
    Variance: bool
    Rows: Row list }

type private Model =
  { Rows: Row list
    Kind: ChartKind
    Composed: bool
    Normalized: bool
    Exportable: bool
    ShowRevenue: bool
    ShowTarget: bool
    ShowVariance: bool
    Chain: ChainEntry list
    Plotted: Plotted option }

let private yFieldsOf (model: Model) : string list =
  [ if model.ShowRevenue then
      "revenue"
    if model.ShowTarget then
      "target"
    if model.ShowVariance then
      "variance" ]

let private treeOf (p: Plotted) : Node<Msg> =
  chartNode p.Kind p.Composed p.Normalized p.Exportable p.YFields p.Variance p.Rows

let private plottedOf (model: Model) : Plotted option =
  if model.Composed then
    Some
      { Kind = ChartKind.Bar
        Composed = true
        Normalized = false
        Exportable = model.Exportable
        YFields = []
        Variance = model.ShowVariance
        Rows = model.Rows }
  else
    match yFieldsOf model with
    | [] -> None
    | fields ->
      Some
        { Kind = model.Kind
          Composed = false
          Normalized = model.Normalized
          Exportable = model.Exportable
          YFields = fields
          Variance = model.ShowVariance
          Rows = model.Rows }

let private notarise (model: Model) : Model =
  match plottedOf model with
  | None -> model
  | Some next ->
    let chain =
      match model.Plotted with
      | None -> model.Chain
      | Some prev ->
        let ops =
          Diff.diffBatched (treeOf prev) (treeOf next)
          |> List.collect (fun op ->
            match op with
            | TreeOp.Batch xs -> xs
            | _ -> [ op ])

        if List.isEmpty ops then
          model.Chain
        else
          let prevHash, nextSeq =
            match List.tryLast model.Chain with
            | Some e -> e.Hash, e.Seq + 1
            | None -> "", 1

          let batchOp =
            match ops with
            | [ single ] -> single
            | many -> TreeOp.Batch many

          let kinds = ops |> List.map opKind |> List.distinct |> String.concat ", "

          let h =
            HashChain.computeHash
              prevHash
              batchOp
              nextSeq
              Fuaran.Live.Interop.chainTimestamp
              (Actor.Human "you")
              None
              OpResultEnvelope.Success

          model.Chain
          @ [ { Seq = nextSeq
                Summary = sprintf "%d typed op(s) → sales-chart · %s" (List.length ops) kinds
                Hash = h
                Prev = prevHash } ]

    { model with
        Chain = chain
        Plotted = Some next }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  let model =
    { Rows = initialRows
      Kind = ChartKind.Bar
      Composed = false
      Normalized = false
      Exportable = true
      ShowRevenue = true
      ShowTarget = true
      ShowVariance = false
      Chain = []
      Plotted = None }

  { model with Plotted = plottedOf model }, []

let private setCell (q: string) (col: string) (v: float) (r: Row) : Row =
  if r.Quarter = q then
    match col with
    | "revenue" -> { r with Revenue = v }
    | "target" -> { r with Target = v }
    | _ -> r
  else
    r

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  let next =
    match msg with
    | Msg.SetCell(q, col, v) ->
      { model with
          Rows = model.Rows |> List.map (setCell q col v) }
    | Msg.SetKind k ->
      { model with
          Kind = k
          Composed = false }
    | Msg.SetComposed on -> { model with Composed = on }
    | Msg.SetNormalized on ->
      { model with
          Normalized = on
          Composed = false }
    | Msg.SetExportable on -> { model with Exportable = on }
    | Msg.SetRevenue on -> { model with ShowRevenue = on }
    | Msg.SetTarget on -> { model with ShowTarget = on }
    | Msg.SetVariance on -> { model with ShowVariance = on }
    | Msg.AllSeries ->
      { model with
          Composed = false
          ShowRevenue = true
          ShowTarget = true
          ShowVariance = true }

  notarise next, []

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private column (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children = children }

let private seriesField (id: string) (label: string) (on: bool) (set: bool -> Msg) : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = FormFieldKind.toggleControl (Binding.Static(Some on), set >> Action.dispatch)
    Required = false
    Help = None
    Rule = None
    Affordance = None }

let private pageView (model: Model) : Node<Msg> =
  let yFields = yFieldsOf model
  let hasSeries = model.Composed || not (List.isEmpty yFields)

  let tree =
    chartNode model.Kind model.Composed model.Normalized model.Exportable yFields model.ShowVariance model.Rows

  let wire = CanonicalJson.encodeNode tree
  let hash = Fuaran.Core.Hash.sha256Hex wire

  let modeButton (active: bool) (id: string) (label: string) (msg: Msg) : Node<Msg> =
    let spec =
      { Defaults.button with
          Label = TextSource.Literal label
          OnClick = Action.dispatch msg }

    if active then
      Fuaran.primaryButton id spec
    else
      Fuaran.secondaryButton id spec

  let hasNegativeVariance =
    not model.Composed
    && model.Normalized
    && (model.Kind = ChartKind.Bar || model.Kind = ChartKind.Area)
    && model.ShowVariance
    && (model.Rows |> List.exists (fun r -> r.Revenue - r.Target < 0.0))

  let controls =
    column
      "ch-controls"
      [ Fuaran.box
          "ch-kinds"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
              Role = BoxRole.Group
              Children =
                [ caption "ch-kinds-label" "Chart"
                  modeButton
                    (not model.Composed && model.Kind = ChartKind.Bar)
                    "ch-kind-bar"
                    "Bar"
                    (Msg.SetKind ChartKind.Bar)
                  modeButton
                    (not model.Composed && model.Kind = ChartKind.Line)
                    "ch-kind-line"
                    "Line"
                    (Msg.SetKind ChartKind.Line)
                  modeButton
                    (not model.Composed && model.Kind = ChartKind.Area)
                    "ch-kind-area"
                    "Area"
                    (Msg.SetKind ChartKind.Area)
                  modeButton
                    model.Composed
                    "ch-kind-composed"
                    "Composed dual-axis (Series)"
                    (Msg.SetComposed(not model.Composed)) ] }
        |> Node.withExtraAttribute "data-ch-row" "true"
        Fuaran.form
          "ch-series"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Plot every series"
              OnSubmit = Action.dispatch Msg.AllSeries
              Fields =
                [ seriesField "ch-series-revenue" "revenue (actual)" model.ShowRevenue Msg.SetRevenue
                  seriesField "ch-series-target" "target (comparison)" model.ShowTarget Msg.SetTarget
                  seriesField
                    "ch-series-variance"
                    "variance (derived: revenue − target)"
                    model.ShowVariance
                    Msg.SetVariance
                  seriesField
                    "ch-series-normalized"
                    "100% normalized share stack (Bar / Area)"
                    model.Normalized
                    Msg.SetNormalized
                  seriesField "ch-series-exportable" "CSV / SVG export menu" model.Exportable Msg.SetExportable ] } ]

  let refusalHint =
    if hasNegativeVariance then
      [ Fuaran.callout
          "ch-neg-shares-note"
          { Defaults.callout with
              Heading = Some(TextSource.Literal "Honest refusal: 100%-share stacks refuse negative values")
              Body =
                TextSource.Literal
                  "With variance plotted and Q3 revenue below target (90 − 130 = −40), Normalized = true triggers ChartRefusal.NegativeShares on the SVG surface rather than fabricating percentages. Edit Q3 revenue to 130 or higher in the DataGrid on the left to watch the refusal clear live." }
        |> Node.withTone ToneVariant.Warning ]
    else
      []

  let chartStage =
    Fuaran.box
      "ch-stage"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
          Children =
            ([ if hasSeries then
                 tree
               else
                 caption "ch-stage-empty" "Select at least one series to plot." ]
             @ refusalHint) }
    |> Node.withExtraAttribute "data-ch-stage" "true"

  let split =
    Fuaran.gridLayoutTemplated
      "ch-split"
      "repeat(auto-fit, minmax(min(100%, 18rem), 1fr))"
      { Defaults.gridLayout with
          Children =
            [ column
                "ch-data-pane"
                [ caption "ch-data-tag" "The DataFrame – edit any number"
                  sourceGrid model.Rows |> Node.withExtraAttribute "data-ch-source" "true" ]
              column
                "ch-render-pane"
                [ caption "ch-render-tag" "The chart (computed from the wire, no charting lib)"
                  controls
                  chartStage ] ] }

  let notarised =
    column
      "ch-notarise"
      [ Fuaran.factSpec
          "ch-hash"
          { Defaults.fact with
              Label = TextSource.Literal "Content hash (SHA-256 of the wire)"
              Value = TextSource.Literal(if hasSeries then shortHash hash else "–") }
        caption
          "ch-notarise-note"
          "The wire carries the source table, its FactField provenance ids, its transform pipeline, and any composed ChartSpec.Series roles – edit a cell or switch dual-axis composition and the hash and op-stream follow." ]
    |> Node.withSurface SurfaceRole.Sunken

  let opStream =
    [ if not (List.isEmpty model.Chain) then
        Exhibit.panelTree
          "ch-chain"
          (sprintf "Op-stream – %d hash-chained edit(s)" (List.length model.Chain))
          "Each entry links to the previous by hash, so a corrupted or altered entry breaks the chain instead of replaying quietly:"
          [ Exhibit.pointsTree
              "ch-chain-list"
              [ for e in List.rev model.Chain ->
                  sprintf
                    "#%d  %s  %s → %s"
                    e.Seq
                    e.Summary
                    (if e.Prev = "" then "∅" else shortHash e.Prev)
                    (shortHash e.Hash) ] ] ]

  Exhibit.frameTree
    "ch"
    "Chart-as-data"
    (Exhibit.ledeTree
      "px-lede-ch"
      "A figure is usually a PNG – an opaque pixel dump. Here an editable dataframe is authored as a Fuaran chart whose data-binding is a transform pipeline on the wire, computed live in the browser and rendered as inline SVG with no charting library. Switch into composed dual-axis Series mode (Actual, Comparison, and Forecast bars beside a Secondary-axis margin-% line) or 100%-share stacks, edit any cell, and watch the figure, its SHA-256 hash, and its op-stream follow.")
    ([ split; notarised ]
     @ opStream
     @ [ Exhibit.wireDrawerTree
           "ch-wire"
           "The chart's wire JSON – the data, its transform pipeline, composed Series roles, and the figure are one value; paste it into any Fuaran host"
           wire ])
    (Exhibit.honestyMarkdownTree
      "px-honesty-ch"
      "A live dataframe that is data"
      [ "The source table is an editable, first-party Fuaran data grid – edit any revenue or target cell and it dispatches a typed action. Each row also carries a `fact_id` column wired to `ChartSpec.FactField` so every mark knows the fact it draws."
        "The chart binds its data with a declarative transform pipeline that rides the wire. In Composed Dual-Axis mode (`ChartSpec.Series`), the pipeline derives `outlook` (`Forecast` role) and `margin_pct` (`Secondary` axis with `Format.Percent`), combining bars and a right-axis line in one declarative spec. In Normalized 100%-share mode, plotting negative `variance` triggers `ChartRefusal.NegativeShares` honestly rather than fabricating shares."
        "Every edit is folded into a hash-chained op-stream via `TreeOpDiff`: each entry links to the previous by hash, so a corrupted or altered entry breaks the chain. The chain is an unkeyed digest (corruption detection rather than signed tamper evidence). The figure is notarised, diffable, and portable across the .NET, TypeScript, and Python hosts."
        "Author it from a notebook: the same shape a [pandas DataFrame](#/demo/pandas) emits – a table becomes a live, computed chart-as-data, not a rasterised PNG." ])

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun model -> TreeView.ofTree (pageView model))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
