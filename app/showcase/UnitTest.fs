module Fuaran.Showcase.UnitTest

// ============================================================================
//  Unit-Test Your UI – assertions against the living interface. Pillar: "the
//  machine can see the UI".
//
//  A small channel dashboard renders beside a live assertion suite. Every
//  assertion is a genuine structural read over the SAME typed `Node<unit>` tree
//  that renders – nodeExists / childrenCount / stateBehaviour(OnEmpty) /
//  simulate-dispatches – plus one geometric assertion fed by the shipped
//  LayoutObserver over a real phone-width probe. The suite re-runs on every
//  change with a genuine wall-clock latency badge (`performance.now`).
//
//  Break-it toggles mutate the app (empty the grid, remove a node, kill the
//  button's action, jam the grid wide, strip the empty-state) and the matching
//  assertion goes red with a real reason + a "did you mean" hint. The theme flip
//  restyles the whole app and every assertion stays green – because they read
//  structure, not pixels: the tests never saw a colour.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.LayoutObserver

module LFlags = Fuaran.UI.LayoutObserver.Flags

[<Emit("performance.now()")>]
let private perfNow () : float = jsNative

let private idOf (n: Node<unit>) : string = n.Id

// ─── The app under test – a channel dashboard, mutated per the break toggles ─

type private Breaks =
  { EmptyGrid: bool
    NoKpi: bool
    DeadBtn: bool
    JamWide: bool
    NoOnEmpty: bool }

let private noBreaks =
  { EmptyGrid = false
    NoKpi = false
    DeadBtn = false
    JamWide = false
    NoOnEmpty = false }

let private channelCard (id: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private gridNode (b: Breaks) : Node<unit> =
  let cells =
    if b.EmptyGrid then
      []
    else
      [ channelCard "ch-organic" "Organic" "4,120"
        channelCard "ch-paid" "Paid" "2,880"
        channelCard "ch-social" "Social" "1,540"
        channelCard "ch-email" "Email" "980" ]

  let template =
    if b.JamWide then
      "repeat(4, minmax(220px, 1fr))"
    else
      "repeat(auto-fit, minmax(120px, 1fr))"

  let grid =
    Fuaran.box
      "channel-grid"
      { Defaults.box with
          Layout = LayoutMode.Grid(4, Some template, Some 10)
          Role = BoxRole.Group
          Children = cells }

  // Override the node's typed state behaviour – an OnEmpty slot the machine can
  // assert on (present unless the NoOnEmpty break strips it).
  let state = grid.State |> Option.defaultValue Defaults.stateBehaviour

  { grid with
      State =
        Some
          { state with
              OnEmpty =
                if b.NoOnEmpty then
                  None
                else
                  Some(Fuaran.markdown "channel-grid-empty" "_No channels yet._") } }

/// The app with its refresh button's live action given: the asserted tree
/// carries the real navigation, the drawn one holds it (see `drawnTree`).
let private appTreeWith (refresh: Action<unit>) (b: Breaks) : Node<unit> =
  Fuaran.box
    "app-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Channel performance")
        Children =
          [ (if b.NoKpi then
               Fuaran.markdown "app-note" "_(revenue removed)_"
             else
               channelCard "revenue-kpi" "Revenue" "£128k")
            gridNode b
            Fuaran.primaryButton
              "refresh-btn"
              { Defaults.button with
                  Label = TextSource.Literal "Refresh"
                  OnClick = (if b.DeadBtn then Action.Chain [] else refresh) } ] }

/// The app the suite asserts on.
let private appTree (b: Breaks) : Node<unit> =
  appTreeWith (Action.navigate "channels/refresh") b

/// The app as drawn. Its refresh is held on display: under the site's runtime
/// a navigation would steer the whole page, so the drawn button dispatches
/// nothing of the page's. The suite never reads this tree.
let private drawnTree (b: Breaks) : Node<unit> = appTreeWith (Action.dispatch ()) b

// ─── Structural reads over the typed tree (the same tree that renders) ────────

let rec private childrenOf (n: Node<unit>) : Node<unit> list =
  match n.Kind with
  | NodeKind.Box s -> s.Children
  | _ -> []

let rec private flatten (n: Node<unit>) : Node<unit> list =
  n :: (childrenOf n |> List.collect flatten)

let private findById (tree: Node<unit>) (id: string) : Node<unit> option =
  flatten tree |> List.tryFind (fun n -> idOf n = id)

let rec private dispatches (a: Action<unit>) : bool =
  match a with
  | Action.Chain xs -> List.exists dispatches xs
  | _ -> true

