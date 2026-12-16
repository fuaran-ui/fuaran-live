module Fuaran.Showcase.LivingSheet

// ============================================================================
//  The Living Sheet – the formulas are on the wire. Pillar: "one wire, many
//  worlds".
//
//  Every number in the dashboard is computed live by a declarative transform
//  pipeline (derive a margin column → filter by a threshold → group by region
//  with aggregates) run by the REAL `Fuaran.Compute.DataFrame` reference evaluator,
//  compiled to JavaScript via Fable. Edit a source cell or drag the threshold and
//  the whole dashboard recomputes in-browser – no server, no spreadsheet engine.
//
//  The kicker: the pipeline and its source are themselves canonical wire data.
//  "Show the wire" reveals the DataSource + Transform list as JSON – the
//  *computation* is data, not code. A generic dashboard ships a screenshot of a
//  number; a Fuaran app ships the number's derivation, portable and re-runnable.
//  The same evaluator is certified byte-identical across F# / TypeScript / Python
//  (the cross-host parity contract), so the compute travels with the app.
//
//  Honest scope (stated in the footer): the evaluator, the pipeline codec, and the
//  source codec are the real shipped `Fuaran.Compute.DataFrame` / `Fuaran.Core.Column` surfaces
//  (FSharp.Core-only, Fable-clean) – this page runs them directly. The transform
//  algebra shown is the actual v1 verb set; the JSON in the drawer is the actual
//  canonical wire the codecs emit. Nothing here needs a server.
// ============================================================================

open Fable.Core
open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.MVU
open Fuaran.UI.MVU

module DF = Fuaran.Compute.DataFrame

[<Emit("Number.isFinite($0)")>]
let private jsFinite (n: float) : bool = jsNative

[<Emit("$0.toLocaleString('en-GB',{maximumFractionDigits:0})")>]
let private locale (n: float) : string = jsNative

// ─── The editable source (a tiny sales table) ────────────────────────────────

type private Row =
  { Region: string
    Product: string
    Units: int
    Revenue: float
    Cost: float }

let private initialRows: Row list =
  [ { Region = "North"
      Product = "Widget"
      Units = 120
      Revenue = 4800.0
      Cost = 2600.0 }
    { Region = "North"
      Product = "Gadget"
      Units = 80
      Revenue = 5200.0
      Cost = 3100.0 }
    { Region = "South"
      Product = "Widget"
      Units = 60
      Revenue = 2400.0
      Cost = 1300.0 }
    { Region = "South"
      Product = "Gadget"
      Units = 140
      Revenue = 9100.0
      Cost = 5400.0 }
    { Region = "East"
      Product = "Widget"
      Units = 90
      Revenue = 3600.0
      Cost = 1950.0 }
    { Region = "East"
      Product = "Gadget"
      Units = 50
      Revenue = 3250.0
      Cost = 1900.0 } ]

