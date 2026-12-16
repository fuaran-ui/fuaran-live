module Fuaran.Showcase.Pandas

// ============================================================================
//  The Pandas Dashboard – four lines of Python, a serverless interactive
//  dashboard. Pillar: "one wire, many worlds".
//
//  A notebook cell runs real pandas over a bundled CSV IN THE BROWSER (Pyodide),
//  then authors a Fuaran tree with the PUBLISHED `fuaran-ui` package's terse
//  surface (`fuaran_ui.ui.quick`, installed by micropip when the visitor first
//  clicks Run) and emits canonical wire JSON through the package's own encoder.
//  The F# host decodes that wire and renders the dashboard beside the cell – no
//  server, no JavaScript written by the author.
//
//  The centrepiece is diff-not-rerun: on a re-run the page derives the real
//  structural tree-diff between the previous tree and the new one
//  (`TreeOpStream.Replay.TreeOpDiff.diffBatched`, the fuaran-core#245 op-script
//  lineage) and shows the op ticker – the UI is PATCHED, not re-rendered. That is
//  what separates this from a Streamlit server that re-runs the whole script.
//
//  Since Phase 3186 the page is a pure component: a run of the cell is a declared
//  stream (its progress, then its wire or its error), held only while the run is
//  in flight, and nothing downloads the runtime until the visitor presses Run.
//  Since Phase 3208 that run is the MVU run helper's (`Run`): each press is a run
//  under its own number, and its wire is its end and its error its fault.
//
//  Honest scope: pandas + the package + the authoring + the decode + the tree-diff
//  all run for real, client-side. Pyodide's cold start (~10 MB CPython + pandas) is
//  lazy and behind the Run button; heavy workloads are slow in-browser – the honesty
//  note points at the same package running locally for those, which is a thing a
//  visitor can do today (`pip install fuaran-ui`). It used to promise a server-side
//  path that nothing in the estate ships; Phase 1166 removed that claim rather than
//  replacing it with another unshipped one.
// ============================================================================

open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types

module Decode = Fuaran.UI.Ops.JsonDecode
module Diff = Fuaran.UI.OpStream.Replay.TreeOpDiff

let private runCellCb
  (code: string)
  (onProgress: string -> unit)
  (onOk: string -> unit)
  (onError: string -> unit)
  : unit =
  import "runCellCb" "./pandas-host.ts"

/// The cell the page opens with. It lives beside the bootstrap that runs it, in
/// pandas-host.ts, so the emitter lock can exec exactly the source this page ships
/// rather than a copy of it that could drift.
let private defaultCell () : string = import "defaultCell" "./pandas-host.ts"

// ─── op-ticker rendering ──────────────────────────────────────────────────────

let private opSummary (op: TreeOp<obj>) : string =
  let idOf (NodeId s) = s

  match op with
  | TreeOp.UpdateProp(n, path, _) -> sprintf "UpdateProp  %s.%s" (idOf n) path
  | TreeOp.ReplaceBinding(n, slot, _) -> sprintf "ReplaceBinding  %s.%s" (idOf n) slot
  | TreeOp.EditNode(n, _) -> sprintf "EditNode  %s" (idOf n)
  | TreeOp.UpdateStyle(n, _) -> sprintf "UpdateStyle  %s" (idOf n)
  | TreeOp.PatchStyle(n, _) -> sprintf "PatchStyle  %s" (idOf n)
  | TreeOp.UpdateState(n, _) -> sprintf "UpdateState  %s" (idOf n)
  | TreeOp.UpdateAccessibility(n, _) -> sprintf "UpdateAccessibility  %s" (idOf n)
  | TreeOp.UpdateTooltip(n, _) -> sprintf "UpdateTooltip  %s" (idOf n)
  | TreeOp.InsertChild(p, c) -> sprintf "InsertChild  %s ← %s" (idOf p) c.Id
  | TreeOp.RemoveNode n -> sprintf "RemoveNode  %s" (idOf n)
  | TreeOp.MoveNode(n, p) -> sprintf "MoveNode  %s → %s" (idOf n) (idOf p)
  | TreeOp.ReorderChildren(p, _) -> sprintf "ReorderChildren  %s" (idOf p)
  | TreeOp.ReplaceRoot _ -> "ReplaceRoot"
  | TreeOp.Batch xs -> sprintf "Batch (%d)" (List.length xs)

// ─── The page ────────────────────────────────────────────────────────────────

/// What the last run of the cell left: nothing yet, a tree, or an error.
[<RequireQualifiedAccess>]
type private Phase =
  | Idle
  | Ready
  | Failed