let private buttonDispatches (tree: Node<unit>) (id: string) : bool option =
  findById tree id
  |> Option.bind (fun n ->
    match n.Kind with
    | NodeKind.Button s -> Some(dispatches s.OnClick)
    | _ -> None)

let private allIds (tree: Node<unit>) : string list = flatten tree |> List.map idOf

// ─── Geometric read – the shipped LayoutObserver over a phone-width probe ─────

[<Emit("(function(){var el=document.querySelector('[data-ut-probe] .fuaran-layout-grid');if(!el)return null;var cs=getComputedStyle(el);var r=el.getBoundingClientRect();return {scrollW:el.scrollWidth,clientW:el.clientWidth,ox:cs.overflowX,w:r.width,h:r.height};})()")>]
let private probeGrid () : obj = jsNative

/// Real overflow flag from the shipped derivation, or None if the probe is absent.
let private probeOverflow () : bool option =
  let g = probeGrid ()

  if isNull (box g) then
    None
  else
    let scrollW: float = g?scrollW
    let clientW: float = g?clientW
    let ox: string = g?ox
    let w: float = g?w
    let h: float = g?h

    let input =
      { LFlags.LayoutInput.empty w h with
          ScrollWidth = Some scrollW
          ClientWidth = Some clientW
          OverflowX = Some ox }

    LFlags.derive LayoutObserverOptions.defaults input
    |> List.exists (fun f ->
      match f with
      | LayoutFlag.OverflowHorizontal -> true
      | _ -> false)
    |> Some

// ─── Assertions – each runs against a context (tree + probed overflow) ────────

type private Ctx =
  { Tree: Node<unit>
    Overflow: bool option }

type private AssertResult =
  { Ok: bool
    Detail: string
    Hint: string option }

type private Assertion =
  { Name: string
    Run: Ctx -> AssertResult }

let private ok (detail: string) : AssertResult =
  { Ok = true
    Detail = detail
    Hint = None }

let private fail (detail: string) (hint: string option) : AssertResult =
  { Ok = false
    Detail = detail
    Hint = hint }

let private aNodeExists (id: string) : Assertion =
  { Name = sprintf "nodeExists \"%s\"" id
    Run =
      fun ctx ->
        match findById ctx.Tree id with
        | Some _ -> ok "found"
        | None ->
          let near =
            allIds ctx.Tree |> List.filter (fun x -> x <> "app-root") |> List.truncate 5

          fail (sprintf "no node with id \"%s\"" id) (Some("did you mean: " + String.concat ", " near)) }

let private aChildrenCount (id: string) (n: int) : Assertion =
  { Name = sprintf "childrenCount \"%s\" >= %d" id n
    Run =
      fun ctx ->
        match findById ctx.Tree id with
        | None -> fail (sprintf "no node with id \"%s\"" id) None
        | Some node ->
          let c = childrenOf node |> List.length

          if c >= n then
            ok (sprintf "count = %d" c)
          else
            fail
              (sprintf "count = %d (expected >= %d)" c n)
              (Some "the grid's children resolved empty – check its data source") }

let private aHasOnEmpty (id: string) : Assertion =
  { Name = sprintf "stateBehaviour \"%s\" has OnEmpty" id
    Run =
      fun ctx ->
        match findById ctx.Tree id with
        | None -> fail (sprintf "no node with id \"%s\"" id) None
        | Some node ->
          if node.State |> Option.bind _.OnEmpty |> Option.isSome then
            ok "OnEmpty present"
          else
            fail "no OnEmpty state" (Some "add an OnEmpty slot so the empty case renders") }

let private aFitsAtPhone (id: string) : Assertion =
  { Name = sprintf "no OverflowHorizontal \"%s\" @ 375px" id
    Run =
      fun ctx ->
        match ctx.Overflow with
        | None -> fail "geometry not measured yet" None
        | Some false -> ok "fits at phone width"
        | Some true ->
          fail
            "OverflowHorizontal at 375px"
            (Some "the fixed-width tracks don't fit a phone – use auto-fit / fewer columns") }

let private aSimulateDispatches (id: string) : Assertion =
  { Name = sprintf "afterSimulate click \"%s\" → dispatches" id
    Run =
      fun ctx ->
        match buttonDispatches ctx.Tree id with
        | Some true -> ok "action dispatches"
        | Some false ->
          fail "InteractionNoOp – the action is an empty chain" (Some "wire the button's onClick to a real action")
        | None -> fail (sprintf "no button with id \"%s\"" id) None }

