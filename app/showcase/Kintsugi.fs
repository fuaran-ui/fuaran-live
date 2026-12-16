module Fuaran.Showcase.Kintsugi

// ============================================================================
//  Kintsugi – the self-healing app. Pillar: "the machine can see the UI".
//
//  A healthy little orders dashboard renders beside a "senses" panel: four
//  structural checks the machine runs over the rendered tree – grid rows, a
//  live action, colour contrast, horizontal fit. Sabotage buttons each inject
//  ONE real fault (empty the grid's data, kill a button's action, force an
//  off-palette colour, jam the grid too wide); the matching sense lights red
//  with the TYPED signal – a real StyleObserver ContrastBelowAA flag, a real
//  LayoutObserver OverflowHorizontal flag, a missing row count, the renderer's
//  own unwired-button marker. No screenshot is taken.
//
//  Heal replays a recorded repair session (the keyless reliability floor):
//  it streams the machine's introspection calls, its diagnosis, and the
//  corrective op, then re-runs the senses – which go green for real, because
//  they read the repaired structure, not a promise.
//
//  The view is a pure tree. The senses are a command: after the stage paints,
//  `readSenses` measures it and the typed result arrives as a message. The
//  off-palette fault is a container-scoped theme override on the stage box, and
//  the heal transcript streams on a timer command.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU
open Fuaran.UI.StyleObserver
open Fuaran.UI.LayoutObserver

module SFlags = Fuaran.UI.StyleObserver.Flags
module LFlags = Fuaran.UI.LayoutObserver.Flags

// ─── The curated fault set (one per failure class, §4j) ─────────────────────

[<RequireQualifiedAccess>]
type private Fault =
  | Healthy
  | EmptyGrid // render-time: the data binding resolved empty
  | DeadButton // behavioural: the action points nowhere
  | OffPalette // style: an off-palette colour resolved illegible
  | Overflow // layout: too many columns for the space

// ─── The one app, as intent – faulted per the active sabotage ───────────────

let private cell (nid: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    nid
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (nid + "-v") value ] }

let private healthyCells: Node<unit> list =
  [ cell "k-c1" "Acme Ltd" "£4,120"
    cell "k-c2" "Globex" "£2,880"
    cell "k-c3" "Initech" "£1,540"
    cell "k-c4" "Umbrella" "£3,300"
    cell "k-c5" "Soylent" "£980"
    cell "k-c6" "Stark" "£6,750" ]

let private gridNode (fault: Fault) : Node<unit> =
  let cells, template =
    match fault with
    | Fault.EmptyGrid -> [], None
    | Fault.Overflow -> healthyCells, Some "repeat(6, minmax(230px, 1fr))"
    | _ -> healthyCells, None

  Fuaran.box
    "k-grid"
    { Defaults.box with
        Layout = LayoutMode.Grid(3, template, Some 10)
        Role = BoxRole.Group
        Children = cells }

let private buttonAction (fault: Fault) : Action<unit> =
  match fault with
  | Fault.DeadButton -> Action.Chain [] // empty chain – clicking dispatches nothing
  | _ -> Action.navigate "orders/refresh"

/// Does this action actually dispatch anything? An empty `Chain` (or a chain of
/// only-empty chains) is a behavioural no-op – the `InteractionNoOp` shape the
/// senses read straight from the tree (`getNodeState`), independent of any
/// runtime. Every non-chain leaf dispatches (Navigate / Notify / SetState / …).
let rec private dispatches (a: Action<'msg>) : bool =
  match a with
  | Action.Chain xs -> List.exists dispatches xs
  | _ -> true

let private buttonNode (fault: Fault) : Node<unit> =
  Fuaran.primaryButton
    "k-refresh"
    { Defaults.button with
        Label = TextSource.Literal "Refresh orders"
        OnClick = buttonAction fault }

let private appTree (fault: Fault) : Node<unit> =
  Fuaran.box
    "k-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Orders")
        Children =
          [ Fuaran.callout
              "k-cta"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Top account")
                  Body = TextSource.Literal "Stark Industries is your largest account this quarter – £6,750." }
            |> Node.withTone ToneVariant.Brand
            gridNode fault
            buttonNode fault ] }

// The OffPalette fault is a theme-token fault (the AI emitted an illegible
// brand colour), not a tree fault – mirrors the per-tenant token override the
// Infinite Skins page demonstrates. It is scoped to the stage box, so only the
// app on display is faulted. Both stops are the fault's own values (the
// transcript below quotes them): the foreground the AI emitted and the surface
// it is illegible on, set together so the fault reads the same in either site theme.
let private themeScopeFor (fault: Fault) : (string * string) list =
  match fault with
  | Fault.OffPalette -> [ "--fuaran-tone-brand-fg", "#e8ecf5"; "--fuaran-tone-brand-bg", "#eff6ff" ]
  | _ -> []