type private Model =
  {
    Code: string
    Phase: Phase
    Progress: string
    Tree: Node<obj> option
    Ops: TreeOp<obj> list
    Wire: string
    Err: string
    /// How many times the cell has produced a tree. An empty op script means two
    /// different things and the ticker must not conflate them: on run 1 there was
    /// no previous tree to diff against, and on any later run it means the re-run
    /// derived a BYTE-IDENTICAL tree – which is the id derivation's headline
    /// property, not a first render. (Reachable in one click: re-run the cell
    /// unedited.)
    Runs: int
    /// The run of the cell: idle, or running the code it was started on under
    /// its number, which keys the run's stream, so each press is its own.
    Job: Run<string>
  }

[<RequireQualifiedAccess>]
type private Msg =
  | SetCode of string
  | Run
  // Each names the run it came from: one that is no longer in flight changes
  // nothing.
  | Progress of run: int * line: string
  | Emitted of run: int * wire: string
  | Failed of run: int * error: string
  | NoOp

[<RequireQualifiedAccess>]
type private PandasResource =
  /// Run `run` of the cell on the in-browser Python host: its progress lines,
  /// then the wire it emitted (its end) or the error it raised (its fault).
  | RunCell of run: int * code: string

let private startResource (_key: ResourceKey) (res: PandasResource) : Started<Msg> =
  match res with
  | PandasResource.RunCell(run, code) ->
    Run.started
      { Kind = "pandas/run-cell"
        Args = None
        Destination = Local }
      { End = "ok"; Fault = "err" }
      (fun wire -> Msg.Emitted(run, wire))
      (fun ex -> Msg.Failed(run, ex.Message))
      (fun _ emit ->
        // The job never reads its stop signal: the host has no way to stop a run
        // part-way, so a stopped run (leaving the page) runs on, and the helper
        // delivers nothing it sends after the stop, its late answer included.
        Async.FromContinuations(fun (ok, error, _) ->
          runCellCb code (fun line -> emit "progress" (Msg.Progress(run, line))) ok (fun e -> error (exn e))))

let private init (_flags: string) : Model * Fuaran.MVU.Step<Msg, NoEffect> list =
  { Code = defaultCell ()
    Phase = Phase.Idle
    Progress = ""
    Tree = None
    Ops = []
    Wire = ""
    Err = ""
    Runs = 0
    Job = Run.idle },
  []

/// Is `run` the run of the cell in flight?
let private isCurrent (run: int) (model: Model) : bool =
  Run.isRunning model.Job && Run.number model.Job = run

let private update (msg: Msg) (model: Model) : Model * Fuaran.MVU.Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetCode code -> { model with Code = code }, []
  // Run again while a run is in flight changes nothing: the run in flight
  // cannot be stopped part-way, so a second one would only race it (the button
  // is disabled meanwhile, and this holds for a press that reaches update all
  // the same).
  | Msg.Run when Run.isRunning model.Job -> model, []
  | Msg.Run ->
    { model with
        Err = ""
        Job = Run.start model.Code model.Job },
    []
  | Msg.Progress(run, line) when isCurrent run model -> { model with Progress = line }, []
  | Msg.Emitted(run, w) when isCurrent run model ->
    let model =
      { model with
          Job = Run.finish run model.Job }

    match Decode.decodeNodeObj w with
    | Error e ->
      { model with
          Err = sprintf "%s at %s – %s" e.Code e.Path e.Message
          Phase = Phase.Failed },
      []
    | Ok node ->
      let derived =
        match model.Tree with
        | Some prev -> Diff.diffBatched prev node
        | None -> []

      // `diffBatched` wraps its op-script in a top-level `Batch`;
      // flatten it so the ticker lists each individual patch op.
      let flat =
        derived
        |> List.collect (fun op ->
          match op with
          | TreeOp.Batch xs -> xs
          | _ -> [ op ])

      { model with
          Ops = flat
          Tree = Some node
          Wire = w
          Runs = model.Runs + 1
          Phase = Phase.Ready },
      []
  | Msg.Failed(run, e) when isCurrent run model ->
    { model with
        Job = Run.finish run model.Job
        Err = e
        Phase = Phase.Failed },
    []
  | Msg.Progress _
  | Msg.Emitted _
  | Msg.Failed _
  | Msg.NoOp -> model, []

/// The run in flight, and only while it is: nothing reaches the host until the
/// visitor presses Run, so the runtime is never downloaded unasked.
let private resources (model: Model) : Map<ResourceKey, PandasResource> =
  Run.resource "run" (fun run code -> PandasResource.RunCell(run, code)) model.Job
  |> Option.toList
  |> Map.ofList

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private pane (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children = children }

