module Fuaran.Showcase.LinkedBrushing

// ============================================================================
//  Linked Brushing — click a bar, and every other view filters (Phase 1887).
//
//  The claim is that cross-filtering is DECLARED, not coded. Four views read one
//  inline table. Each view's data is a `Binding.Transform`: the table, a
//  pipeline, and named params. A `Filter` step compares a column against a
//  param, and the param reads `Binding.Selection` off the other chart, so a
//  click publishes a row and every reader re-derives. Nothing on this page
//  handles the click: the renderer's point-selection default publishes the
//  clicked row under the chart's own node id (Phase 933), and an UNBOUND param
//  prunes its filter step, so "nothing selected" means "every row".
//
//  The page code builds the tree once and renders it. Its only behaviour of its
//  own is the two "clear" buttons, which remove a published selection — the one
//  act the vocabulary leaves to the host — and the chips, which read the same
//  selection store back through a declared resource (Phase 3186).
//
//  Data is deterministic and inline: four regions, three products, four
//  quarters, forty-eight rows computed from three small factor tables. Nothing
//  is fetched.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── the inline table ────────────────────────────────────────────────────────

let private regions = [ "North", 120; "South", 95; "East", 140; "West", 80 ]
let private products = [ "Tea", 100; "Coffee", 160; "Cocoa", 70 ]
let private quarters = [ "Q1", 80; "Q2", 100; "Q3", 110; "Q4", 140 ]

/// One row per region x product x quarter. Units are the region's scale times
/// two percentages (product and season), in integer arithmetic so every host
/// and every reader gets the same number; revenue is units at a per-product
/// price.
let private facts: (string * string * string * int * float) list =
  [ for region, scale in regions do
      for product, mult in products do
        for quarter, season in quarters do
          let units = scale * mult * season / 10000

          let price =
            if product = "Coffee" then 4.0
            elif product = "Tea" then 3.0
            else 5.0

          region, product, quarter, units, float units * price ]

/// The inline table every view reads, as a real columnar `Fuaran.Core.Table`.
let table: Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "region" StringType
        Field.create "product" StringType
        Field.create "quarter" StringType
        Field.create "units" IntType
        Field.create "revenue" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "region" [ for r, _, _, _, _ in facts -> r ]
        col Fuaran.Core.Column.ofStrs "product" [ for _, p, _, _, _ in facts -> p ]
        col Fuaran.Core.Column.ofStrs "quarter" [ for _, _, q, _, _ in facts -> q ]
        col Fuaran.Core.Column.ofInts "units" [ for _, _, _, u, _ in facts -> u ]
        col Fuaran.Core.Column.ofFloats "revenue" [ for _, _, _, _, v in facts -> v ] ] }

// ─── the declarations ────────────────────────────────────────────────────────

/// The two charts whose clicks publish a selection.
[<Literal>]
let RegionChartId = "lb-by-region"

[<Literal>]
let ProductChartId = "lb-by-product"

/// A filter step keyed on a param: `column = param`. Unbound, the renderer
/// prunes it, which is what makes "nothing selected" show every row.
let private matches (column: string) : Transform =
  Filter(Binary(Eq, Col column, Param column))

/// The param that reads one field of the row a chart published.
let private selected (chartId: string) (field: string) : TransformParam =
  { Name = field
    From = (binding.selectionField chartId field None: Binding<JVal>)
    Field = None }

let private totalsBy (keys: string list) : Transform =
  GroupBy(
    keys,
    [ { Name = "revenue"
        Fn = AggFn.Sum
        Of = "revenue"
        Weight = None }
      { Name = "units"
        Fn = AggFn.Sum
        Of = "units"
        Weight = None } ]
  )

/// The source every view declares: the inline table, its pipeline, its params.
let private view (pipeline: Transform list) (parameters: TransformParam list) : Binding<Row seq> =
  Binding.Transform(TransformSource.Data(DataSource.Embedded table), pipeline, Some parameters)

let private title (text: string) = Some(TextSource.Literal text)

/// Revenue by region — filtered by the PRODUCT the other chart published.
let regionChart: Node<obj> =
  Fuaran.chart
    RegionChartId
    { Defaults.chart<obj> with
        Kind = ChartKind.Bar
        Source =
          view
            [ matches "product"; totalsBy [ "region" ]; Sort [ Slot.Lit "region", Asc ] ]
            [ selected ProductChartId "product" ]
        XField = "region"
        YFields = [ "revenue" ]
        Title = title "Revenue by region" }