// ─── The senses – structural reads + the shipped observer derivations ───────

// Called only from the senses command, after the stage has painted.
let private readSenses: unit -> obj = import "readSenses" "./kintsugi-senses.ts"

[<RequireQualifiedAccess>]
type private SenseId =
  | Rows
  | Action
  | Contrast
  | Fit

type private Sense =
  { Id: SenseId
    Label: string
    Ok: bool
    Signal: string } // the typed signal shown when red

/// Run all four senses over the current rendered DOM. The contrast + fit senses
/// feed real computed evidence into the SHIPPED StyleObserver / LayoutObserver
/// flag derivations; the rows + action senses read structural facts directly.
let private runSenses (fault: Fault) : Sense list =
  let s = readSenses ()

  let gridCells: int = s?gridCells
  // The behavioural sense introspects the button's action in the tree – the
  // renderer's `fuaran-button-unwired` DOM marker can't be used here: it fires
  // for ANY runtime-routed action in this runtime-less static render.
  let actionLive = dispatches (buttonAction fault)

  // Style: derive ContrastBelowAA / InvisibleText from every text node's real
  // computed colours (the manifest-free Phase-144 derivation).
  let styleInputs: obj array = s?styleInputs

  let contrastFlag =
    styleInputs
    |> Array.tryPick (fun o ->
      let fg = ContrastReadBack.toRgba (o?fg)

      let layers =
        (o?bgLayers: obj array) |> Array.toList |> List.map ContrastReadBack.toRgba

      let input: SFlags.StyleInput =
        { Foreground = fg
          BackgroundLayers = layers
          FontFamily = None
          EmittedTone = None }

      SFlags.derive StyleObserverOptions.defaults input
      |> List.tryPick (fun f ->
        match f with
        | StyleFlag.ContrastBelowAA r -> Some(sprintf "ContrastBelowAA – %.2f:1" r)
        | StyleFlag.InvisibleText r -> Some(sprintf "InvisibleText – %.2f:1" r)
        | _ -> None))

  // Layout: derive OverflowHorizontal from the stage's real geometry.
  let stage = s?stage
  let sw: float = stage?scrollW
  let cw: float = stage?clientW
  let ox: string = stage?overflowX
  let w: float = stage?w
  let h: float = stage?h

  let layoutInput =
    { LFlags.LayoutInput.empty w h with
        ScrollWidth = Some sw
        ClientWidth = Some cw
        OverflowX = Some ox }

  let overflowFlag =
    LFlags.derive LayoutObserverOptions.defaults layoutInput
    |> List.tryPick (fun f ->
      match f with
      | LayoutFlag.OverflowHorizontal -> Some "OverflowHorizontal"
      | _ -> None)

  [ { Id = SenseId.Rows
      Label = "grid renders rows"
      Ok = gridCells > 0
      Signal = sprintf "assertion grid.rowCount > 0 failed – rowCount = %d" gridCells }
    { Id = SenseId.Action
      Label = "button action is live"
      Ok = actionLive
      Signal = "InteractionNoOp – “Refresh orders” dispatches nothing (empty action chain)" }
    { Id = SenseId.Contrast
      Label = "text meets WCAG AA"
      Ok = Option.isNone contrastFlag
      Signal = defaultArg contrastFlag "" }
    { Id = SenseId.Fit
      Label = "layout fits its width"
      Ok = Option.isNone overflowFlag
      Signal = defaultArg overflowFlag "" } ]

// ─── The recorded heal transcript (one per fault) ───────────────────────────

[<RequireQualifiedAccess>]
type private StepKind =
  | Call
  | Result
  | Diagnose
  | Op
  | Verify

type private HealStep = { Kind: StepKind; Text: string }