let private pageView (model: Model) : Node<Msg> =
  let isRunning = Run.isRunning model.Job

  let cellPane =
    pane
      "pn-cell-pane"
      [ Fuaran.form
          "pn-cell-form"
          { Defaults.form with
              SubmitLabel =
                TextSource.Literal(
                  if isRunning then "Running…"
                  elif model.Runs > 0 then "Re-run ▸"
                  else "Run ▸"
                )
              OnSubmit = Action.dispatch Msg.Run
              Disabled = (if isRunning then Some(Binding.Static(Some true)) else None)
              Fields =
                [ { Id = "pn-cell"
                    Label = TextSource.Literal "In [1]: Python – pandas, in your browser"
                    Kind =
                      FormFieldKind.textAreaControl (Binding.Static(Some model.Code), 8, Msg.SetCode >> Action.dispatch)
                    Required = false
                    Help = None
                    Rule = None
                    Affordance = None } ] }
        if isRunning then
          caption "pn-progress" ("● " + model.Progress)
        elif model.Phase = Phase.Failed then
          Fuaran.codeBlock "pn-err" "text" model.Err |> Node.withTone ToneVariant.Critical ]

  let renderedPane =
    pane
      "pn-render-pane"
      [ caption "pn-render-tag" "Out [1]: the dashboard (rendered from the wire the cell emitted)"
        Fuaran.box
          "pn-stage"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
              Children =
                [ match model.Tree with
                  | Some node -> Node.mapMsg (fun (_: obj) -> Msg.NoOp) node
                  | None ->
                    caption
                      "pn-empty"
                      "Run the cell – the first click downloads CPython + pandas (~10 MB) and installs fuaran-ui, then renders." ] }
        |> Node.withExtraAttribute "data-pn-stage" "true" ]

  let ticker =
    [ if model.Runs > 0 then
        Fuaran.heading
          "pn-ticker-head"
          { Defaults.heading with
              Level = 4
              Text =
                TextSource.Literal(
                  if List.isEmpty model.Ops && model.Runs <= 1 then
                    "Op ticker – first render (the whole tree was emitted)"
                  elif List.isEmpty model.Ops then
                    "Op ticker – no ops: the re-run derived an identical tree, so there was nothing to patch"
                  else
                    sprintf "Op ticker – the UI was PATCHED with %d op(s), not re-rendered" (List.length model.Ops)
                ) }

        if not (List.isEmpty model.Ops) then
          Fuaran.codeBlock "pn-ops" "text" (model.Ops |> List.map opSummary |> String.concat "\n") ]

  let wireDrawer =
    [ if model.Wire <> "" then
        Exhibit.wireDrawerTree "pn-wire" "The wire JSON your cell emitted – paste it into any Fuaran host" model.Wire ]

  let honesty =
    Exhibit.honestyMarkdownTree
      "px-honesty-pandas"
      "Four lines, no server"
      [ "Everything runs in your browser: real CPython and pandas via Pyodide compute over the bundled CSV, the published fuaran-ui package — installed here with micropip, the same release you get from PyPI — authors a Fuaran tree, and the F# host decodes the canonical wire and renders it. No server re-runs your script; Streamlit's model is exactly the thing this replaces."
        "Re-run with a change and the page derives the real structural tree-diff between the old tree and the new one, then shows the op ticker: the UI is patched with a handful of typed operations, not re-rendered. That is the difference between an artefact that is data and a script that re-executes."
        "Honest limits: Pyodide's cold start and heavy pandas workloads are slow in-browser, so this demo sizes its data to feel instant. Neither limit is the language's — run pip install fuaran-ui in your own environment and these same four lines author the same tree over as much data as your machine will hold."
        "The wire the cell emitted is your app – the same bytes any conformant host renders, the [one-wire-many-worlds](#/pillar/wire) thesis, authored from a notebook." ]

  Exhibit.frameTree
    "pandas"
    "The Pandas Dashboard"
    (Exhibit.ledeTree
      "px-lede-pandas"
      "A data scientist types a few lines of Python. A live, interactive dashboard appears beside the cell – no JavaScript written, and no server running.")
    ([ Fuaran.gridLayoutTemplated
         "pn-split"
         "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))"
         { Defaults.gridLayout with
             Children = [ cellPane; renderedPane ] } ]
     @ ticker
     @ wireDrawer)
    honesty

let private componentSpec: Component<string, Model, Msg, NoEffect, PandasResource, TreeView<Msg>> =
  { Init = (fun flags -> init flags)
    Update = (fun _ msg model -> update msg model)
    Resources = resources
    View = fun model -> TreeView.ofTree (pageView model) }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun (_: NoEffect) -> invalidOp "the page performs no effects") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