/// Revenue by product — filtered by the REGION the other chart published.
let productChart: Node<obj> =
  Fuaran.chart
    ProductChartId
    { Defaults.chart<obj> with
        Kind = ChartKind.Bar
        Source =
          view
            [ matches "region"; totalsBy [ "product" ]; Sort [ Slot.Lit "product", Asc ] ]
            [ selected RegionChartId "region" ]
        XField = "product"
        YFields = [ "revenue" ]
        Title = title "Revenue by product" }

/// Revenue by quarter — filtered by BOTH selections.
let quarterChart: Node<obj> =
  Fuaran.chart
    "lb-by-quarter"
    { Defaults.chart<obj> with
        Kind = ChartKind.Line
        Source =
          view
            [ matches "region"
              matches "product"
              totalsBy [ "quarter" ]
              Sort [ Slot.Lit "quarter", Asc ] ]
            [ selected RegionChartId "region"; selected ProductChartId "product" ]
        XField = "quarter"
        YFields = [ "revenue" ]
        Title = title "Revenue by quarter" }

/// A grid column read by FIELD — a declaration that survives the wire, where a
/// closure accessor would not.
let private fieldColumn (label: string) (field: string) (kind: CellKindErased<obj>) (format: CellFormat) =
  { Defaults.columnErased<obj> with
      Label = label
      Field = Some field
      Kind = kind
      Format = format }

/// The detail grid — region x product totals, filtered by BOTH selections. It is
/// built through the typed facade and then given field-read columns, so every
/// column is a name on the wire rather than a function in this page.
let detailGrid: Node<obj> =
  let node =
    Fuaran.grid
      "lb-detail"
      id
      { Defaults.grid<Row, obj> with
          Source =
            view
              [ matches "region"
                matches "product"
                totalsBy [ "region"; "product" ]
                Sort [ Slot.Lit "region", Asc; Slot.Lit "product", Asc ] ]
              [ selected RegionChartId "region"; selected ProductChartId "product" ] }

  match node.Kind with
  | NodeKind.DataGrid g ->
    { node with
        Kind =
          NodeKind.DataGrid
            { g with
                RowKey = None
                Columns =
                  [ fieldColumn "Region" "region" CellKindErased.Text CellFormat.None
                    fieldColumn "Product" "product" CellKindErased.Text CellFormat.None
                    fieldColumn "Units" "units" CellKindErased.Numeric (CellFormat.Number(Some 0, None))
                    fieldColumn "Revenue" "revenue" CellKindErased.Numeric (CellFormat.Number(Some 0, None)) ] } }
  | _ -> node

/// The whole dashboard, one tree: what the wire drawer shows and the renderer draws.
let dashboard: Node<obj> =
  Fuaran.gridLayoutTemplated
    "lb-dashboard"
    "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))"
    { Defaults.gridLayout<obj> with
        Children = [ regionChart; productChart; quarterChart; detailGrid ] }

let private wire: string = CJson.encodeNode dashboard

// ─── the page ────────────────────────────────────────────────────────────────

/// The rows the two charts have published, read off the selection store.
let private readRows () : Map<string, obj> =
  [ RegionChartId; ProductChartId ]
  |> List.choose (fun chartId -> SelectionStore.get chartId |> Option.map (fun row -> chartId, row))
  |> Map.ofList

/// The field a chart's published row carries, if it has published one.
let private publishedField (rows: Map<string, obj>) (chartId: string) (field: string) : string option =
  Map.tryFind chartId rows
  |> Option.bind (fun row -> Map.tryFind field (unbox<Row> row))
  |> Option.map string