let private healScript (fault: Fault) : HealStep list =
  match fault with
  | Fault.EmptyGrid ->
    [ { Kind = StepKind.Call
        Text = "fuaran.runEvalAssertions()" }
      { Kind = StepKind.Result
        Text = "{ \"grid.rowCount > 0\": FAILED, rowCount: 0 }" }
      { Kind = StepKind.Call
        Text = "fuaran.getNodeState(\"k-grid\")" }
      { Kind = StepKind.Result
        Text = "{ rows: [], source: \"orders/empty\" }" }
      { Kind = StepKind.Diagnose
        Text = "The grid's data binding resolves to an empty set – its source was cleared." }
      { Kind = StepKind.Op
        Text = "SetBinding k-grid.source → \"orders/recent\"" }
      { Kind = StepKind.Verify
        Text = "runEvalAssertions() → grid.rowCount = 6 ✓" } ]
  | Fault.DeadButton ->
    [ { Kind = StepKind.Call
        Text = "fuaran.simulateInteraction(\"k-refresh\", click)" }
      { Kind = StepKind.Result
        Text = "{ flag: \"InteractionNoOp\", dispatched: null }" }
      { Kind = StepKind.Call
        Text = "fuaran.getNodeState(\"k-refresh\")" }
      { Kind = StepKind.Result
        Text = "{ onClick: Chain [] (no wire-survivable leg) }" }
      { Kind = StepKind.Diagnose
        Text = "The button's action is an empty chain – clicking it dispatches nothing." }
      { Kind = StepKind.Op
        Text = "SetAction k-refresh.onClick → Navigate \"orders/refresh\"" }
      { Kind = StepKind.Verify
        Text = "simulateInteraction() → dispatched ✓" } ]
  | Fault.OffPalette ->
    [ { Kind = StepKind.Call
        Text = "fuaran.inspectStyle(\"k-cta\")" }
      { Kind = StepKind.Result
        Text = "{ flag: \"ContrastBelowAA\", fg: #e8ecf5, bg: #eff6ff }" }
      { Kind = StepKind.Diagnose
        Text = "The brand foreground token resolves nearly the same colour as its surface – the text is illegible." }
      { Kind = StepKind.Op
        Text = "SetToken tone.brand.fg → #1d4ed8" }
      { Kind = StepKind.Verify
        Text = "inspectStyle() → contrast 8.6:1 ✓" } ]
  | Fault.Overflow ->
    [ { Kind = StepKind.Call
        Text = "fuaran.inspectLayout(\"k-grid\")" }
      { Kind = StepKind.Result
        Text = "{ flag: \"OverflowHorizontal\", scrollWidth: 900, clientWidth: 420 }" }
      { Kind = StepKind.Diagnose
        Text = "Six fixed-min columns don't fit the panel – the grid overflows its container." }
      { Kind = StepKind.Op
        Text = "SetLayout k-grid.columns → 3 (auto-fit)" }
      { Kind = StepKind.Verify
        Text = "inspectLayout() → fits ✓" } ]
  | Fault.Healthy -> []

// ─── View helpers ───────────────────────────────────────────────────────────

let private sabotageLabel (fault: Fault) : string =
  match fault with
  | Fault.EmptyGrid -> "Empty the grid’s data"
  | Fault.DeadButton -> "Kill the button’s action"
  | Fault.OffPalette -> "Set an off-palette colour"
  | Fault.Overflow -> "Jam the grid too wide"
  | Fault.Healthy -> "Reset"

let private faultKey (fault: Fault) : string =
  match fault with
  | Fault.EmptyGrid -> "empty-grid"
  | Fault.DeadButton -> "dead-button"
  | Fault.OffPalette -> "off-palette"
  | Fault.Overflow -> "overflow"
  | Fault.Healthy -> "healthy"

let private sabotages =
  [ Fault.EmptyGrid; Fault.DeadButton; Fault.OffPalette; Fault.Overflow ]

let private stepTone (k: StepKind) : ToneVariant =
  match k with
  | StepKind.Call -> ToneVariant.Info
  | StepKind.Result -> ToneVariant.Subdued
  | StepKind.Diagnose -> ToneVariant.Warning
  | StepKind.Op -> ToneVariant.Brand
  | StepKind.Verify -> ToneVariant.Success

let private stepTag (k: StepKind) : string =
  match k with
  | StepKind.Call -> "call"
  | StepKind.Result -> "result"
  | StepKind.Diagnose -> "diagnose"
  | StepKind.Op -> "op"
  | StepKind.Verify -> "verify"

// ─── The page ────────────────────────────────────────────────────────────────

