module Fuaran.Showcase.Testing.BoundedProgramsProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `BoundedPrograms.fs`.
//  Imported by `test/boundedPrograms.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Program.Bounded
open Fuaran.Program.Runtime
open Fuaran.UI.Program

module BP = Fuaran.Showcase.BoundedPrograms
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module CoreActions = Fuaran.Program.Bounded.BoundedActions
module CoreEffectDenial = Fuaran.Program.Runtime.EffectDenial

/// Inspect wire round-trip decoding, static Demanded projection, closure share,
/// cascade costs, reversible classification, and mkBoundedStrict coverage.
let bpWireAndStaticContract () : string array =
  let decodeStatus =
    match BP.decodedWireTree with
    | Ok _ -> "ok"
    | Error e -> sprintf "error:%A" e.Code

  let denyAllFindings =
    match BP.denyAllStrictResult with
    | Error fs -> string fs.Length
    | Ok _ -> "0"

  let registeredStatus =
    match BP.registeredStrictResult with
    | Ok _ -> "ok"
    | Error fs -> sprintf "error:%d" fs.Length

  let stepRev = CoreActions.reversible UiWitness.witness BP.stepForwardAction
  let effRev = CoreActions.reversible UiWitness.witness BP.dispatchEffectAction

  [| decodeStatus
     BP.programWireJson
     BP.demandedWireJson
     string BP.demandedProjection.Closure.BasisPoints
     string BP.demandedProjection.Closure.Exits
     string BP.treeRenderCost
     string (Budget.actionCascadeCost BP.stepForwardAction)
     string (Budget.actionCascadeCost BP.dispatchEffectAction)
     string (Budget.actionCascadeCost BP.overCascadeAction)
     (if stepRev then "true" else "false")
     (if effRev then "true" else "false")
     denyAllFindings
     registeredStatus |]

let private stateSummary (s: BP.ProgramSession) : string =
  let st = s.Program.Store
  let step = BP.readIntKey "workflow.step" st
  let stage = BP.readTextKey "workflow.stage" "Draft" st
  let mode = BP.readTextKey "workflow.mode" "Nominal" st
  let hp = BP.readBoolKey "workflow.highPriority" st
  sprintf "%d|%s|%s|%b" step stage mode hp

/// Step forward twice through the reversible fragment (Janus Choose + Require +
/// SetState), then reverse twice through BoundedActions.runReversed, verifying
/// bit-for-bit resolved tree parity with genesis.
let bpForwardAndReverseParity () : string array =
  let s0 = BP.initSession ()
  let wire0 = CJson.encodeNode s0.Program.Resolved
  let s1 = BP.dispatchNode BP.StepForwardNodeId s0
  let s2 = BP.dispatchNode BP.StepForwardNodeId s1
  let r1 = BP.reverseLastStep s2
  let r0 = BP.reverseLastStep r1
  let wireR0 = CJson.encodeNode r0.Program.Resolved

  let invShape =
    s1.Trace
    |> List.tryHead
    |> Option.bind _.InverseShape
    |> Option.defaultValue ""

  [| stateSummary s0
     stateSummary s1
     stateSummary s2
     stateSummary r1
     stateSummary r0
     (if wireR0 = wire0 then "ok" else "mismatch")
     invShape
     string r0.Trace.Length |]

/// Exhaust the 3-effect budget and verify the 4th dispatch halts cleanly on
/// Action.Require with zero effects emitted and state untouched, plus verify
/// reversing a one-way WriteToClipboard step is honestly refused.
let bpBudgetExhaustionAndHalt () : string array =
  let s0 = BP.initSession ()
  let exhausted = BP.exhaustBudget s0
  let spent = BP.readIntKey "budget.spent" exhausted.Program.Store
  let rem = BP.readIntKey "budget.remaining" exhausted.Program.Store

  let lastTraceEffects =
    exhausted.Trace
    |> List.tryHead
    |> Option.map _.Effects.Length
    |> Option.defaultValue -1

  let afterOneEffect = BP.dispatchNode BP.DispatchEffectNodeId s0
  let revOneWay = BP.reverseLastStep afterOneEffect
  let spentAfterOneWayRev = BP.readIntKey "budget.spent" revOneWay.Program.Store

  [| string spent
     string rem
     string exhausted.PerformedEffects.Length
     (if exhausted.LastHalted then "true" else "false")
     (exhausted.LastRefusal |> Option.defaultValue "none")
     string lastTraceEffects
     (revOneWay.LastRefusal |> Option.defaultValue "none")
     string spentAfterOneWayRev |]

/// Verify InteractionBudget.MaxActions refusal (9 > 8) and the bounded 4-stage
/// workflow guard halting at step 5.
let bpOverCascadeAndStepGuard () : string array =
  let s0 = BP.initSession ()
  let over = BP.dispatchNode BP.OverCascadeNodeId s0
  let stageAfterOver = BP.readTextKey "workflow.stage" "Draft" over.Program.Store

  let s4 =
    s0
    |> BP.dispatchNode BP.StepForwardNodeId
    |> BP.dispatchNode BP.StepForwardNodeId
    |> BP.dispatchNode BP.StepForwardNodeId
    |> BP.dispatchNode BP.StepForwardNodeId

  let s5 = BP.dispatchNode BP.StepForwardNodeId s4

  [| (over.LastRefusal |> Option.defaultValue "none")
     stageAfterOver
     (BP.readTextKey "workflow.stage" "Draft" s4.Program.Store)
     (if s5.LastHalted then "true" else "false")
     string (BP.readIntKey "workflow.step" s5.Program.Store) |]

/// Verify default-deny EffectRegistry.denyAll declines WriteToClipboard at
/// runtime with EffectDenial.Unregistered.
let bpDenyAllRuntimeEffectRefusal () : string array =
  let output = BP.runWithDenyAllEffects ()
  let denialWire = output.Denials |> List.tryHead |> Option.map CoreEffectDenial.encodeWire |> Option.defaultValue ""
  let denialDesc = output.Denials |> List.tryHead |> Option.map CoreEffectDenial.describe |> Option.defaultValue ""
  [| string output.Denials.Length; denialWire; denialDesc |]
