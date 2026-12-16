module Fuaran.Showcase.DragTheCurve

// ============================================================================
//  The curve you can drag — shape a response curve and watch the table
//  re-score (Phase 2761).
//
//  The claim: the curve is not a picture. Its knots are one value, held by a
//  `Curve` control (Phase 2755), and the same value is a NAMED PARAMETER of the
//  pipeline downstream: `InterpolateParam(sun, "response", kind, clamp)` reads
//  the knots from the parameter, not from a literal written into the pipeline.
//  So the document states the link between the control and the table, and the
//  table, the chart and the total re-score from the knots as they move.
//
//  The value at every knot is exact: the page evaluates the same pipeline over
//  the knots' own x positions and shows the result beside each knot's y. The
//  knot list is shown as the canonical bytes the control wrote.
//
//  The method (linear, step, monotone cubic) is not a bound value: the language
//  reserves a bound method. Switching it rebuilds the tree with the other method
//  on BOTH the control and the pipeline, so the drawn curve is the computed one.
//
//  The control clamps every move, so it never writes a list `Interpolate`
//  refuses. The page shows what the knot rule says about the move the clamp
//  stopped, in the rule's own words, and what the pipeline says when it is
//  handed that list anyway.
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

/// A market garden's beds: each bed's name, the hours of direct sun it gets on
/// an average day, and its area in square metres. Deterministic and inline.
let bedRows: (string * float * float) list =
  [ "North wall", 2.0, 6.0
    "Orchard edge", 3.0, 8.0
    "Hedge bed", 4.5, 5.0
    "Path border", 5.0, 4.0
    "Herb spiral", 6.0, 3.0
    "Long bed", 7.0, 12.0
    "Raised bed", 8.0, 6.0
    "Glasshouse", 9.0, 10.0
    "South slope", 10.0, 9.0
    "Open field", 11.5, 20.0 ]

let beds: Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "bed" StringType
        Field.create "sun" FloatType
        Field.create "area" FloatType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "bed" [ for b, _, _ in bedRows -> b ]
        col Fuaran.Core.Column.ofFloats "sun" [ for _, s, _ in bedRows -> s ]
        col Fuaran.Core.Column.ofFloats "area" [ for _, _, a in bedRows -> a ] ] }

/// The hours of sun the chart samples the curve at: every half hour of the
/// scale, so the chart is the pipeline's own evaluation, not the control's.
let sampleHours: float list = [ for k in 0..24 -> float k * 0.5 ]

let samples: Table =
  { Schema = [ Field.create "sun" FloatType ]
    Columns = [ Fuaran.Core.Column.ofFloats "sun" (Vector.ofList sampleHours) AllValid ] }

// ─── the curve ───────────────────────────────────────────────────────────────

/// The filter key the control writes and the parameter name the pipeline reads.
[<Literal>]
let ResponseKey = "response"

/// The scales the curve is drawn in: hours of sun a day, and kilograms a square
/// metre over the season.
let sunScale: RangePair = { Min = 0.0; Max = 12.0 }

let yieldScale: RangePair = { Min = 0.0; Max = 6.0 }

/// The starting curve: nothing grows in the dark, the yield climbs steeply
/// through the middle hours and levels off as the sun saturates the leaf.
let initialKnots: (float * float) list =
  [ 0.0, 0.0; 3.0, 1.2; 6.0, 3.6; 9.0, 4.8; 12.0, 5.0 ]

/// The control's value and the pipeline's parameter: ONE binding, read by both.
let responseValue: Binding<JVal> =
  FieldValue.ofKnots (Binding.Filter(ResponseKey, Some initialKnots))

/// The three methods, as the control spells them and as the pipeline does.
let methods: (CurveMethod * InterpKind * string) list =
  [ CurveMethod.Linear, InterpKind.Linear, "Linear"
    CurveMethod.Step, InterpKind.Step, "Step"
    CurveMethod.MonotoneCubic, InterpKind.MonotoneCubic, "Monotone cubic" ]

let private kindOf (m: CurveMethod) : InterpKind =
  methods |> List.pick (fun (c, k, _) -> if c = m then Some k else None)