let private defaultSuite: Assertion list =
  [ aNodeExists "revenue-kpi"
    aChildrenCount "channel-grid" 3
    aHasOnEmpty "channel-grid"
    aFitsAtPhone "channel-grid"
    aSimulateDispatches "refresh-btn" ]

// ─── A distinct theme for the "tests never saw a pixel" beat ─────────────────

/// The flip restyles the app under test through a container-scoped override of
/// the brand tone and the raised surface, each pointed at another site token.
let private altTheme: (string * string) list =
  [ "--fuaran-tone-brand-bg", "var(--fuaran-color-critical)"
    "--fuaran-tone-brand-fg", "var(--fuaran-color-accent-ink)"
    "--fuaran-tone-brand-solid-bg", "var(--fuaran-color-critical)"
    "--fuaran-tone-brand-on-solid", "var(--fuaran-color-accent-ink)"
    "--fuaran-color-elevated", "var(--fuaran-color-panel)" ]

// ─── The page ────────────────────────────────────────────────────────────────

type private Model =
  {
    Breaks: Breaks
    Themed: bool
    Overflow: bool option
    Results: (string * AssertResult) list
    LatencyUs: float
    /// The composed assertions, as (kind, node) pairs – built at run time.
    UserAsserts: (string * string) list
    EditKind: string
    EditNode: string
    Run: int
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Flip of breakName: string
  | ToggleTheme
  | SetEditKind of string
  | SetEditNode of string
  | Add
  | ClearAdded
  | SuiteRan of run: int * overflow: bool option * results: (string * AssertResult) list * latencyUs: float
  | NoOp

[<RequireQualifiedAccess>]
type private UtEffect =
  /// Measure the phone-width probe once it has painted, then run the suite
  /// against it with a genuine timer.
  | RunSuite of run: int * Breaks * userAsserts: (string * string) list

// Two animation frames: the probe has committed and been laid out.
[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

/// A composed assertion, from the editor's kind and node.
let private assertionOf (kind: string, node: string) : Assertion =
  match kind with
  | "childrenCount" -> aChildrenCount node 3
  | "hasOnEmpty" -> aHasOnEmpty node
  | _ -> aNodeExists node

let private handle (eff: UtEffect) : Handled<Msg> =
  match eff with
  | UtEffect.RunSuite(run, breaks, userAsserts) ->
    { Invocation =
        { Kind = "unit-test/run-suite"
          Args = Some(string run)
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            afterPaint (fun () ->
              let ov = probeOverflow ()

              let ctx = { Tree = appTree breaks; Overflow = ov }

              let t0 = perfNow ()
              let suite = defaultSuite @ List.map assertionOf userAsserts
              let rs = suite |> List.map (fun a -> a.Name, a.Run ctx)
              let t1 = perfNow ()
              deliver "ran" (Msg.SuiteRan(run, ov, rs, (t1 - t0) * 1000.0)))) }

/// Every change to the app or the suite re-runs it.
let private rerun (model: Model) : Model * Step<Msg, UtEffect> list =
  let run = model.Run + 1
  { model with Run = run }, [ Do(UtEffect.RunSuite(run, model.Breaks, model.UserAsserts)) ]

/// Flip one break toggle, by its control's name.
let private flip (name: string) (b: Breaks) : Breaks =
  match name with
  | "empty-grid" -> { b with EmptyGrid = not b.EmptyGrid }
  | "no-kpi" -> { b with NoKpi = not b.NoKpi }
  | "dead-btn" -> { b with DeadBtn = not b.DeadBtn }
  | "jam-wide" -> { b with JamWide = not b.JamWide }
  | "no-on-empty" -> { b with NoOnEmpty = not b.NoOnEmpty }
  | _ -> b

let private init (_flags: string) : Model * Step<Msg, UtEffect> list =
  rerun
    { Breaks = noBreaks
      Themed = false
      Overflow = None
      Results = []
      LatencyUs = 0.0
      UserAsserts = []
      EditKind = "nodeExists"
      EditNode = "revenue-kpi"
      Run = 0 }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, UtEffect> list =
  match msg with
  | Msg.Flip name ->
    rerun
      { model with
          Breaks = flip name model.Breaks }
  | Msg.ToggleTheme -> { model with Themed = not model.Themed }, []
  | Msg.SetEditKind k -> { model with EditKind = k }, []
  | Msg.SetEditNode n -> { model with EditNode = n }, []
  | Msg.Add ->
    rerun
      { model with
          UserAsserts = model.UserAsserts @ [ model.EditKind, model.EditNode ] }
  | Msg.ClearAdded -> rerun { model with UserAsserts = [] }
  | Msg.SuiteRan(run, ov, rs, us) when run = model.Run ->
    { model with
        Overflow = ov
        Results = rs
        LatencyUs = us },
    []
  | Msg.SuiteRan _
  | Msg.NoOp -> model, []

let private options (pairs: (string * string) list) : SelectOption list =
  pairs
  |> List.map (fun (value, label) ->
    ({ Value = value
       Label = TextSource.Literal label }
    : SelectOption))

let private button (id: string) make (label: string) (msg: Msg) : Node<Msg> =
  make
    id
    { Defaults.button<Msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children = children }

// Offscreen phone-width probe – same app, measured by the layout observer.
let private probe (model: Model) : Node<Msg> =
  Fuaran.box
    "ut-probe"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Group
        Children = [ drawnTree model.Breaks |> Node.mapMsg (fun () -> Msg.NoOp) ] }
  |> Node.withExtraAttribute "data-ut-probe" "true"

let private stage (model: Model) : Node<Msg> =
  let app =
    Fuaran.box
      "ut-stage"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ drawnTree model.Breaks |> Node.mapMsg (fun () -> Msg.NoOp) ] }

  let app =
    if model.Themed then
      Fuaran.withThemeScope altTheme app
    else
      app

  Exhibit.panelTree
    "ut-app-col"
    "The app under test"
    ""
    [ app
      row
        "ut-theme-row"
        [ button
            "ut-theme-btn"
            Fuaran.secondaryButton
            (if model.Themed then "Reset the theme" else "Flip the theme")
            Msg.ToggleTheme
          Fuaran.markdown
            "ut-theme-note"
            "Restyle the whole app – the suite stays green. These tests never saw a pixel."
          |> Node.withRole StyleRole.Caption ] ]

