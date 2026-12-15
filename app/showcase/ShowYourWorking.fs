module Fuaran.Showcase.ShowYourWorking

// ============================================================================
//  Show Your Working — click a number and step through how it was computed
//  (Phase 2756).
//
//  The claim: a number on a Fuaran page can account for itself, because the
//  computation travelled with the view. Every figure on this dashboard is a
//  `Metric` whose value is a `Binding.Transform`: the twelve orders below,
//  embedded in the tree, and a pipeline of dataframe steps over them, both on
//  the wire. Nothing is fetched and nothing is queried; there is no other place
//  the number could have come from.
//
//  The stepped view is the language tier's derivation trace (`Derivation.trace`,
//  through the resolver's own sources: `BindingResolver.derivationTrace`). It
//  lists every step the binding carries by its wire name, the columns the static
//  schema walk derives after it, and the table after it, evaluated by the same
//  reference evaluator the renderer runs. The trace evaluates each step's PREFIX
//  of the pipeline, so its last table is the binding's value by construction;
//  test/showYourWorking.test.ts holds it to the number the renderer resolves for
//  the slot, figure by figure.
//
//  The headline figures are rendered by the shipped renderer with its own
//  derivation disclosure switched on (`RenderPolicy.DerivationTrace`), so the
//  "How this was computed" under each one is the renderer's, not this page's.
//  The shell lays that policy over this page while it is the route
//  (`Registry.pageDerivationTrace`).
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── the data ────────────────────────────────────────────────────────────────

/// Twelve orders: an id, a region, a product, the units ordered and the unit
/// price. Deterministic and inline; every figure on the page reads this table
/// and nothing else.
let orderRows: (string * string * string * int * float) list =
  [ "A-101", "North", "Tea", 24, 3.5
    "A-102", "North", "Coffee", 12, 4.25
    "A-103", "North", "Cocoa", 6, 5.0
    "A-104", "South", "Tea", 18, 3.5
    "A-105", "South", "Coffee", 30, 4.25
    "A-106", "South", "Cocoa", 9, 5.0
    "A-107", "East", "Tea", 40, 3.5
    "A-108", "East", "Coffee", 22, 4.25
    "A-109", "East", "Cocoa", 15, 5.0
    "A-110", "West", "Tea", 8, 3.5
    "A-111", "West", "Coffee", 16, 4.25
    "A-112", "West", "Cocoa", 20, 5.0 ]

let orders: Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "order" StringType
        Field.create "region" StringType
        Field.create "product" StringType
        Field.create "units" IntType
        Field.create "price" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "order" [ for o, _, _, _, _ in orderRows -> o ]
        col Fuaran.Core.Column.ofStrs "region" [ for _, r, _, _, _ in orderRows -> r ]
        col Fuaran.Core.Column.ofStrs "product" [ for _, _, p, _, _ in orderRows -> p ]
        col Fuaran.Core.Column.ofInts "units" [ for _, _, _, u, _ in orderRows -> u ]
        col Fuaran.Core.Column.ofFloats "price" [ for _, _, _, _, p in orderRows -> p ] ] }

/// The regions, in the order the breakdown draws them.
let regions: string list = [ "North"; "South"; "East"; "West" ]

/// The units an order of at least this many counts as large.
let largeOrderUnits: int = 20

// ─── the pipelines ───────────────────────────────────────────────────────────

let private revenueStep: Transform =
  Derive("revenue", Binary(Mul, Cast(FloatType, Col "units"), Col "price"))

let private inRegion (region: string) : Transform =
  Filter(Binary(Eq, Col "region", Lit(Cell.Str region)))

let private total (name: string) (fn: AggFn) (column: string) : Transform =
  GroupBy(
    [],
    [ { Name = name
        Fn = fn
        Of = column
        Weight = None } ]
  )

let private gbp: CellFormat = CellFormat.Currency("GBP", Some 2, None)
let private whole: CellFormat = CellFormat.Number(Some 0, None)

/// One number on the page: where it sits, what it is called, how it is
/// formatted, and the pipeline that computes it from the orders.
type Figure =
  {
    Id: string
    Label: string
    /// `headline` for the four figures across the top, `cell` for the breakdown.
    Group: string
    Format: CellFormat
    Pipeline: Transform list
  }