let methodName (m: CurveMethod) : string =
  methods |> List.pick (fun (c, _, n) -> if c = m then Some n else None)

/// The curve read at a column: the knots come from the named parameter.
let private response (m: CurveMethod) (column: string) : ColExpr =
  InterpolateParam(Col column, ResponseKey, kindOf m, InterpOutside.Clamp)

let private parameters: TransformParam list =
  [ { Name = ResponseKey
      From = responseValue } ]

/// Each bed scored: its yield a square metre read off the curve, times its area.
let scoring (m: CurveMethod) : Transform list =
  [ Derive("kg_per_m2", response m "sun")
    Derive("kg", Binary(Mul, Col "kg_per_m2", Col "area")) ]

let private scored (m: CurveMethod) : Binding<Row seq> =
  Binding.Transform(TransformSource.Data(DataSource.Embedded beds), scoring m, Some parameters)

// ─── the tree ────────────────────────────────────────────────────────────────

let private fieldColumn (label: string) (field: string) (kind: CellKindErased<obj>) (format: CellFormat) =
  { Defaults.columnErased<obj> with
      Label = label
      Field = Some field
      Kind = kind
      Format = format }

let private number (places: int) : CellFormat = CellFormat.Number(Some places, None)

/// The control: a filter chip holding the knot list.
let control (m: CurveMethod) : Node<obj> =
  Fuaran.filters
    "curve-control"
    [ { Defaults.filter with
          Name = ResponseKey
          Label = TextSource.Literal "Yield a square metre, by hours of sun a day"
          Kind = FormFieldKind.Curve(m, None, Some responseValue, sunScale, yieldScale) } ]

/// The beds, re-scored from the curve.
let table (m: CurveMethod) : Node<obj> =
  let node =
    Fuaran.grid
      "curve-beds"
      id
      { Defaults.grid<Row, obj> with
          Source = scored m }

  match node.Kind with
  | NodeKind.DataGrid g ->
    { node with
        Kind =
          NodeKind.DataGrid
            { g with
                RowKey = None
                Columns =
                  [ fieldColumn "Bed" "bed" CellKindErased.Text CellFormat.None
                    fieldColumn "Hours of sun" "sun" CellKindErased.Numeric (number 1)
                    fieldColumn "Area (m²)" "area" CellKindErased.Numeric (number 0)
                    fieldColumn "kg a m²" "kg_per_m2" CellKindErased.Numeric (number 3)
                    fieldColumn "kg" "kg" CellKindErased.Numeric (number 2) ] } }
  | _ -> node

/// The total's pipeline: the scoring steps, then every bed's kg summed.
let totalSteps (m: CurveMethod) : Transform list =
  scoring m
  @ [ GroupBy(
        [],
        [ { Name = "kg"
            Fn = AggFn.Sum
            Of = "kg"
            Weight = None } ]
      ) ]

/// The chart's pipeline: the curve read at every sampled hour.
let chartSteps (m: CurveMethod) : Transform list =
  [ Derive("kg_per_m2", response m "sun") ]

/// The season's total, from the same scored rows.
let total (m: CurveMethod) : Node<obj> =
  Fuaran.metric
    "curve-total"
    { Defaults.metric with
        Label = TextSource.Literal "The season's harvest"
        Value = Binding.Transform(TransformSource.Data(DataSource.Embedded beds), totalSteps m, Some parameters)
        Format = CellFormat.Number(Some 1, None) }

/// The curve as the PIPELINE computes it, sampled every half hour.
let chart (m: CurveMethod) : Node<obj> =
  Fuaran.chart
    "curve-chart"
    { Defaults.chart<obj> with
        Kind = ChartKind.Line
        Source = Binding.Transform(TransformSource.Data(DataSource.Embedded samples), chartSteps m, Some parameters)
        XField = "sun"
        YFields = [ "kg_per_m2" ]
        Title = Some(TextSource.Literal "The curve, as the pipeline computes it")
        XTitle = Some(TextSource.Literal "Hours of sun a day")
        YTitle = Some(TextSource.Literal "kg a m²") }

/// The whole tree for one method: the control, the total, the chart, the table.
let desk (m: CurveMethod) : Node<obj> =
  Fuaran.stack
    "drag-the-curve"
    { Defaults.stack with
        Children = [ control m; total m; chart m; table m ] }