type private Model =
  {
    Fault: Fault
    /// The senses as last read from the painted stage; empty until the first read.
    Senses: Sense list
    HealLog: HealStep list
    Healing: bool
    /// Bumped on every sabotage, reset and heal, so a stale timer answer is dropped.
    Run: int
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Sabotage of Fault
  | Reset
  | Heal
  | HealTick of run: int * shown: int
  | SensesRead of Fault * Sense list
  | NoOp

[<RequireQualifiedAccess>]
type private KintsugiEffect =
  /// Measure the stage once it has painted the given fault.
  | ReadSenses of Fault
  /// The heal transcript's next beat.
  | HealBeat of run: int * shown: int

/// The pause between two beats of the replayed heal transcript.
[<Literal>]
let private BeatMs = 420

/// The attribute that marks the stage, which `readSenses` measures.
[<Literal>]
let private StageAttr = "data-k-stage"

// Two animation frames: the first lands after React commits the stage, the
// second after the browser has laid it out and painted it.
[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private handle (eff: KintsugiEffect) : Handled<Msg> =
  let inv id args =
    { Kind = id
      Args = args
      Destination = Local }

  match eff with
  | KintsugiEffect.ReadSenses fault ->
    { Invocation = inv "kintsugi/read-senses" (Some(faultKey fault))
      Perform =
        fun _ -> Reply(fun deliver -> afterPaint (fun () -> deliver "read" (Msg.SensesRead(fault, runSenses fault)))) }
  | KintsugiEffect.HealBeat(run, shown) ->
    { Invocation = inv "kintsugi/heal-beat" (Some(string shown))
      Perform =
        fun _ ->
          Reply(fun deliver ->
            JS.setTimeout (fun () -> deliver "beat" (Msg.HealTick(run, shown))) BeatMs
            |> ignore) }

let private settle (fault: Fault) (model: Model) : Model * Step<Msg, KintsugiEffect> list =
  { model with
      Fault = fault
      HealLog = []
      Healing = false
      Run = model.Run + 1 },
  [ Do(KintsugiEffect.ReadSenses fault) ]

let private init (_flags: string) : Model * Step<Msg, KintsugiEffect> list =
  settle
    Fault.Healthy
    { Fault = Fault.Healthy
      Senses = []
      HealLog = []
      Healing = false
      Run = 0 }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, KintsugiEffect> list =
  match msg with
  | Msg.Sabotage f -> settle f model
  | Msg.Reset -> settle Fault.Healthy model
  | Msg.Heal ->
    match healScript model.Fault with
    | [] -> model, []
    | _ ->
      let run = model.Run + 1

      { model with
          Healing = true
          HealLog = []
          Run = run },
      [ Do(KintsugiEffect.HealBeat(run, 1)) ]
  | Msg.HealTick(run, shown) when run = model.Run && model.Healing ->
    let script = healScript model.Fault

    if shown <= List.length script then
      // Grow the visible log one step per beat.
      { model with
          HealLog = List.truncate shown script },
      [ Do(KintsugiEffect.HealBeat(run, shown + 1)) ]
    else
      // The transcript is done: the fault clears and the senses re-read the
      // repaired stage, so the green is measured, not asserted by the script.
      { model with
          Fault = Fault.Healthy
          Healing = false },
      [ Do(KintsugiEffect.ReadSenses Fault.Healthy) ]
  | Msg.HealTick _ -> model, []
  | Msg.SensesRead(fault, senses) when fault = model.Fault -> { model with Senses = senses }, []
  | Msg.SensesRead _ -> model, []
  | Msg.NoOp -> model, []

// The app on display is an artefact, not a live dashboard: its "Refresh orders"
// navigation would steer this whole site, so the copy on display holds a live
// click. The senses read the action from the app's own tree (`buttonAction`),
// so the dead-button fault is diagnosed exactly as before.
let rec private onDisplay (n: Node<Msg>) : Node<Msg> =
  match n.Kind with
  | NodeKind.Box s ->
    { n with
        Kind =
          NodeKind.Box
            { s with
                Children = s.Children |> List.map onDisplay } }
  | NodeKind.Button b when dispatches b.OnClick ->
    { n with
        Kind =
          NodeKind.Button
            { b with
                OnClick = Action.dispatch Msg.NoOp } }
  | _ -> n

let private stage (fault: Fault) : Node<Msg> =
  Fuaran.box
    "k-stage"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Group
        Children = [ appTree fault |> Node.mapMsg (fun () -> Msg.NoOp) |> onDisplay ] }
  |> Node.withExtraAttribute StageAttr "true"
  |> Fuaran.withThemeScope (themeScopeFor fault)

let private senseRow (s: Sense) : Node<Msg> =
  let key =
    match s.Id with
    | SenseId.Rows -> "rows"
    | SenseId.Action -> "action"
    | SenseId.Contrast -> "contrast"
    | SenseId.Fit -> "fit"

  Fuaran.box
    ("k-sense-" + key)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children =
          [ yield
              Fuaran.badge ("k-sense-mark-" + key) { Label = TextSource.Literal(if s.Ok then "✓" else "✗") }
              |> Node.withTone (if s.Ok then ToneVariant.Success else ToneVariant.Critical)
              |> Exhibit.part "k-mark"
            yield Fuaran.text ("k-sense-label-" + key) s.Label
            if not s.Ok then
              yield Fuaran.markdown ("k-sense-signal-" + key) ("`" + s.Signal + "`") ] }