let private suitePanel (model: Model) : Node<Msg> =
  let passCount = model.Results |> List.filter (fun (_, r) -> r.Ok) |> List.length
  let total = List.length model.Results
  let allGreen = total > 0 && passCount = total

  let verdict (r: AssertResult) : string =
    match r.Hint with
    | Some h when not r.Ok -> r.Detail + " → " + h
    | _ -> r.Detail

  Exhibit.panelTree
    "ut-suite"
    (sprintf "%d / %d passing" passCount total)
    ""
    [ row
        "ut-suite-head"
        [ Fuaran.badge "ut-suite-dot" { Label = TextSource.Literal(if allGreen then "all green" else "failing") }
          |> Node.withTone (
            if allGreen then
              ToneVariant.Success
            else
              ToneVariant.Critical
          )
          Fuaran.badge
            "ut-latency"
            { Label = TextSource.Literal(sprintf "%.2f ms · under the 50 ms bar" (model.LatencyUs / 1000.0)) }
          |> Node.withTone (
            if model.LatencyUs < 50000.0 then
              ToneVariant.Success
            else
              ToneVariant.Warning
          ) ]
      Fuaran.tableWithColumns
        "ut-assert-list"
        [ TableColumn.tonedPill "" (Map [ "✓", ToneVariant.Success; "✗", ToneVariant.Critical ]) ToneVariant.Default
          TableColumn.text "assertion"
          TableColumn.text "result" ]
        { Defaults.table<Msg> with
            Headers = [ ""; "assertion"; "result" ] |> List.map TextSource.Literal
            Rows =
              [ for name, r in model.Results ->
                  [ TextSource.Literal(if r.Ok then "✓" else "✗")
                    TextSource.Literal name
                    TextSource.Literal(verdict r) ] ] } ]

let private editor (model: Model) : Node<Msg> =
  let nodeChoices =
    allIds (appTree model.Breaks) |> List.filter (fun x -> x <> "app-root")

  Exhibit.panelTree
    "ut-editor"
    "Compose an assertion"
    ""
    [ Fuaran.filters
        "ut-editor-fields"
        [ { Name = "kind"
            Label = TextSource.Literal "Assertion"
            Kind =
              FormFieldKind.choiceControl (
                Binding.Static(
                  Some(
                    options
                      [ "nodeExists", "nodeExists"
                        "childrenCount", "childrenCount ≥ 3"
                        "hasOnEmpty", "has OnEmpty" ]
                  )
                ),
                Binding.Static(Some model.EditKind),
                Option.defaultValue model.EditKind >> Msg.SetEditKind >> Action.dispatch
              ) }
          { Name = "node"
            Label = TextSource.Literal "Node"
            Kind =
              FormFieldKind.choiceControl (
                Binding.Static(Some(options [ for id in nodeChoices -> id, id ])),
                Binding.Static(Some model.EditNode),
                Option.defaultValue model.EditNode >> Msg.SetEditNode >> Action.dispatch
              ) } ]
      row
        "ut-editor-actions"
        [ yield button "ut-add-btn" Fuaran.secondaryButton "Add" Msg.Add
          if not (List.isEmpty model.UserAsserts) then
            yield button "ut-clear-btn" Fuaran.tertiaryButton "Clear added" Msg.ClearAdded ] ]