/// Build the real `Fuaran.Core.Table` (columnar, null-aware) from the editable rows.
let private sourceTable (rows: Row list) : Table =
  let column build name (read: Row -> 'T) =
    build name (rows |> List.map read |> Vector.ofList) AllValid

  { Schema =
      [ Field.create "region" StringType
        Field.create "product" StringType
        Field.create "units" IntType
        Field.create "revenue" FloatType
        Field.create "cost" FloatType ]
    Columns =
      [ column Fuaran.Core.Column.ofStrs "region" (fun r -> r.Region)
        column Fuaran.Core.Column.ofStrs "product" (fun r -> r.Product)
        column Fuaran.Core.Column.ofInts "units" (fun r -> r.Units)
        column Fuaran.Core.Column.ofFloats "revenue" (fun r -> r.Revenue)
        column Fuaran.Core.Column.ofFloats "cost" (fun r -> r.Cost) ] }

// ─── The declarative pipeline (the real Transform algebra) ───────────────────

/// margin = (revenue − cost) / revenue – a derived column, as data.
let private marginExpr: ColExpr =
  Binary(Div, Binary(Sub, Col "revenue", Col "cost"), Col "revenue")

/// The three toggleable steps. `Filter` compares `units` against the live
/// `minUnits` param (param binding – the reactive edge is derived from
/// the expression, never separately declared). `GroupBy`'s margin aggregate only
/// exists when the derive step is on (else the column is absent – honest).
let private buildPipeline (derive: bool) (filter: bool) (group: bool) : Transform list =
  [ if derive then
      Derive("margin", marginExpr)
    if filter then
      Filter(Binary(Ge, Col "units", Param "minUnits"))
    if group then
      let aggs: Agg list =
        [ { Name = "revenue"
            Fn = Sum
            Of = "revenue"
            Weight = None }
          { Name = "units"
            Fn = Sum
            Of = "units"
            Weight = None } ]
        @ (if derive then
             [ { Name = "margin"
                 Fn = Mean
                 Of = "margin"
                 Weight = None } ]
           else
             [])

      GroupBy([ "region" ], aggs) ]

// ─── Reading a computed table back ───────────────────────────────────────────

/// The cell at row `i` of the named column; `Null` for an absent column, an
/// absent row or an index past the end (`Column.cell` is total and O(1)).
let private cellAt (t: Table) (name: string) (i: int) : Cell =
  match Table.tryColumn name t with
  | Some c -> Fuaran.Core.Column.cell i c
  | None -> Cell.Null

let private cellFloat (c: Cell) : float =
  match c with
  | Cell.Float f -> f
  | Cell.Int i -> float i
  | _ -> 0.0

let private cellText (c: Cell) : string =
  match c with
  | Cell.Int i -> string i
  | Cell.Int64 i -> string i
  | Cell.Float f -> sprintf "%g" (System.Math.Round(f, 3))
  | Cell.Str s -> s
  | Cell.Decimal s -> s
  | Cell.Bool b -> (if b then "true" else "false")
  | Cell.Date s
  | Cell.Timestamp s -> s
  | Cell.Null -> "–"

// ─── The payoff: the computed table rendered as a Fuaran dashboard ───────────

let private kpiCard (id: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private dashboardNode (out: Table) : Node<unit> =
  let n = Table.rowCount out
  let hasMargin = (Table.tryColumn "margin" out).IsSome

  Fuaran.box
    "ls-dash"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Regional performance – computed live")
        Children =
          [ for i in 0 .. n - 1 do
              let region = cellText (cellAt out "region" i)
              let revenue = "£" + locale (cellFloat (cellAt out "revenue" i))
              let units = cellText (cellAt out "units" i)

              let cards =
                [ kpiCard (sprintf "ls-r%d-rev" i) "Revenue" revenue
                  kpiCard (sprintf "ls-r%d-units" i) "Units" units ]
                @ (if hasMargin then
                     [ kpiCard
                         (sprintf "ls-r%d-margin" i)
                         "Avg margin"
                         (sprintf "%.1f%%" (cellFloat (cellAt out "margin" i) * 100.0)) ]
                   else
                     [])

              Fuaran.box
                (sprintf "ls-region-%d" i)
                { Defaults.box with
                    Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
                    Role = BoxRole.Group
                    Heading = Some(TextSource.Literal region)
                    Children = cards } ] }

/// A plain sheet of any computed table (used when the pipeline is not grouped –
/// the raw derived/filtered rows).
let private sheetTable (t: Table) : Node<'msg> =
  let names = Table.columnNames t

  Fuaran.table
    "ls-sheet"
    { Defaults.table<'msg> with
        Headers = names |> List.map TextSource.Literal
        Rows =
          [ for i in 0 .. Table.rowCount t - 1 -> [ for nm in names -> TextSource.Literal(cellText (cellAt t nm i)) ] ] }

// ─── The page ────────────────────────────────────────────────────────────────

/// Which number of a source row a cell edits.
[<RequireQualifiedAccess>]
type private Measure =
  | Units
  | Revenue
  | Cost

type private Model =
  { Rows: Row list
    MinUnits: int
    Derive: bool
    Filter: bool
    Group: bool }

[<RequireQualifiedAccess>]
type private Msg =
  | SetCell of row: int * measure: Measure * value: float
  | RestoreRows
  | SetDerive of bool
  | SetFilter of bool
  | SetGroup of bool
  | AllSteps
  | SetMinUnits of float
  | ResetMinUnits
  | NoOp

let private init (_flags: string) : Model * Fuaran.MVU.Step<Msg, NoEffect> list =
  { Rows = initialRows
    MinUnits = 0
    Derive = true
    Filter = true
    Group = true },
  []

let private setCell (measure: Measure) (value: float) (r: Row) : Row =
  match measure with
  | Measure.Units -> { r with Units = int value }
  | Measure.Revenue -> { r with Revenue = value }
  | Measure.Cost -> { r with Cost = value }

let private update (msg: Msg) (model: Model) : Model * Fuaran.MVU.Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetCell(i, measure, value) when jsFinite value ->
    { model with
        Rows =
          model.Rows
          |> List.mapi (fun j r -> if j = i then setCell measure value r else r) },
    []
  | Msg.SetCell _ -> model, []
  | Msg.RestoreRows -> { model with Rows = initialRows }, []
  | Msg.SetDerive on -> { model with Derive = on }, []
  | Msg.SetFilter on -> { model with Filter = on }, []
  | Msg.SetGroup on -> { model with Group = on }, []
  | Msg.AllSteps ->
    { model with
        Derive = true
        Filter = true
        Group = true },
    []
  | Msg.SetMinUnits v -> { model with MinUnits = int (round v) }, []
  | Msg.ResetMinUnits -> { model with MinUnits = 0 }, []
  | Msg.NoOp -> model, []

let private field (id: string) (label: string) (kind: FormFieldKind<Msg>) (help: string option) : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = kind
    Required = false
    Help = help |> Option.map TextSource.Literal
    Rule = None
    Affordance = None }