// ─── the pipeline, shown ─────────────────────────────────────────────────────

/// A step list as the wire carries it: the pipeline's canonical bytes.
let pipelineBytes (steps: Transform list) : string = DataFrameCodec.encodePipeline steps

let private exprBytes (e: ColExpr) : string =
  Canonical.write Rendering.CrossHost (DataFrameCodec.encodeExpr e)

let private outsideWords (o: InterpOutside) : string =
  match o with
  | InterpOutside.Clamp -> "clamped to the end knots outside them"
  | InterpOutside.Null -> "empty outside the knots"

let private kindName (k: InterpKind) : string =
  methods |> List.pick (fun (_, kk, n) -> if kk = k then Some n else None)

/// The expressions this page's pipelines use, in words. Anything else is shown
/// as its own wire bytes rather than paraphrased.
let rec private exprWords (e: ColExpr) : string =
  match e with
  | Col c -> c
  | Binary(Mul, a, b) -> exprWords a + " × " + exprWords b
  | InterpolateParam(x, name, kind, outside) ->
    sprintf "interpolate(%s) through the knots in $%s, %s, %s" (exprWords x) name (kindName kind) (outsideWords outside)
  | other -> exprBytes other

/// One step, in words, read off the step itself.
let stepWords (step: Transform) : string =
  match step with
  | Derive(name, e) -> sprintf "derive %s = %s" name (exprWords e)
  | GroupBy([], aggs) ->
    "over every row, "
    + (aggs
       |> List.map (fun a -> sprintf "%s = %s(%s)" a.Name ((string a.Fn).ToLowerInvariant()) a.Of)
       |> String.concat ", ")
  | other -> Canonical.write Rendering.CrossHost (DataFrameCodec.encodeTransform other)

// ─── the knots, read back ────────────────────────────────────────────────────

/// The knot list `sources` holds for the control, or the starting curve.
let currentKnots (sources: BindingSources) : (float * float) list =
  BindingResolver.tryResolveKnots sources responseValue
  |> Option.defaultValue initialKnots

/// A knot list as the canonical bytes the control's value is written in.
let knotBytes (knots: (float * float) list) : string =
  Canonical.write Rendering.CrossHost (FieldValue.encodeKnots knots)

/// The knots as rows: each knot's number, its x and its own y.
let private knotTable (knots: (float * float) list) : Table =
  { Schema =
      [ Field.create "knot" IntType
        Field.create "x" FloatType
        Field.create "knot_y" FloatType ]
    Columns =
      [ Fuaran.Core.Column.ofInts "knot" (Vector.ofList [ for k in 1 .. List.length knots -> k ]) AllValid
        Fuaran.Core.Column.ofFloats "x" (Vector.ofList (List.map fst knots)) AllValid
        Fuaran.Core.Column.ofFloats "knot_y" (Vector.ofList (List.map snd knots)) AllValid ] }

/// The same pipeline read at each knot's own x, beside the knot's y, and
/// whether the two are equal.
let atKnotsSource (m: CurveMethod) (knots: (float * float) list) : Binding<Row seq> =
  Binding.Transform(
    TransformSource.Data(DataSource.Embedded(knotTable knots)),
    [ Derive("curve", response m "x")
      Derive("equal", Binary(Eq, Col "curve", Col "knot_y")) ],
    Some parameters
  )

let atKnotsGrid (m: CurveMethod) (knots: (float * float) list) : Node<obj> =
  let node =
    Fuaran.grid
      "curve-at-knots"
      id
      { Defaults.grid<Row, obj> with
          Source = atKnotsSource m knots }

  match node.Kind with
  | NodeKind.DataGrid g ->
    { node with
        Kind =
          NodeKind.DataGrid
            { g with
                RowKey = None
                Columns =
                  [ fieldColumn "Knot" "knot" CellKindErased.Numeric (number 0)
                    fieldColumn "x (hours)" "x" CellKindErased.Numeric CellFormat.None
                    fieldColumn "The knot's y" "knot_y" CellKindErased.Numeric CellFormat.None
                    fieldColumn "The pipeline at x" "curve" CellKindErased.Numeric CellFormat.None
                    fieldColumn "Equal" "equal" CellKindErased.Text CellFormat.None ] } }
  | _ -> node