let private headline (id: string) (label: string) (format: CellFormat) (pipeline: Transform list) : Figure =
  { Id = id
    Label = label
    Group = "headline"
    Format = format
    Pipeline = pipeline }

let private cell (region: string) (measure: string) : Figure =
  let pipeline, format =
    match measure with
    | "units" -> [ inRegion region; total "units" AggFn.Sum "units" ], whole
    | _ -> [ revenueStep; inRegion region; total "revenue" AggFn.Sum "revenue" ], gbp

  { Id = region.ToLowerInvariant() + "-" + measure
    Label = region + " " + measure
    Group = "cell"
    Format = format
    Pipeline = pipeline }

/// Every number on the page, headline figures first, then the breakdown by row.
let figures: Figure list =
  [ headline "revenue" "Revenue" gbp [ revenueStep; total "revenue" AggFn.Sum "revenue" ]
    headline
      "large-orders"
      (sprintf "Orders of %d units or more" largeOrderUnits)
      whole
      [ Filter(Binary(Ge, Col "units", Lit(Cell.Int largeOrderUnits)))
        total "orders" AggFn.Count "order" ]
    headline "average-order" "Average order value" gbp [ revenueStep; total "average" AggFn.Mean "revenue" ]
    headline
      "best-region"
      "Best region's revenue"
      gbp
      [ revenueStep
        GroupBy(
          [ "region" ],
          [ { Name = "revenue"
              Fn = AggFn.Sum
              Of = "revenue"
              Weight = None } ]
        )
        Sort [ Slot.Lit "revenue", Desc ]
        Limit(Slot.Lit 1, Slot.Lit 0)
        Project [ "revenue", "revenue" ] ]
    for region in regions do
      cell region "units"
      cell region "revenue" ]

let figureById (id: string) : Figure option =
  figures |> List.tryFind (fun f -> f.Id = id)

/// The figure's value binding: the orders embedded in the tree, and its pipeline.
let binding (figure: Figure) : Binding<float> =
  Binding.Transform(TransformSource.Data(DataSource.Embedded orders), figure.Pipeline, None)

/// The figure as the node the page renders: a `Metric` over its binding.
let node (figure: Figure) : Node<obj> =
  Fuaran.metric
    ("syw-" + figure.Id)
    { Defaults.metric with
        Label = TextSource.Literal figure.Label
        Value = binding figure
        Format = figure.Format }

// ─── what the page reads from the tier ───────────────────────────────────────

/// The value the renderer resolves for the figure's slot: the number on screen.
let screenValue (figure: Figure) : Result<float, string> =
  match BindingResolver.resolveScalarFloat BindingResolver.empty (binding figure) with
  | BindingResolver.Resolved v -> Ok v
  | BindingResolver.Errored m -> Error m
  | BindingResolver.NotResolved -> Error "the value did not resolve"
  | BindingResolver.I18nUnresolved key -> Error("an unresolved message key: " + key)

/// The number as the page shows it, through the renderer's own number format.
let screenText (figure: Figure) : string =
  match screenValue figure with
  | Ok v -> Formatting.formatNumber figure.Format v
  | Error m -> m

/// How many rows of each table the stepped view and the disclosure show.
let rowLimit: int = Exhibit.derivationRowLimit

/// How the figure was computed: the trace, with the table after every step.
let trace (figure: Figure) : Result<Derivation.DerivationTrace, Derivation.DerivationRefusal> =
  BindingResolver.derivationTrace (Some rowLimit) BindingResolver.empty (binding figure)

/// The trace's canonical text (the tier's WIRE_FORMAT §35 form).
let traceWire (figure: Figure) : string =
  match trace figure with
  | Ok t -> Derivation.encode t
  | Error refusal -> Derivation.DerivationRefusal.describe refusal

/// The orders as the canonical bytes they are embedded as.
let ordersWire: string =
  Canonical.write Rendering.CrossHost (ColumnCodec.encodeJson (DataSource.Embedded orders))