let private panel (id: string) (heading: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private pageView (model: Model) : Node<Msg> =
  let src = sourceTable model.Rows
  let pipeline = buildPipeline model.Derive model.Filter model.Group
  let env = Map [ "minUnits", Cell.Int model.MinUnits ]
  let result = DF.evalPipelineInEnv env pipeline src

  // The wire – the actual canonical JSON the shipped codecs emit.
  let pipelineJson = DataFrameCodec.encodePipeline pipeline
  let sourceJson = ColumnCodec.encode (DataSource.Embedded src)

  // ── the editable source sheet: the table itself, its numbers typed cells ───
  let cellNum (v: CellValue) : float =
    match v with
    | CellValue.Numeric n -> n
    | _ -> nan

  let rowIndex (r: Map<string, obj>) : int =
    Map.tryFind "row" r |> Option.map unbox<int> |> Option.defaultValue -1

  let rowText (name: string) (r: Map<string, obj>) : string =
    Map.tryFind name r |> Option.map string |> Option.defaultValue ""

  let rowFloat (name: string) (r: Map<string, obj>) : float =
    Map.tryFind name r |> Option.map unbox<float> |> Option.defaultValue 0.0

  let measureColumn (name: string) (measure: Measure) =
    Column.numeric name (rowFloat name)
    |> Column.editable (fun r v -> Action.dispatch (Msg.SetCell(rowIndex r, measure, cellNum v)))

  let sourceEditor =
    panel
      "ls-source"
      "Source data – edit any number"
      [ Fuaran.grid
          "ls-source-sheet"
          (fun (i: int, r: Row) ->
            Map.ofList
              [ "row", box i
                "region", box r.Region
                "product", box r.Product
                "units", box (float r.Units)
                "revenue", box r.Revenue
                "cost", box r.Cost ])
          { Defaults.grid<int * Row, Msg> with
              Source = Binding.Static(Some(Seq.ofList (List.indexed model.Rows)))
              RowKey = rowIndex >> string
              Editable = true
              Columns =
                [ Column.text "region" (rowText "region")
                  Column.text "product" (rowText "product")
                  measureColumn "units" Measure.Units
                  measureColumn "revenue" Measure.Revenue
                  measureColumn "cost" Measure.Cost ] }
        |> Exhibit.part "ls-sheet"
        Fuaran.secondaryButton
          "ls-source-restore"
          { Defaults.button<Msg> with
              Label = TextSource.Literal "Restore the original numbers"
              OnClick = Action.dispatch Msg.RestoreRows } ]

  // ── the pipeline panel (the formulas + toggles) ────────────────────────────
  let step (id: string) (name: string) (formula: string) (on: bool) (set: bool -> Msg) =
    field id name (FormFieldKind.toggleControl (Binding.Static(Some on), set >> Action.dispatch)) (Some formula)

  let pipelinePanel =
    panel
      "ls-pipeline"
      "Transform pipeline – toggle a step"
      [ Fuaran.form
          "ls-steps-form"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Turn every step on"
              OnSubmit = Action.dispatch Msg.AllSteps
              Fields =
                [ step "ls-step-derive" "derive" "margin = (revenue − cost) / revenue" model.Derive Msg.SetDerive
                  step "ls-step-filter" "filter" "keep rows where units ≥ minUnits" model.Filter Msg.SetFilter
                  step "ls-step-group" "groupBy" "region → Σ revenue, Σ units, mean margin" model.Group Msg.SetGroup ] }
        |> Exhibit.part "quiet-submit ls-steps"
        // Its own form: a form's Disabled covers every field in it, and the
        // threshold is the one control the filter step's toggle switches off.
        Fuaran.form
          "ls-threshold-form"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Reset minUnits to 0"
              OnSubmit = Action.dispatch Msg.ResetMinUnits
              Disabled =
                (if model.Filter then
                   None
                 else
                   Some(Binding.Static(Some true)))
              Fields =
                [ field
                    "ls-min-units"
                    (sprintf "minUnits param = %d" model.MinUnits)
                    (FormFieldKind.slider
                      (Binding.Static(Some(float model.MinUnits)))
                      (Msg.SetMinUnits >> Action.dispatch)
                      0.0
                      150.0
                      (Some 5.0)
                      None)
                    None ] }
        |> Exhibit.part "quiet-submit ls-threshold" ]

  // ── the result (Fuaran dashboard when grouped, else the raw sheet) ─────────
  let resultView =
    match result with
    | Error e ->
      Fuaran.text "ls-eval-error" (sprintf "EvalError %A" e)
      |> Node.withTone ToneVariant.Critical
    | Ok out when model.Group && (Table.tryColumn "region" out).IsSome ->
      Node.mapMsg (fun () -> Msg.NoOp) (dashboardNode out)
    | Ok out -> sheetTable out

  let resultPanel =
    panel
      "ls-result"
      (if model.Group then
         "Result – a Fuaran dashboard, rendered from the computed table"
       else
         "Result – the raw computed rows")
      [ resultView ]

  // ── the wire drawers ───────────────────────────────────────────────────────
  let wirePanel =
    Fuaran.box
      "ls-wire"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
          Role = BoxRole.Group
          Children =
            [ Exhibit.wireDrawerTree
                "ls-wire-pipeline"
                "Show the wire – the pipeline (Transform list), canonical"
                pipelineJson
              Exhibit.wireDrawerTree "ls-wire-source" "Show the wire – the source (DataSource), canonical" sourceJson ] }

  let honesty =
    Exhibit.honestyMarkdownTree
      "px-honesty-living-sheet"
      "How honest is this?"
      [ "Every number in the dashboard is computed by the real Fuaran.Compute.DataFrame reference evaluator, compiled to JavaScript via Fable. Editing a source cell or the threshold re-runs the actual pipeline in your browser – there is no server and no separate spreadsheet engine."
        "The pipeline you toggle is the actual serialisable Transform algebra – derive / filter / groupBy from the shipped v1 verb set. The threshold drives a real pipeline Param, whose reactive edge is derived from the expression, not separately wired."
        "The JSON in the drawer is the genuine canonical wire the shipped codecs emit for the pipeline and its source – no hand-authored mock. The computation is data: it can be stored, diffed, teleported, and re-run, because it is not code."
        "That same evaluator is certified byte-identical across F#, TypeScript, and Python – so the compute travels with the app, the [one-wire-many-worlds](#/pillar/wire) thesis extended from the view to the computation behind it." ]

  Exhibit.frameTree
    "living-sheet"
    "The Living Sheet"
    (Exhibit.ledeTree
      "px-lede-living-sheet"
      "Every number here is computed live by a pipeline that is itself data on the wire. Edit an input and watch it recompute; open the wire and the formulas are right there in the JSON – the computation is a value, not code.")
    [ Fuaran.gridLayoutTemplated
        "ls-grid"
        "minmax(0, 1.2fr) minmax(0, 1fr)"
        { Defaults.gridLayout with
            Children = [ sourceEditor; pipelinePanel ] }
      resultPanel
      wirePanel ]
    honesty

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun model -> TreeView.ofTree (pageView model))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