let private rowsOf (sources: BindingSources) (binding: Binding<Row seq>) : Result<Row list, string> =
  match BindingResolver.resolveRowsWithFields sources binding with
  | BindingResolver.Resolved rows, _ -> Ok(Seq.toList rows)
  | BindingResolver.Errored e, _ -> Error e
  | other, _ -> Error(sprintf "the rows did not resolve: %A" other)

/// Sources holding `knots` as the control's written value.
let sourcesWith (knots: (float * float) list) : BindingSources =
  { BindingResolver.empty with
      Filters = Map.ofList [ ResponseKey, box (FieldValue.encodeKnots knots) ] }

/// The beds scored under `knots`, else the pipeline's refusal.
let scoredRows (m: CurveMethod) (knots: (float * float) list) : Result<Row list, string> =
  rowsOf (sourcesWith knots) (scored m)

/// The pipeline read at each knot's x under `knots`, else its refusal.
let atKnotsRows (m: CurveMethod) (knots: (float * float) list) : Result<Row list, string> =
  rowsOf (sourcesWith knots) (atKnotsSource m knots)

/// Rows as canonical bytes.
let rowsWire (rows: Row list) : string =
  Canonical.write Rendering.CrossHost (RowCodec.encodeRows (rows |> Seq.ofList))

// ─── the move the clamp stops ────────────────────────────────────────────────

/// The demonstration move: knot 3 pushed one hour past knot 4.
let pushedKnot: int = 2

let pushTarget (knots: (float * float) list) : float * float =
  let _, y = List.item pushedKnot knots
  let x4, _ = List.item (pushedKnot + 1) knots
  x4 + 1.0, y

/// The list the move would make if nothing held it: knot 3's x replaced.
let unclamped (knots: (float * float) list) : (float * float) list =
  knots
  |> List.mapi (fun k knot -> if k = pushedKnot then pushTarget knots else knot)

/// The list the control writes for the same move: clamped short of knot 4.
let clamped (knots: (float * float) list) : (float * float) list =
  CurveModel.moveTo sunScale yieldScale knots pushedKnot (pushTarget knots)

/// What the knot rule says about a list, in its own words; `None` when it holds.
let ruleWords (knots: (float * float) list) : string option = HostPrelude.Knots.check knots

// ─── the words ───────────────────────────────────────────────────────────────

let keyboardKeys: (string * string) list =
  [ "Tab", "moves to the next knot, and out of the control after the last"
    "Up / Down", "raise or lower the focused knot by a hundredth of the yield scale"
    "Left / Right", "move it along the hours of sun, never past a neighbour"
    "Page Up / Page Down", "ten steps of yield at once"
    "Home / End", "the bottom or the top of the yield scale"
    "The table of figures", "type an x or a y; each edit is held to the same rule as a drag" ]

let lede: string =
  "Drag a point of the response curve, or step it with the keyboard, and the table, the chart and the total re-score as it moves. The curve is not a picture: its knots are one value, and the pipeline reads that value as a named parameter."

// ─── the page ────────────────────────────────────────────────────────────────

/// The filters the page reads, as the control left them. The control writes
/// its knots to the process-wide filter store; a placed child's readers see
/// only the sources the page hands them, so the knots travel in the page's own
/// sources (`sourcesWith`).
let private readFilters () : Map<string, obj> =
  FilterStore.snapshot () |> Map.filter (fun key _ -> key = ResponseKey)

let private knotText (knots: (float * float) list) : string =
  knots
  |> List.map (fun (x, y) -> sprintf "(%s, %s)" (CurveModel.figure x) (CurveModel.figure y))
  |> String.concat " "