// ─── the empty state ─────────────────────────────────────────────────────────

let private headlineCount =
  figures |> List.filter (fun f -> f.Group = "headline") |> List.length

let private cellCount =
  figures |> List.filter (fun f -> f.Group = "cell") |> List.length

/// What the derivation panel says before the first click.
let emptyStateHeading: string = "Pick any number above"

let emptyStateBody: string =
  sprintf
    "Nothing is selected yet. Each of the %d headline figures and the %d cells of the breakdown is a pipeline over the %d orders on the right. Choose one and this panel walks its steps in order: what each step is called on the wire, the columns it leaves, and the table after it, down to the one cell that is the number you clicked."
    headlineCount
    cellCount
    (List.length orderRows)

let emptyWireNote: string =
  "Before you choose a number, this panel shows the only data the page holds: the twelve orders, as the canonical bytes every pipeline reads. Choose a number and it shows that figure's whole node, data and pipeline together."

// ─── drawing a stage ─────────────────────────────────────────────────────────

type private Model = { Selected: string option; Stage: int }

[<RequireQualifiedAccess>]
type private Msg =
  | Choose of id: string
  | Stage of index: int
  | NoOp

let private init (_flags: string) : Model * Fuaran.MVU.Step<Msg, NoEffect> list = { Selected = None; Stage = 0 }, []

let private update (msg: Msg) (model: Model) : Model * Fuaran.MVU.Step<Msg, NoEffect> list =
  match msg with
  | Msg.Choose id -> { Selected = Some id; Stage = 0 }, []
  | Msg.Stage index -> { model with Stage = index }, []
  | Msg.NoOp -> model, []

let private cellText (c: Cell) : string =
  match BindingResolver.cellToText c with
  | Ok text -> text
  | Error _ -> ""

let private subhead (id: string) (text: string) : Node<Msg> =
  Fuaran.heading
    id
    { Defaults.heading with
        Level = 5
        Text = TextSource.Literal text }

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private schemaColumns (schema: SchemaKnowledge) : Node<Msg> =
  Fuaran.table
    "syw-columns"
    { Defaults.table<Msg> with
        Headers = [ "column"; "type" ] |> List.map TextSource.Literal
        Rows =
          [ for c in SchemaWalk.columns schema ->
              [ TextSource.Literal c.Name
                TextSource.Literal(c.Type |> Option.map ColumnType.tag |> Option.defaultValue "") ] ] }

let private stageTable (table: Derivation.StageTable) : Node<Msg> list =
  let names = Table.columnNames table.Rows
  let columns = names |> List.choose (fun n -> Table.tryColumn n table.Rows)
  let shown = Table.rowCount table.Rows

  [ caption
      "syw-rowcount"
      (if shown < table.RowCount then
         sprintf "%d rows; the first %d shown" table.RowCount shown
       elif table.RowCount = 1 then
         "1 row"
       else
         sprintf "%d rows" table.RowCount)
    Fuaran.table
      "syw-table"
      { Defaults.table<Msg> with
          Headers = names |> List.map TextSource.Literal
          Rows =
            [ for i in 0 .. shown - 1 ->
                [ for col in columns -> TextSource.Literal(cellText (Fuaran.Core.Column.cell i col)) ] ] } ]

let private stageBody (stage: Derivation.DerivationStage) : Node<Msg> list =
  [ subhead "syw-columns-head" "Columns after it"
    schemaColumns stage.Schema
    subhead "syw-table-head" "The table after it"
    match stage.Table with
    | Some(Ok table) -> yield! stageTable table
    | Some(Error refusal) -> Fuaran.text "syw-stage-refusal" refusal |> Node.withTone ToneVariant.Critical
    | None -> () ]

/// One entry of the step list: index 0 is the input, index `i` the `i`th step.
let private stageName (t: Derivation.DerivationTrace) (index: int) : string =
  if index = 0 then
    "input"
  else
    let step = t.Steps[index - 1]

    match step.Status with
    | Derivation.StepStatus.Applied -> step.Verb
    | Derivation.StepStatus.Pruned _ -> step.Verb + " (not run)"

// ─── the page ────────────────────────────────────────────────────────────────