type private Model =
  {
    /// Each chart's published row, by chart id. The page is drawn as a child,
    /// whose views read only the sources the page hands them, so the rows the
    /// views filter on travel in the page's own sources.
    Rows: Map<string, obj>
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Published of rows: Map<string, obj>
  | Clear of chartId: string
  | NoOp

[<RequireQualifiedAccess>]
type private BrushEffect =
  /// Remove one chart's published selection: the host act the vocabulary has no gesture for.
  | ClearSelection of chartId: string

[<RequireQualifiedAccess>]
type private BrushResource =
  /// The page's reading of the two producers the tree reads, held for the page's life.
  | Selections

let private readPublished () : Msg = Msg.Published(readRows ())

let private handle (eff: BrushEffect) : Handled<Msg> =
  match eff with
  | BrushEffect.ClearSelection chartId ->
    { Invocation =
        { Kind = "linked-brushing/clear"
          Args = Some chartId
          Destination = Local }
      Perform = fun _ -> Signal(fun () -> SelectionStore.clear chartId) }

let private startResource (_key: ResourceKey) (res: BrushResource) : Started<Msg> =
  match res with
  | BrushResource.Selections ->
    { Invocation =
        { Kind = "linked-brushing/selections"
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          emit "published" (readPublished ())

          let unsubscribe =
            SelectionStore.subscribeKeys (Set.ofList [ RegionChartId; ProductChartId ]) (fun () ->
              emit "published" (readPublished ()))

          { new System.IDisposable with
              member _.Dispose() = unsubscribe () } }

let private init (_flags: string) : Model * Step<Msg, BrushEffect> list = { Rows = Map.empty }, []

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, BrushEffect> list =
  match msg with
  | Msg.Published rows -> { Rows = rows }, []
  | Msg.Clear chartId -> model, [ Do(BrushEffect.ClearSelection chartId) ]
  | Msg.NoOp -> model, []

let private resources (_model: Model) : Map<ResourceKey, BrushResource> =
  Map.ofList [ ResourceKey [ "selections" ], BrushResource.Selections ]

let private chip (id: string) (label: string) (value: string option) (chartId: string) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.factSpec
              (id + "-fact")
              { Defaults.fact with
                  Label = TextSource.Literal label
                  Value = TextSource.Literal(defaultArg value "every row") }
            Fuaran.secondaryButton
              (id + "-clear")
              { Defaults.button with
                  Label = TextSource.Literal "Clear"
                  Disabled =
                    (if value.IsSome then
                       None
                     else
                       Some(Binding.Static(Some true)))
                  OnClick = Action.dispatch (Msg.Clear chartId) } ] }
  |> Node.withExtraAttribute "data-lb-chip" (if value.IsSome then "set" else "none")

let private pageView (model: Model) : TreeView<Msg> =
  let brushPanel =
    Exhibit.panelTree
      "lb-brush-panel"
      "Click a bar"
      "Click a region bar or a product bar. Each chart filters the other, and the quarter line and the detail grid follow both. Click another bar to move the selection; clear it to see every row again."
      [ Fuaran.box
          "lb-chips"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
              Role = BoxRole.Group
              Children =
                [ chip "lb-chip-region" "Region" (publishedField model.Rows RegionChartId "region") RegionChartId
                  chip "lb-chip-product" "Product" (publishedField model.Rows ProductChartId "product") ProductChartId ] }
        Fuaran.box
          "lb-stage"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
              Children = [ Node.mapMsg (fun (_: obj) -> Msg.NoOp) dashboard ] }
        |> Node.withExtraAttribute "data-lb-stage" "true" ]

  let declaredPanel =
    Exhibit.panelTree
      "lb-declared-panel"
      "Where the wiring lives"
      "Open the wire. Each view's source is a Transform: the table, a pipeline, and params. A params entry reads a Selection on the other chart's node id, and a filter step compares a column with that param. That is the whole coordination."
      [ Exhibit.pointsTree
          "lb-points"
          [ "A chart with no click handler of its own publishes the row you clicked under its own node id. That is the renderer's default, so a decoded chart from any emitter does it too."
            "A param that nothing has published to is unbound, and the renderer drops the filter step that reads it. So 'nothing selected' is not a special case anyone wrote: it is every row."
            "Each chart reads only the OTHER chart's selection, which is why clicking a region narrows the products without collapsing the region chart to one bar." ]
        Exhibit.wireDrawerTree "lb-wire" "The dashboard's wire: four views, one table, two selections" wire ]

  Exhibit.shellTree
    "linked-brushing"
    "Linked Brushing"
    "Click a bar and every view filters. No view is told about another: each declares a filter on what the other chart publishes, and the renderer does the rest."
    [ brushPanel; declaredPanel ]
    [ Exhibit.Claim.Verified
        "Every number is computed in your browser by the shipped dataframe evaluator, from the forty-eight inline rows in the wire. Nothing is fetched and nothing is pre-aggregated."
      Exhibit.Claim.Verified
        "The page attaches no click handler to any chart. The selection you see in the chips is read back from the same store the views read."
      Exhibit.Claim.Limit
        "Clearing a selection is a host act: the vocabulary publishes a click but has no 'unselect' gesture, so the two Clear buttons are this page's own code."
      Exhibit.Claim.Limit
        "This is point selection, not a dragged range. A brushed range is not in the vocabulary yet, and the page does not imitate one." ]
  |> TreeView.create
    { BindingSources.empty with
        Selections =
          model.Rows
          |> Map.toSeq
          |> Seq.map (fun (chartId, row) -> NodeId chartId, row)
          |> Map.ofSeq }

let private componentSpec: Component<string, Model, Msg, BrushEffect, BrushResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = resources
    View = pageView }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase handle startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