let private sensePanel (model: Model) : Node<Msg> =
  let broken = model.Fault <> Fault.Healthy

  Fuaran.box
    "k-senses"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Senses – read from structure, not pixels")
        Children =
          [ yield
              Fuaran.badge
                "k-senses-state"
                { Label = TextSource.Literal(if broken then "fault injected" else "healthy") }
              |> Node.withTone (if broken then ToneVariant.Critical else ToneVariant.Success)
            for s in model.Senses -> senseRow s ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private controls (model: Model) : Node<Msg> =
  let broken = model.Fault <> Fault.Healthy

  let sabotageButton (f: Fault) =
    Fuaran.secondaryButton
      ("k-sab-" + faultKey f)
      { Defaults.button with
          Label = TextSource.Literal(sabotageLabel f)
          OnClick = Action.dispatch (Msg.Sabotage f)
          Disabled =
            (if model.Healing then
               Some(Binding.Static(Some true))
             else
               None) }
    |> Exhibit.part (if model.Fault = f then "k-sab k-sab-on" else "k-sab")

  Fuaran.box
    "k-controls"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
        Role = BoxRole.Group
        Children =
          [ Fuaran.box
              "k-sabotage"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                  Role = BoxRole.Group
                  Heading = Some(TextSource.Literal "Sabotage")
                  Children = sabotages |> List.map sabotageButton }
            Fuaran.box
              "k-heal-controls"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                  Role = BoxRole.Group
                  Children =
                    [ yield
                        Fuaran.primaryButton
                          "k-heal"
                          { Defaults.button with
                              Label = TextSource.Literal(if model.Healing then "Healing…" else "Heal it")
                              OnClick = Action.dispatch Msg.Heal
                              Disabled =
                                (if not broken || model.Healing then
                                   Some(Binding.Static(Some true))
                                 else
                                   None) }
                      if broken && not model.Healing then
                        yield
                          Fuaran.tertiaryButton
                            "k-reset"
                            { Defaults.button with
                                Label = TextSource.Literal "Reset"
                                OnClick = Action.dispatch Msg.Reset } ] } ] }

let private healLogView (model: Model) : Node<Msg> list =
  if List.isEmpty model.HealLog then
    []
  else
    [ Exhibit.panelTree
        "k-heal-log"
        "Recorded healing session · replayed"
        ""
        (model.HealLog
         |> List.mapi (fun i step ->
           Fuaran.box
             (sprintf "k-step-%d" i)
             { Defaults.box with
                 Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                 Role = BoxRole.Group
                 Children =
                   [ Fuaran.badge (sprintf "k-step-tag-%d" i) { Label = TextSource.Literal(stepTag step.Kind) }
                     |> Node.withTone (stepTone step.Kind)
                     Fuaran.markdown (sprintf "k-step-text-%d" i) ("`" + step.Text + "`") ] })) ]

let private honestyNotes: string list =
  [ "Every diagnosis above is a typed signal read from the rendered tree – a failed assertion, the action read from the tree itself, a real StyleObserver contrast flag, a real LayoutObserver overflow flag. A vision model guessing at pixels can't name the exact node; structure can."
    "The heal is a recorded repair session, replayed – the keyless reliability floor. But the green at the end is not scripted: the senses re-run over the repaired structure and pass for real."
    "This is closed-loop authoring: introspect → diagnose → emit a corrective op → re-check. The same senses power the [machine-can-see-the-UI](#/pillar/machine) story across the site." ]

let private view (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "k"
    "Kintsugi"
    (Exhibit.ledeTree
      "px-lede-k"
      "Break the app on purpose. Watch the machine find the crack – from structure, not screenshots – and repair it in seconds.")
    [ yield
        Fuaran.box
          "k-split"
          { Defaults.box with
              Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
              Role = BoxRole.Group
              Children =
                [ Fuaran.box
                    "k-app-col"
                    { Defaults.box with
                        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
                        Role = BoxRole.Group
                        Heading = Some(TextSource.Literal "The app")
                        Children = [ stage model.Fault ] }
                  sensePanel model ] }
      yield controls model
      yield! healLogView model ]
    (Exhibit.honestyMarkdownTree "px-honesty-k" "No screenshots were taken" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, KintsugiEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