let private breakRow (model: Model) : Node<Msg> =
  let b = model.Breaks

  let toggle (name: string) (label: string) (isOn: bool) : Node<Msg> =
    button ("ut-break-" + name) Fuaran.secondaryButton label (Msg.Flip name)
    |> Node.withExtraAttribute "aria-pressed" (if isOn then "true" else "false")
    |> Exhibit.part (if isOn then "critical-outline" else "ut-break")

  Exhibit.sectionTree
    "ut-break-block"
    "Break it"
    [ row
        "ut-breaks"
        [ toggle "empty-grid" "Empty the grid" b.EmptyGrid
          toggle "no-kpi" "Remove the revenue node" b.NoKpi
          toggle "dead-btn" "Kill the button action" b.DeadBtn
          toggle "jam-wide" "Jam the grid wide" b.JamWide
          toggle "no-on-empty" "Strip the empty-state" b.NoOnEmpty ] ]

// The screenshot-diff contrast (a labelled illustration – we don't build a real
// one to lose to it).
let private contrastMock: Node<Msg> =
  Exhibit.panelTree
    "ut-mock"
    "Illustration – the screenshot-diff way"
    "A pixel comparison false-fails the moment you re-theme. The structural suite above ignores the repaint – it asserts what the UI IS, not how it looks."
    [ row
        "ut-mock-body"
        [ Fuaran.badge "ut-mock-a" { Label = TextSource.Literal "before" }
          |> Node.withTone ToneVariant.Brand
          Fuaran.text "ut-mock-arrow" "→"
          Fuaran.badge "ut-mock-b" { Label = TextSource.Literal "re-themed" }
          |> Node.withTone ToneVariant.Critical
          Fuaran.badge "ut-mock-verdict" { Label = TextSource.Literal "pixel-diff: 41,208 px changed → FAIL" }
          |> Node.withTone ToneVariant.Critical ] ]

let private honestyNotes: string list =
  [ "Every assertion is a real structural read over the same typed tree that renders: node existence, child counts, the typed OnEmpty state slot, and whether a simulated click would dispatch – plus one geometric check fed by the shipped layout observer over a real phone-width probe."
    "The latency is a genuine wall-clock measurement of the run – structural assertions cost microseconds, which is the whole economic argument: verifying generated UI this way is effectively free."
    "Break the app and the exact assertion goes red with a real reason and a hint; re-theme it and every assertion stays green. The tests read structure, not pixels – the screenshot-diff illustration shows the alternative that can't tell a re-theme from a regression."
    "The app's Refresh button is held on display: its navigation is what the suite asserts on, but pressing it here dispatches nothing, so the exhibit cannot steer the page."
    "This is the practitioner's answer to \"how do you trust generated UI?\" – you assert against it, like code. Same lens as [the machine-can-see-the-UI](#/pillar/machine) story across the site." ]

let private view (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "ut"
    "Unit-Test Your UI"
    (Exhibit.ledeTree
      "px-lede-ut"
      "Write an assertion; it runs against the living interface in microseconds. Break the app and watch it catch you – then restyle the whole thing and every test stays green, because they test structure, not pixels.")
    [ probe model
      Fuaran.gridLayoutTemplated
        "ut-split"
        "repeat(auto-fit, minmax(min(100%, 24rem), 1fr))"
        { Defaults.gridLayout<Msg> with
            Children =
              [ stage model
                Fuaran.box
                  "ut-side"
                  { Defaults.box<Msg> with
                      Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
                      Role = BoxRole.Group
                      Children = [ suitePanel model; editor model ] } ] }
      |> Exhibit.part "ut-split"
      breakRow model
      contrastMock ]
    (Exhibit.honestyMarkdownTree "px-honesty-ut" "Assertions against the living UI" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, UtEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