type private Model =
  {
    Method: CurveMethod
    /// The filters the control has written, as last read.
    Filters: Map<string, obj>
    /// The knots as they stood when "Push knot 3" was pressed.
    Pushed: (float * float) list option
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Read of filters: Map<string, obj>
  | SetMethod of CurveMethod
  | Push
  | NoOp

[<RequireQualifiedAccess>]
type private CurveEffect =
  /// Write a knot list where the control writes its own: the filter store.
  | WriteKnots of knots: (float * float) list

[<RequireQualifiedAccess>]
type private CurveResource =
  /// The page's reading of the control's value, held for the page's life.
  | Knots

let private sourcesOf (model: Model) : BindingSources =
  { BindingResolver.empty with
      Filters = model.Filters }

let private knotsOf (model: Model) : (float * float) list = currentKnots (sourcesOf model)

let private handle (eff: CurveEffect) : Handled<Msg> =
  match eff with
  | CurveEffect.WriteKnots knots ->
    { Invocation =
        { Kind = "drag-the-curve/write-knots"
          Args = Some(knotBytes knots)
          Destination = Local }
      Perform =
        fun _ ->
          Signal(fun () -> FilterStore.set ResponseKey (box (knots |> List.map (fun (x, y) -> box [ box x; box y ])))) }

let private startResource (_key: ResourceKey) (res: CurveResource) : Started<Msg> =
  match res with
  | CurveResource.Knots ->
    { Invocation =
        { Kind = "drag-the-curve/knots"
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          let read () = emit "read" (Msg.Read(readFilters ()))
          read ()
          let off = FilterStore.subscribeKeys (Set.ofList [ ResponseKey ]) read

          { new System.IDisposable with
              member _.Dispose() = off () } }

let private init (_flags: string) : Model * Step<Msg, CurveEffect> list =
  { Method = CurveMethod.MonotoneCubic
    Filters = Map.empty
    Pushed = None },
  []

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, CurveEffect> list =
  match msg with
  | Msg.Read filters -> { model with Filters = filters }, []
  | Msg.SetMethod m -> { model with Method = m }, []
  | Msg.Push ->
    let before = knotsOf model
    { model with Pushed = Some before }, [ Do(CurveEffect.WriteKnots(clamped before)) ]
  | Msg.NoOp -> model, []

let private resources (_model: Model) : Map<ResourceKey, CurveResource> =
  Map.ofList [ ResourceKey [ "knots" ], CurveResource.Knots ]

let private display (node: Node<obj>) : Node<Msg> =
  Node.mapMsg (fun (_: obj) -> Msg.NoOp) node

let private twoColumns (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.gridLayoutTemplated
    id
    "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))"
    { Defaults.gridLayout with
        Children = children }

let private steps (steps: Transform list) : string =
  steps
  |> List.mapi (fun i s -> sprintf "%d. `%s`" (i + 1) (stepWords s))
  |> String.concat "\n"

let private pageView (model: Model) : TreeView<Msg> =
  let knots = knotsOf model
  let method = model.Method
  let tree = desk method

  let methodSwitch =
    Fuaran.box
      "dc-methods"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Children =
            [ Fuaran.text "dc-methods-label" "Method — the control's and the pipeline's, switched together"
              |> Node.withRole StyleRole.Caption
              for m, _, name in methods do
                let spec =
                  { Defaults.button with
                      Label = TextSource.Literal name
                      OnClick = Action.dispatch (Msg.SetMethod m) }

                if m = method then
                  Fuaran.primaryButton ("dc-method-" + name.Replace(" ", "-").ToLowerInvariant()) spec
                else
                  Fuaran.secondaryButton ("dc-method-" + name.Replace(" ", "-").ToLowerInvariant()) spec ] }

  let pipeline =
    Exhibit.panelTree
      "dc-pipeline"
      "The pipeline"
      "What the table, the total and the chart are computed by. No knot is written into it: the interpolation reads them from the parameter $response, and that parameter is the control's value."
      [ Fuaran.markdown
          "dc-steps"
          (String.concat
            "\n\n"
            [ "**Reads** — the beds: 10 rows of bed, sun (hours a day) and area (m²), embedded in the page"
              sprintf "**Parameter** — `$%s` = the curve control's knot list" ResponseKey
              "**The table**\n\n" + steps (scoring method)
              "**The total**\n\n" + steps (totalSteps method)
              "**The chart** — the hours 0 to 12, every half hour, then\n\n"
              + steps (chartSteps method) ])
        Fuaran.text "dc-pipeline-bytes-label" "The table's pipeline, as the wire carries it:"
        |> Node.withRole StyleRole.Caption
        Fuaran.codeBlock "dc-pipeline-bytes" "json" (pipelineBytes (scoring method))
        |> Exhibit.part "code-light" ]

  let atKnots =
    Exhibit.panelTree
      "dc-at-knots"
      "The value at each knot"
      "The same pipeline, read at each knot's own x. Each value equals the knot's y, exactly, under every method."
      [ display (atKnotsGrid method knots) ]

  let bytes =
    Exhibit.panelTree
      "dc-bytes"
      "The knots, as bytes"
      "The control's value, as the canonical bytes it wrote. This list, and nothing else, is what the pipeline reads."
      [ Fuaran.codeBlock "dc-knot-bytes" "json" (knotBytes knots)
        |> Exhibit.part "code-light" ]

  let keyboard =
    Exhibit.panelTree
      "dc-keys"
      "Without a mouse"
      "Each knot is a slider with its own tab stop, announced with both coordinates."
      [ Fuaran.table
          "dc-keys-table"
          { Defaults.table with
              Headers = [ TextSource.Literal "Key"; TextSource.Literal "What it does" ]
              Rows = [ for key, what in keyboardKeys -> [ TextSource.Literal key; TextSource.Literal what ] ] }
        |> Exhibit.part "table table-compact keys" ]

  let refusal =
    let said (id: string) (text: string) : Node<Msg> = Fuaran.text ("dc-refusal-" + id) text

    Exhibit.panelTree
      "dc-refusal"
      "A move that would put two knots out of order"
      "Push knot 3 one hour past knot 4. The control clamps the move, so it never writes a list the pipeline refuses. The rule counts knots from zero, as the pipeline does, so it names them 2 and 3."
      [ Fuaran.secondaryButton
          "dc-push"
          { Defaults.button with
              Label = TextSource.Literal "Push knot 3 past knot 4"
              OnClick = Action.dispatch Msg.Push }
        match model.Pushed with
        | None -> ()
        | Some before ->
          let wanted = unclamped before
          let wrote = clamped before

          said "asked" ("Asked for: " + knotText wanted)
          said "rule" ("The knot rule: " + (ruleWords wanted |> Option.defaultValue "holds"))

          said
            "pipeline"
            ("The pipeline, handed that list anyway: "
             + (match scoredRows method wanted with
                | Error e -> e
                | Ok _ -> "it scored the beds"))

          said "wrote" ("What the control wrote: " + knotText wrote) ]

  Exhibit.shellTree
    "drag-the-curve"
    "The Curve You Can Drag"
    lede
    [ methodSwitch
      Fuaran.box
        "dc-desk"
        { Defaults.box with
            Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
            Children = [ display tree ] }
      |> Node.withExtraAttribute "data-dc-desk" "true"
      pipeline
      twoColumns "dc-split-knots" [ atKnots; bytes ]
      twoColumns "dc-split-keys" [ keyboard; refusal ]
      Exhibit.wireDrawerTree "dc-wire" "The tree, as canonical bytes" (CJson.encodeNode tree) ]
    [ Exhibit.Claim.Verified
        "The control's value and the pipeline's parameter are one binding. The pipeline reads the knots through InterpolateParam, by name; no knot is written into it."
      Exhibit.Claim.Verified
        "The value at each knot is the knot's own, exactly: the panel evaluates the same pipeline at the knots' x, and the test suite checks it under every method."
      Exhibit.Claim.Verified
        "The chart is the pipeline's evaluation at every half hour, not a redrawing of the control."
      Exhibit.Claim.Limit
        "The method is not a bound value: the language reserves one. Switching it rebuilds the tree with the other method on both the control and the pipeline."
      Exhibit.Claim.Limit "A knot cannot be added or removed here: the language reserves that gesture too."
      Exhibit.Claim.Limit
        "The TypeScript and Python hosts this site pins do not model the Curve control yet, so the tree is decoded here by the F# tier alone." ]
  |> TreeView.create (sourcesOf model)

let private componentSpec: Component<string, Model, Msg, CurveEffect, CurveResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = resources
    View = pageView }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase handle startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
