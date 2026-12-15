module Fuaran.Live.RunStats

// ============================================================================
//  The run counters (Phase 2078): a child component of the playground.
//
//  What one run and the whole session have cost so far — calls, tokens, an
//  indicative dollar figure, and the elapsed clock — and the status bar that
//  shows them. A `Fuaran.MVU` component: its own model, its messages, a pure
//  `update` that returns its effects as values, a `handle` that performs them,
//  and a `Node` view.
//
//  The clock is a chain of one-second waits, each stamped with the run's epoch.
//  A tick is dropped when its epoch is not the current one (a later run began,
//  or the conversation was cleared) or when no run is in flight, so a tick left
//  pending across a run's end never starts a second chain.
//
//  Whether a run is in flight is the page's fact (the agent loop's), so the page
//  hands it to `update` and to the status bar rather than this model keeping a
//  second copy of it.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types

type Model =
  {
    /// This run's token counts and latest call number, zeroed as each run
    /// begins. In and out are kept apart because output tokens price higher.
    RunTokensIn: int
    RunTokensOut: int
    RunIteration: int
    /// Every run's tokens, across the session.
    SessionTokens: int
    /// Indicative session spend in USD, priced per call at that call's model.
    /// `SessionCostKnown` drops to false once any call ran a model the price
    /// table does not know, and the bar then omits the session cost.
    SessionCostUsd: float
    SessionCostKnown: bool
    /// Elapsed seconds of the current or most recent run.
    Elapsed: int
    /// Moves as each run begins and as the conversation is cleared; a tick
    /// carries the epoch that scheduled it.
    RunEpoch: int
  }

let init: Model =
  { RunTokensIn = 0
    RunTokensOut = 0
    RunIteration = 0
    SessionTokens = 0
    SessionCostUsd = 0.0
    SessionCostKnown = true
    Elapsed = 0
    RunEpoch = 0 }

[<RequireQualifiedAccess>]
type Msg =
  /// A run begins: a new epoch, this run's counters zeroed, the clock started.
  | Begin
  /// A model call reported its usage, at the model it ran.
  | Called of iteration: int * tokensIn: int * tokensOut: int * modelId: string
  /// One second of the run with this epoch has passed.
  | Tick of epoch: int
  /// The conversation was cleared: every counter zeroed, the epoch moved.
  | Clear
  /// The status bar's Stop.
  | Stop

[<RequireQualifiedAccess>]
type Effect =
  /// Wait a second, then tick the run with this epoch.
  | Wait of epoch: int
  /// The page stops the run in flight (an up-call: the run is the page's).
  | Stop

/// Fold a message. `running` is whether a run is in flight now.
let update (running: bool) (msg: Msg) (model: Model) : Model * Step<Msg, Effect> list =
  match msg with
  | Msg.Begin ->
    let epoch = model.RunEpoch + 1

    { model with
        RunEpoch = epoch
        RunTokensIn = 0
        RunTokensOut = 0
        RunIteration = 0
        Elapsed = 0 },
    [ Do(Effect.Wait epoch) ]
  | Msg.Called(iteration, tIn, tOut, modelId) ->
    let callCost = Byok.estimateCostUsd modelId tIn tOut

    { model with
        RunIteration = iteration
        RunTokensIn = model.RunTokensIn + tIn
        RunTokensOut = model.RunTokensOut + tOut
        SessionTokens = model.SessionTokens + tIn + tOut
        SessionCostUsd = model.SessionCostUsd + (callCost |> Option.defaultValue 0.0)
        SessionCostKnown = model.SessionCostKnown && callCost.IsSome },
    []
  | Msg.Tick epoch when running && epoch = model.RunEpoch ->
    { model with
        Elapsed = model.Elapsed + 1 },
    [ Do(Effect.Wait epoch) ]
  | Msg.Tick _ -> model, []
  | Msg.Clear ->
    { init with
        RunEpoch = model.RunEpoch + 1 },
    []
  | Msg.Stop -> model, [ Do Effect.Stop ]

/// Perform an effect. `Stop` is the page's to perform; reaching it here is a
/// host that lifted this component without binding its up-call, so it does
/// nothing rather than guess.
let handle (effect: Effect) : Handled<Msg> =
  match effect with
  | Effect.Wait epoch ->
    { Invocation =
        { Kind = "run-stats/wait"
          Args = Some(string epoch)
          Destination = Local }
      Perform =
        fun _ -> Reply(fun deliver -> JS.setTimeout (fun () -> deliver "elapsed" (Msg.Tick epoch)) 1000 |> ignore) }
  | Effect.Stop ->
    { Invocation =
        { Kind = "run-stats/stop"
          Args = None
          Destination = Local }
      Perform = fun _ -> Signal ignore }

/// Compact token count: 850 / 12.4k / 2.0M.
let fmtTokens (n: int) : string =
  if n >= 1_000_000 then
    sprintf "%.1fM" (float n / 1_000_000.0)
  elif n >= 1_000 then
    sprintf "%.1fk" (float n / 1_000.0)
  else
    string n

/// An indicative dollar figure: "≈$0.12", or "<$0.01" for a nonzero sliver.
let fmtUsd (c: float) : string =
  if c >= 0.005 then sprintf "≈$%.2f" c
  elif c > 0.0 then "<$0.01"
  else "≈$0.00"

/// The live status bar (Phase 328, budget-aware since Phase 115): the current
/// run's call count and token tally against the hard budget, an indicative run
/// cost, the session total, the elapsed clock, and — while a run is in flight —
/// the running mark and Stop. Drawn before the first prompt too, so the caps
/// are visible up front. `modelId` prices the run.
let statusBar (running: bool) (modelId: string) (model: Model) : Node<Msg> =
  let budget = Agent.defaultBudget
  let runTokens = model.RunTokensIn + model.RunTokensOut

  let runCost =
    match Byok.estimateCostUsd modelId model.RunTokensIn model.RunTokensOut with
    | Some c when runTokens > 0 -> " · " + fmtUsd c
    | _ -> ""

  let sessionCost =
    if model.SessionCostKnown && model.SessionTokens > 0 then
      " · " + fmtUsd model.SessionCostUsd
    else
      ""

  let item (id: string) (text: string) =
    Fuaran.text ("fl-status-" + id) text |> Node.withRole StyleRole.Caption

  Fuaran.box
    "fl-status"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 12)
        Children =
          [ item "calls" (sprintf "call %d/%d" model.RunIteration budget.MaxIterations)
            item "run" (sprintf "run %s / %s tokens%s" (fmtTokens runTokens) (fmtTokens budget.MaxTokens) runCost)
            item "session" (sprintf "session %s tokens%s" (fmtTokens model.SessionTokens) sessionCost)
            item "elapsed" (sprintf "%ds" model.Elapsed)
            if running then
              Fuaran.text "fl-status-live" "● running"
              |> Node.withRole StyleRole.Caption
              |> Node.withTone ToneVariant.Brand
              |> Node.withEmphasis Emphasis.Loud

              Fuaran.secondaryButton
                "fl-status-stop"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "◼ Stop"
                    OnClick = Action.dispatch Msg.Stop } ] }