let private chooser (selected: string option) (id: string) (figure: Figure) (label: string) : Node<Msg> =
  let spec =
    { Defaults.button with
        Label = TextSource.Literal label
        OnClick = Action.dispatch (Msg.Choose figure.Id) }

  if selected = Some figure.Id then
    Fuaran.primaryButton id spec
  else
    Fuaran.secondaryButton id spec
    |> Node.withAccessibility (
      Some
        { Defaults.Accessibility.empty with
            Label = Some(Binding.Static(Some("Show the working for " + figure.Label + ": " + screenText figure))) }
    )

let private navButton (id: string) (label: string) (enabled: bool) (index: int) : Node<Msg> =
  Fuaran.secondaryButton
    id
    { Defaults.button with
        Label = TextSource.Literal label
        Disabled = (if enabled then None else Some(Binding.Static(Some true)))
        OnClick = Action.dispatch (Msg.Stage index) }

let private group (id: string) (orientation: Orientation) (gap: int) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(orientation, (orientation = Orientation.Horizontal), Some gap)
        Role = BoxRole.Group
        Children = children }

let private pageView (model: Model) : Node<Msg> =
  let selected = model.Selected
  let chosen = selected |> Option.bind figureById

  let headlinePanel =
    Exhibit.panelTree
      "syw-headline-panel"
      "The dashboard"
      "Four figures over the same twelve orders. Each is a Metric whose value is a pipeline in the tree. Under each, the renderer's own disclosure lists the steps; the button above it opens the stepped view below."
      [ Fuaran.gridLayoutTemplated
          "syw-headlines"
          "repeat(auto-fit, minmax(min(100%, 14rem), 1fr))"
          { Defaults.gridLayout with
              Children =
                [ for f in figures |> List.filter (fun f -> f.Group = "headline") ->
                    group
                      ("syw-headline-" + f.Id)
                      Orientation.Vertical
                      8
                      [ Node.mapMsg (fun (_: obj) -> Msg.NoOp) (node f)
                        chooser selected ("syw-choose-" + f.Id) f "Show the working" ]
                    |> Node.withExtraAttribute "data-syw-headline" f.Id ] } ]

  let breakdownPanel =
    let cellFor region measure =
      figures
      |> List.tryFind (fun f -> f.Id = (region: string).ToLowerInvariant() + "-" + measure)

    let header (id: string) (text: string) : Node<Msg> =
      Fuaran.text id text |> Node.withRole StyleRole.Caption

    Exhibit.panelTree
      "syw-breakdown-panel"
      "By region"
      "Every cell is its own figure: the same orders, filtered to one region and totalled. Click a cell to see its working."
      [ Fuaran.gridLayoutTemplated
          "syw-breakdown"
          "minmax(5rem, auto) minmax(0, 1fr) minmax(0, 1fr)"
          { Defaults.gridLayout with
              Children =
                [ header "syw-breakdown-region" "Region"
                  header "syw-breakdown-units" "Units"
                  header "syw-breakdown-revenue" "Revenue"
                  for region in regions do
                    Fuaran.text ("syw-row-" + region.ToLowerInvariant()) region

                    for measure in [ "units"; "revenue" ] do
                      match cellFor region measure with
                      | Some f -> chooser selected ("syw-cell-" + f.Id) f (screenText f)
                      | None -> () ] } ]

  let derivationPanel =
    match chosen with
    | None ->
      Exhibit.panelTree
        "syw-derivation-panel"
        "How it was computed"
        ""
        [ Fuaran.callout
            "syw-empty"
            { Defaults.callout with
                Heading = Some(TextSource.Literal emptyStateHeading)
                Body = TextSource.Literal emptyStateBody }
          |> Node.withTone ToneVariant.Info ]
    | Some figure ->
      match trace figure with
      | Error refusal ->
        Exhibit.panelTree
          "syw-derivation-panel"
          ("How " + figure.Label + " was computed")
          ""
          [ Fuaran.text "syw-refusal" (Derivation.DerivationRefusal.describe refusal)
            |> Node.withTone ToneVariant.Critical ]
      | Ok t ->
        let last = List.length t.Steps
        let at = min model.Stage last
        let current = if at = 0 then t.Input else t.Steps[at - 1].Output

        let stageTitle =
          Fuaran.heading
            "syw-stage-title"
            { Defaults.heading with
                Level = 4
                Text =
                  TextSource.Literal(
                    if at = 0 then
                      "The input: the orders as embedded"
                    else
                      sprintf "Step %d of %d: %s" at last (stageName t at)
                  ) }

        let stepList =
          group
            "syw-steps"
            Orientation.Vertical
            4
            [ for i in 0..last ->
                let spec =
                  { Defaults.button with
                      Label = TextSource.Literal(sprintf "%d. %s" i (stageName t i))
                      OnClick = Action.dispatch (Msg.Stage i) }

                if i = at then
                  Fuaran.primaryButton (sprintf "syw-step-%d" i) spec
                else
                  Fuaran.tertiaryButton (sprintf "syw-step-%d" i) spec ]

        let stageView =
          group
            "syw-stage-view"
            Orientation.Vertical
            10
            [ stageTitle
              if at > 0 then
                Fuaran.codeBlock "syw-step-wire" "json" (Canonical.write Rendering.CrossHost t.Steps[at - 1].Wire)
              yield! stageBody current
              if at = last then
                Fuaran.text "syw-result" ("The one cell left is the number on the page: " + screenText figure)
                |> Node.withTone ToneVariant.Success
              group
                "syw-nav"
                Orientation.Horizontal
                8
                [ navButton "syw-prev" "Previous step" (at > 0) (at - 1)
                  navButton "syw-next" "Next step" (at < last) (at + 1) ] ]

        Exhibit.panelTree
          "syw-derivation-panel"
          ("How " + figure.Label + " was computed")
          (sprintf
            "%d steps over the %d orders. Step through them, or pick one from the list."
            last
            (List.length orderRows))
          [ Fuaran.gridLayoutTemplated
              "syw-derivation"
              "minmax(0, 12rem) minmax(0, 1fr)"
              { Defaults.gridLayout with
                  Children = [ stepList; stageView ] } ]

  let wirePanel =
    match chosen with
    | None ->
      Exhibit.panelTree
        "syw-wire-panel"
        "The wire it was built from"
        emptyWireNote
        [ Fuaran.codeBlock "syw-wire" "json" ordersWire ]
    | Some figure ->
      Exhibit.panelTree
        "syw-wire-panel"
        "The wire it was built from"
        (figure.Label
         + " is this node: the orders and the pipeline, in canonical bytes. There is no query anywhere else on the page.")
        [ Fuaran.codeBlock "syw-wire" "json" (CJson.encodeNode (node figure))
          Exhibit.wireDrawerTree "syw-trace-wire" "The derivation itself, as canonical bytes" (traceWire figure) ]

  Exhibit.shellTree
    "show-your-working"
    "Show Your Working"
    "Click any number on this dashboard and step through how it was computed: each step by name, the columns it leaves and the table after it. The computation travelled with the view, so the page can answer without asking anything."
    [ headlinePanel
      breakdownPanel
      Fuaran.gridLayoutTemplated
        "syw-split"
        "repeat(auto-fit, minmax(min(100%, 24rem), 1fr))"
        { Defaults.gridLayout with
            Children = [ derivationPanel; wirePanel ] } ]
    [ Exhibit.Claim.Verified
        "Every number is a Metric whose value is a pipeline over the twelve orders in its own node. The wire panel shows that node's bytes; nothing is fetched and no model is called."
      Exhibit.Claim.Verified
        "The stepped view is the language tier's derivation trace, evaluated in your browser by the same evaluator the renderer runs. Its last table is the figure's value, and the test suite holds it to the number the renderer resolves, figure by figure."
      Exhibit.Claim.Verified
        "The disclosure under each headline figure is the renderer's own, switched on through its render policy, not drawn by this page."
      Exhibit.Claim.Limit
        "The table is twelve rows on purpose, so every step's table fits on screen. A trace over a large table shows the first rows of each step and says how many it left out." ]

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun model -> TreeView.ofTree (pageView model))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
