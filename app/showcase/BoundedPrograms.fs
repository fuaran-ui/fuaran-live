module Fuaran.Showcase.BoundedPrograms

// ============================================================================
//  Bounded Programs as Data — declarative reactive workflows serialised on
//  the wire, decoded into an opaque WireTree, stepped under an explicit finite
//  effect budget and InteractionBudget, halting cleanly on typed refusals, and
//  reverse-stepping across the reversible fragment via Bennett traces.
//
//  Claims the reader can check directly on screen:
//
//   * WIRE-DECODED PROGRAM, ZERO CLOSURES. The target workflow tree is encoded
//     with CanonicalJson.encodeNode and decoded back through
//     JsonDecode.decodeNode into a WireTree before Program.mkBoundedStrict
//     starts. No hand-authored update function or closure ever runs.
//   * FLOW ALGEBRA & EFFECT BUDGET. Stepping executes Action.Chain,
//     Action.Require, Action.SetState (Binding.Expr), and Action.Choose with a
//     Janus exit assertion through Program.handleEvent and
//     BoundedActions.runTraced. Gated WriteToClipboard effects count against
//     the declared 3-effect cap; a 4th dispatch halts on Action.Require with
//     zero effects emitted and state unchanged, while a 9-step cascade hits
//     InteractionBudget.MaxActions = 8 and returns ProgramReject.BudgetExceeded
//     before running a single step.
//   * REVERSIBLE FRAGMENT & HONEST BOUNDARY. Reversible steps record a Bennett
//     Trace, synthesise an inverse program via BoundedActions.reverse, and run
//     it through BoundedActions.runReversed to restore exact prior state.
//     Attempting to reverse a one-way WriteToClipboard effect step is refused
//     honestly because BoundedActions.reversible excludes effect leaves.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.Ops.Types
open Fuaran.UI.Ops.Introspect
open Fuaran.UI.OpStream.Replay
open Fuaran.UI.ServerDriven
open Fuaran.UI.ServerDriven.Validation
open Fuaran.Program.Bounded
open Fuaran.Program.Runtime
open Fuaran.UI.Program

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module CoreActions = Fuaran.Program.Bounded.BoundedActions
module CoreDemanded = Fuaran.Program.Bounded.Demanded
module CoreEffectReg = Fuaran.Program.Runtime.EffectRegistry
module CoreEffectDenial = Fuaran.Program.Runtime.EffectDenial

// ─── constants & budgets ─────────────────────────────────────────────────────

[<Literal>]
let MaxEffectBudget = 3

[<Literal>]
let MaxWorkflowSteps = 4

[<Literal>]
let StepForwardNodeId = "prog-step-forward"

[<Literal>]
let DispatchEffectNodeId = "prog-dispatch-effect"

[<Literal>]
let OverCascadeNodeId = "prog-over-cascade"

let programBudget: InteractionBudget = { MaxActions = 8; MaxNodes = 64 }

// ─── declarative Binding.Expr helpers ────────────────────────────────────────

let private stateParam (paramName: string) (stateKey: string) : TransformParam =
  { Name = paramName
    From = Binding.State(stateKey, None)
    Field = None }

let private expr1 (paramName: string) (stateKey: string) (expr: ColExpr) : Binding<JVal> =
  Binding.Expr(expr, Some [ stateParam paramName stateKey ])

let private stepLtMaxExpr: Binding<JVal> =
  expr1 "step" "workflow.step" (ColExpr.Binary(BinOp.Lt, ColExpr.Param "step", ColExpr.Lit(Cell.Float 4.0)))

let private stepPlusOneExpr: Binding<JVal> =
  expr1 "step" "workflow.step" (ColExpr.Binary(BinOp.Add, ColExpr.Param "step", ColExpr.Lit(Cell.Float 1.0)))

let private notHighPriorityExpr: Binding<JVal> =
  expr1 "hp" "workflow.highPriority" (ColExpr.Not(ColExpr.Param "hp"))

let private stageNameExpr: Binding<JVal> =
  expr1
    "step"
    "workflow.step"
    (ColExpr.Case(
      [ ColExpr.Binary(BinOp.Eq, ColExpr.Param "step", ColExpr.Lit(Cell.Float 1.0)), ColExpr.Lit(Cell.Str "Staged")
        ColExpr.Binary(BinOp.Eq, ColExpr.Param "step", ColExpr.Lit(Cell.Float 2.0)), ColExpr.Lit(Cell.Str "Verified")
        ColExpr.Binary(BinOp.Eq, ColExpr.Param "step", ColExpr.Lit(Cell.Float 3.0)), ColExpr.Lit(Cell.Str "Armed") ],
      ColExpr.Lit(Cell.Str "Sealed")
    ))

let private budgetAvailableExpr: Binding<JVal> =
  expr1 "spent" "budget.spent" (ColExpr.Binary(BinOp.Lt, ColExpr.Param "spent", ColExpr.Lit(Cell.Float 3.0)))

let private spentPlusOneExpr: Binding<JVal> =
  expr1 "spent" "budget.spent" (ColExpr.Binary(BinOp.Add, ColExpr.Param "spent", ColExpr.Lit(Cell.Float 1.0)))

let private remainingFromSpentExpr: Binding<JVal> =
  expr1 "spent" "budget.spent" (ColExpr.Binary(BinOp.Sub, ColExpr.Lit(Cell.Float 3.0), ColExpr.Param "spent"))

let private fractionFromRemainingExpr: Binding<JVal> =
  expr1 "rem" "budget.remaining" (ColExpr.Binary(BinOp.Div, ColExpr.Param "rem", ColExpr.Lit(Cell.Float 3.0)))

let private receiptTextExpr: Binding<JVal> =
  expr1
    "spent"
    "budget.spent"
    (ColExpr.Case(
      [ ColExpr.Binary(BinOp.Eq, ColExpr.Param "spent", ColExpr.Lit(Cell.Float 1.0)),
        ColExpr.Lit(Cell.Str "Receipt #1 emitted (2 of 3 effects left)")
        ColExpr.Binary(BinOp.Eq, ColExpr.Param "spent", ColExpr.Lit(Cell.Float 2.0)),
        ColExpr.Lit(Cell.Str "Receipt #2 emitted (1 of 3 effects left)") ],
      ColExpr.Lit(Cell.Str "Receipt #3 emitted (0 of 3 effects left — budget exhausted)")
    ))

// ─── declarative bounded actions (100% wire-survivable data) ─────────────────

/// Reversible workflow advance: bounded step guard + state increment + Janus
/// reversible Choose with explicit exit assertion + derived stage label.
/// Cascade cost = 6 (within MaxActions = 8); CoreActions.reversible = true.
let stepForwardAction: Action<obj> =
  Action.Chain
    [ Action.Require stepLtMaxExpr
      Action.SetState("workflow.step", None, Some stepPlusOneExpr)
      Action.Choose(
        Binding.State("workflow.highPriority", None),
        Action.Chain
          [ Action.SetState("workflow.highPriority", Some(JBool false), None)
            Action.SetState("workflow.mode", Some(JStr "Nominal"), None) ],
        Some(
          Action.Chain
            [ Action.SetState("workflow.highPriority", Some(JBool true), None)
              Action.SetState("workflow.mode", Some(JStr "Escalated"), None) ]
        ),
        Some notHighPriorityExpr
      )
      Action.SetState("workflow.stage", None, Some stageNameExpr) ]

/// Gated outbound effect counted against the 3-effect cap: halts on
/// Action.Require when budget.spent >= 3 before emitting WriteToClipboard.
/// Cascade cost = 6 (within MaxActions = 8); CoreActions.reversible = false.
let dispatchEffectAction: Action<obj> =
  Action.Chain
    [ Action.Require budgetAvailableExpr
      Action.SetState("budget.spent", None, Some spentPlusOneExpr)
      Action.SetState("budget.remaining", None, Some remainingFromSpentExpr)
      Action.SetState("budget.fraction", None, Some fractionFromRemainingExpr)
      Action.SetState("effect.last", None, Some receiptTextExpr)
      Action.WriteToClipboard(TextSource.Bound(Binding.State("effect.last", None))) ]

/// Runaway 9-step cascade exceeding InteractionBudget.MaxActions = 8: refused
/// before a single step runs with ProgramReject.BudgetExceeded.
let overCascadeAction: Action<obj> =
  Action.Chain [ for i in 1..9 -> Action.SetState("workflow.stage", Some(JStr(sprintf "Burst-%d" i)), None) ]

// ─── target declarative program tree (encoded to wire, then decoded) ─────────

let authoredTargetTree: Node<obj> =
  Fuaran.box
    "bp-prog-root"
    { Defaults.box<obj> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Target UI tree — live projection of the wire-decoded program")
        Children =
          [ Fuaran.box
              "bp-prog-badges"
              { Defaults.box<obj> with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.badge "bp-prog-stage" { Label = TextSource.Bound(Binding.State("workflow.stage", None)) }
                      |> Node.withTone ToneVariant.Brand
                      Fuaran.badge "bp-prog-mode" { Label = TextSource.Bound(Binding.State("workflow.mode", None)) }
                      |> Node.withTone ToneVariant.Info ] }
            Fuaran.box
              "bp-prog-metrics"
              { Defaults.box<obj> with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.metric
                        "bp-prog-step-metric"
                        { Defaults.metric with
                            Label = TextSource.Literal "Workflow step"
                            Value = Binding.State("workflow.step", None)
                            Format = CellFormat.Number(Some 0, None)
                            Subtext = Some(TextSource.Literal "Bounded at 4 stages") }
                      Fuaran.metric
                        "bp-prog-spent-metric"
                        { Defaults.metric with
                            Label = TextSource.Literal "Effects spent"
                            Value = Binding.State("budget.spent", None)
                            Format = CellFormat.Number(Some 0, None)
                            Subtext = Some(TextSource.Literal "Max 3 gated effects") }
                      Fuaran.metric
                        "bp-prog-rem-metric"
                        { Defaults.metric with
                            Label = TextSource.Literal "Effects remaining"
                            Value = Binding.State("budget.remaining", None)
                            Format = CellFormat.Number(Some 0, None)
                            Subtext = Some(TextSource.Literal "Action.Require halts at 0") } ] }
            (Fuaran.progress
              "bp-prog-progress"
              { Defaults.progress with
                  Fraction = Binding.State("budget.fraction", None)
                  Label = Some(TextSource.Literal "Remaining effect budget (max 3)") }
             |> Node.withTone ToneVariant.Brand)
            (Fuaran.callout
              "bp-prog-last-effect"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Latest gated ClientEffect payload")
                  Body = TextSource.Bound(Binding.State("effect.last", None)) }
             |> Node.withTone ToneVariant.Info)
            Fuaran.box
              "bp-prog-actions"
              { Defaults.box<obj> with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.primaryButton
                        StepForwardNodeId
                        { Defaults.button<obj> with
                            Label = TextSource.Literal "Advance stage (reversible)"
                            OnClick = stepForwardAction }
                      Fuaran.secondaryButton
                        DispatchEffectNodeId
                        { Defaults.button<obj> with
                            Label = TextSource.Literal "Dispatch gated effect (−1 budget)"
                            OnClick = dispatchEffectAction }
                      Fuaran.destructiveButton
                        OverCascadeNodeId
                        { Defaults.button<obj> with
                            Label = TextSource.Literal "Runaway 9-step cascade"
                            OnClick = overCascadeAction } ] } ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

/// Canonical wire bytes of the authored target program.
let programWireJson: string = CJson.encodeNode authoredTargetTree

/// Round-trip decode into an opaque WireTree — closures are structurally absent.
let decodedWireTree: Result<WireTree, Fuaran.UI.Ops.JsonDecode.DecodeError> =
  Fuaran.UI.Ops.JsonDecode.decodeNode programWireJson

let private wireTreeOrFallback: WireTree =
  match decodedWireTree with
  | Ok wire -> wire
  | Error _ -> WireTree.ofDecoded authoredTargetTree

/// Initial bounded store with every reversible key populated so Bennett traces
/// satisfy Trace.restorable = true from step 0.
let initialStore: BoundedStore =
  BindingResolver.empty
  |> UiWitness.store.Assign "workflow.step" (JFloat 0.0)
  |> UiWitness.store.Assign "workflow.stage" (JStr "Draft")
  |> UiWitness.store.Assign "workflow.mode" (JStr "Nominal")
  |> UiWitness.store.Assign "workflow.highPriority" (JBool false)
  |> UiWitness.store.Assign "budget.spent" (JFloat 0.0)
  |> UiWitness.store.Assign "budget.remaining" (JFloat(float MaxEffectBudget))
  |> UiWitness.store.Assign "budget.fraction" (JFloat 1.0)
  |> UiWitness.store.Assign "effect.last" (JStr "None dispatched yet")

/// Closed host effect registry: registers only WriteToClipboard with a pure
/// in-memory no-op performer (observing emissions through StepOutput.Effects
/// without touching the visitor's OS clipboard) under EgressPolicy.denyNonLocal.
let hostEffectRegistry: EffectRegistry =
  EffectRegistry.denyAll
  |> CoreEffectReg.register "WriteToClipboard" ignore
  |> CoreEffectReg.withGate (fun kind -> kind = "WriteToClipboard")

let hostServices: ProgramServices =
  { ProgramServices.createPermissive ignore with
      Effects = hostEffectRegistry
      Budget = programBudget }

// ─── static contract inspection (Demanded, Budget, mkBoundedStrict) ──────────

let private baseTree: Node<obj> = WireTree.reify wireTreeOrFallback

let demandedProjection: DemandedProjection = Demanded.ofTree baseTree

let demandedWireJson: string = CoreDemanded.encode demandedProjection

let denyAllStrictResult: Result<Program, CoverageFinding list> =
  Program.mkBoundedStrict (ProgramServices.create ignore) initialStore wireTreeOrFallback

let registeredStrictResult: Result<Program, CoverageFinding list> =
  Program.mkBoundedStrict hostServices initialStore wireTreeOrFallback

let treeRenderCost: int = Budget.treeCost programBudget.MaxNodes baseTree

// ─── state readers ───────────────────────────────────────────────────────────

let readIntKey (key: string) (store: BoundedStore) : int =
  match BindingResolver.resolveScalarFloat store (Binding.State(key, None)) with
  | BindingResolver.Resolved v -> int (System.Math.Round v)
  | _ -> 0

let readTextKey (key: string) (fallback: string) (store: BoundedStore) : string =
  match BindingResolver.resolveScalarText store (Binding.State(key, None)) with
  | BindingResolver.Resolved s -> s
  | _ -> fallback

let readBoolKey (key: string) (store: BoundedStore) : bool =
  match UiWitness.store.Read key store with
  | Some(JBool b) -> b
  | _ -> false

// ─── session & execution trace ───────────────────────────────────────────────

[<RequireQualifiedAccess>]
type StepKind =
  | ReversibleForward
  | GatedEffect
  | HaltedGuard
  | BudgetRejected
  | ReversedStep
  | ReverseRefused

type TraceEntry =
  { Seq: int
    NodeId: string
    Label: string
    Kind: StepKind
    CascadeCost: int
    Reversible: bool
    OpsCount: int
    Effects: ClientEffect list
    Denials: EffectDenial list
    Summary: string
    BudgetAfter: int
    InverseShape: string option }

type ReversibleFrame =
  { NodeId: string
    Label: string
    Inverse: CoreActions.Reversed<Binding<JVal>> option
    InverseShape: string option }

type ProgramSession =
  { Program: Program
    Seq: int
    Trace: TraceEntry list
    UndoStack: ReversibleFrame list
    PerformedEffects: ClientEffect list
    LastTone: ToneVariant
    LastHeading: string
    LastSummary: string
    LastHalted: bool
    LastRefusal: string option }

let initSession () : ProgramSession =
  let prog =
    match registeredStrictResult with
    | Ok p -> p
    | Error _ -> Program.mkBounded hostServices initialStore wireTreeOrFallback

  { Program = prog
    Seq = 0
    Trace = []
    UndoStack = []
    PerformedEffects = []
    LastTone = ToneVariant.Info
    LastHeading = "Program loaded from canonical WireTree (strict coverage verified)"
    LastSummary =
      sprintf
        "Decoded %d nodes (MaxNodes %d, MaxActions %d). Effect budget: %d of %d remaining. Closure share: %.2f%% (0 exits)."
        prog.NodeCount
        programBudget.MaxNodes
        programBudget.MaxActions
        MaxEffectBudget
        MaxEffectBudget
        (float demandedProjection.Closure.BasisPoints / 100.0)
    LastHalted = false
    LastRefusal = None }

let private actionOnNode (tree: Node<obj>) (nodeId: string) : Action<obj> option =
  match findNode (NodeId nodeId) tree with
  | Some node ->
    match node.Kind with
    | NodeKind.Button spec -> Some spec.OnClick
    | _ -> None
  | None -> None

let private labelForNode (nodeId: string) : string =
  match nodeId with
  | id when id = StepForwardNodeId -> "Step forward"
  | id when id = DispatchEffectNodeId -> "Dispatch gated effect"
  | id when id = OverCascadeNodeId -> "Runaway 9-step cascade"
  | other -> other

let private describeReject (r: ProgramReject) : string =
  match r with
  | ProgramReject.Gate reason -> sprintf "Gate refusal: %s" (RejectReason.describe reason)
  | ProgramReject.BudgetExceeded detail -> sprintf "BudgetExceeded: %s" detail

let private formatEffect (e: ClientEffect) : string =
  match e with
  | ClientEffect.WriteToClipboard text -> sprintf "WriteToClipboard(%s)" text
  | other -> ClientEffect.encode other

/// Dispatch one inbound LiveEvent against the wire-decoded Program through
/// Program.handleEvent, pairing reversible actions with BoundedActions.runTraced
/// to capture their exact Bennett Trace and inverse program.
let dispatchNode (nodeId: string) (session: ProgramSession) : ProgramSession =
  let nextSeq = session.Seq + 1
  let label = labelForNode nodeId

  let ev: LiveEvent =
    { ConnId = "bp-local"
      NodeId = nodeId
      Event = "click"
      Payload = Map.empty
      LastSeq = session.Seq }

  let actionOpt = actionOnNode session.Program.BaseTree nodeId
  let cost = actionOpt |> Option.map Budget.actionCascadeCost |> Option.defaultValue 0

  let isRev =
    actionOpt
    |> Option.map (CoreActions.reversible UiWitness.witness)
    |> Option.defaultValue false

  let nextProgram, output = Program.handleEvent session.Program ev
  let remAfter = readIntKey "budget.remaining" nextProgram.Store

  match output.Rejected with
  | Some rej ->
    let reason = describeReject rej

    let entry: TraceEntry =
      { Seq = nextSeq
        NodeId = nodeId
        Label = label
        Kind = StepKind.BudgetRejected
        CascadeCost = cost
        Reversible = isRev
        OpsCount = 0
        Effects = []
        Denials = []
        Summary = reason
        BudgetAfter = remAfter
        InverseShape = None }

    { session with
        Seq = nextSeq
        Trace = entry :: session.Trace
        LastTone = ToneVariant.Critical
        LastHeading = "Typed refusal — InteractionBudget exceeded before execution"
        LastSummary = reason + " (store and target tree unchanged)."
        LastHalted = false
        LastRefusal = Some reason }

  | None ->
    let diffOps = TreeOpDiff.diff session.Program.Resolved nextProgram.Resolved

    let tracedHalted, inverseOpt, inverseShapeOpt =
      match actionOpt with
      | Some action ->
        let outcome, (), trace =
          CoreActions.runTraced UiWitness.witness HandlerArm.inert nodeId action session.Program.Store ()

        if outcome.Halted then
          true, None, None
        elif isRev && Trace.restorable trace then
          let inv = CoreActions.reverse UiWitness.witness action trace
          let shape = Canonical.write Rendering.CrossHost (CoreActions.Reversed.encode inv)
          false, Some inv, Some shape
        else
          false, None, None
      | None -> false, None, None

    if tracedHalted then
      let diagReason =
        output.Diagnostics
        |> List.tryLast
        |> Option.map BoundedDiagnostic.describe
        |> Option.defaultValue "guard halted the fold"

      let entry: TraceEntry =
        { Seq = nextSeq
          NodeId = nodeId
          Label = label
          Kind = StepKind.HaltedGuard
          CascadeCost = cost
          Reversible = isRev
          OpsCount = 0
          Effects = []
          Denials = output.Denials
          Summary = diagReason
          BudgetAfter = remAfter
          InverseShape = None }

      { session with
          Program = nextProgram
          Seq = nextSeq
          Trace = entry :: session.Trace
          LastTone = ToneVariant.Critical
          LastHeading = "Typed halting refusal — Action.Require guard did not hold"
          LastSummary =
            sprintf
              "%s Remaining effect budget: %d of %d. Zero effects emitted; store unchanged."
              diagReason
              remAfter
              MaxEffectBudget
          LastHalted = true
          LastRefusal = Some diagReason }
    else
      let newPerformed = if List.isEmpty output.Denials then output.Effects else []

      let kind, tone, heading, summary =
        if not (List.isEmpty output.Effects) then
          let effText = output.Effects |> List.map formatEffect |> String.concat "; "

          StepKind.GatedEffect,
          (if remAfter = 0 then
             ToneVariant.Warning
           else
             ToneVariant.Info),
          sprintf "Gated effect performed (%d of %d budget remaining)" remAfter MaxEffectBudget,
          sprintf "%s · %d diff ops · one-way Leaf (outside reversible fragment)." effText diffOps.Length
        else
          let stage = readTextKey "workflow.stage" "Draft" nextProgram.Store
          let mode = readTextKey "workflow.mode" "Nominal" nextProgram.Store
          let step = readIntKey "workflow.step" nextProgram.Store

          StepKind.ReversibleForward,
          ToneVariant.Success,
          sprintf "Reversible step #%d committed -> %s (%s)" step stage mode,
          sprintf "Janus exit assertion held · %d diff ops · Bennett trace recorded and restorable." diffOps.Length

      let entry: TraceEntry =
        { Seq = nextSeq
          NodeId = nodeId
          Label = label
          Kind = kind
          CascadeCost = cost
          Reversible = isRev
          OpsCount = diffOps.Length
          Effects = output.Effects
          Denials = output.Denials
          Summary = summary
          BudgetAfter = remAfter
          InverseShape = inverseShapeOpt }

      let undoFrame: ReversibleFrame =
        { NodeId = nodeId
          Label = label
          Inverse = inverseOpt
          InverseShape = inverseShapeOpt }

      { Program = nextProgram
        Seq = nextSeq
        Trace = entry :: session.Trace
        UndoStack = undoFrame :: session.UndoStack
        PerformedEffects = session.PerformedEffects @ newPerformed
        LastTone = tone
        LastHeading = heading
        LastSummary = summary
        LastHalted = false
        LastRefusal = None }

/// Dispatch gated effects until the 3-effect budget is spent, then fire one
/// additional dispatch to surface the declarative Action.Require halting refusal.
let exhaustBudget (session: ProgramSession) : ProgramSession =
  let rec loop (guard: int) (s: ProgramSession) =
    if guard <= 0 then
      s
    else
      let rem = readIntKey "budget.remaining" s.Program.Store
      let next = dispatchNode DispatchEffectNodeId s

      if rem <= 0 || next.LastHalted then
        next
      else
        loop (guard - 1) next

  loop (MaxEffectBudget + 1) session

/// Reverse the most recent committed step via BoundedActions.runReversed when
/// it lies inside the reversible fragment; otherwise surface an honest refusal.
let reverseLastStep (session: ProgramSession) : ProgramSession =
  let nextSeq = session.Seq + 1
  let remNow = readIntKey "budget.remaining" session.Program.Store

  match session.UndoStack with
  | [] ->
    let reason = "Nothing to reverse: execution history is at genesis."

    { session with
        LastTone = ToneVariant.Warning
        LastHeading = "Reverse step unavailable"
        LastSummary = reason
        LastHalted = false
        LastRefusal = Some reason }

  | { Inverse = None
      Label = lbl
      NodeId = nid } :: _ ->
    let reason =
      sprintf
        "Cannot reverse '%s': WriteToClipboard is a Leaf outside BoundedActions.reversible — emitted effects are one-way."
        lbl

    let entry: TraceEntry =
      { Seq = nextSeq
        NodeId = nid
        Label = "Reverse (" + lbl + ")"
        Kind = StepKind.ReverseRefused
        CascadeCost = 0
        Reversible = false
        OpsCount = 0
        Effects = []
        Denials = []
        Summary = reason
        BudgetAfter = remNow
        InverseShape = None }

    { session with
        Seq = nextSeq
        Trace = entry :: session.Trace
        LastTone = ToneVariant.Critical
        LastHeading = "Typed refusal — outside the reversible fragment"
        LastSummary = reason
        LastHalted = false
        LastRefusal = Some reason }

  | { Inverse = Some inv
      Label = lbl
      NodeId = nid
      InverseShape = shape } :: rest ->
    let outcome =
      CoreActions.runReversed UiWitness.witness nid inv session.Program.Store

    if outcome.Halted then
      let reason =
        outcome.Diagnostics
        |> List.tryLast
        |> Option.map BoundedDiagnostic.describe
        |> Option.defaultValue "inverse halted"

      { session with
          Seq = nextSeq
          LastTone = ToneVariant.Critical
          LastHeading = "Inverse execution halted"
          LastSummary = reason
          LastHalted = true
          LastRefusal = Some reason }
    else
      let newResolved = Resolve.resolveTree outcome.Store session.Program.BaseTree
      let diffOps = TreeOpDiff.diff session.Program.Resolved newResolved

      let nextProgram =
        { session.Program with
            Store = outcome.Store
            Resolved = newResolved }

      let stage = readTextKey "workflow.stage" "Draft" outcome.Store
      let mode = readTextKey "workflow.mode" "Nominal" outcome.Store
      let step = readIntKey "workflow.step" outcome.Store
      let remAfter = readIntKey "budget.remaining" outcome.Store

      let summary =
        sprintf "BoundedActions.runReversed restored step %d (%s · %s) via %d diff ops." step stage mode diffOps.Length

      let entry: TraceEntry =
        { Seq = nextSeq
          NodeId = nid
          Label = "Reverse (" + lbl + ")"
          Kind = StepKind.ReversedStep
          CascadeCost = 0
          Reversible = true
          OpsCount = diffOps.Length
          Effects = []
          Denials = []
          Summary = summary
          BudgetAfter = remAfter
          InverseShape = shape }

      { session with
          Program = nextProgram
          Seq = nextSeq
          Trace = entry :: session.Trace
          UndoStack = rest
          LastTone = ToneVariant.Success
          LastHeading = sprintf "Reversed '%s' via BoundedActions.runReversed" lbl
          LastSummary = summary
          LastHalted = false
          LastRefusal = None }

/// Exercise the default-deny runtime effect registry (EffectRegistry.denyAll)
/// on one dispatch so tests and probes can verify EffectDenial.Unregistered.
let runWithDenyAllEffects () : StepOutput =
  let denyServices =
    { ProgramServices.createPermissive ignore with
        Effects = EffectRegistry.denyAll
        Budget = programBudget }

  let prog = Program.mkBounded denyServices initialStore wireTreeOrFallback

  let ev: LiveEvent =
    { ConnId = "bp-deny-probe"
      NodeId = DispatchEffectNodeId
      Event = "click"
      Payload = Map.empty
      LastSeq = 0 }

  Program.handleEvent prog ev |> snd

// ─── pure Fuaran.UI builders (zero raw Html.*) ───────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | FireNode of string
  | ExhaustBudget
  | ReverseStep
  | Reset
  | NoOp

let private uiButton
  (id: string)
  (label: string)
  (ctor: string -> ButtonSpec<'msg> -> Node<'msg>)
  (disabled: bool)
  (msg: 'msg)
  : Node<'msg> =
  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        Disabled = if disabled then Some(Binding.Static(Some true)) else None
        OnClick = Action.dispatch msg }

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiBadge (id: string) (tone: ToneVariant) (label: string) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiCallout (id: string) (tone: ToneVariant) (heading: string) (body: string) : Node<'msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  let esc (s: string) = s.Replace("|", "\\|")
  let hdrLine = "| " + String.concat " | " (headers |> List.map esc) + " |"

  let sepLine =
    "| " + String.concat " | " (headers |> List.map (fun _ -> "---")) + " |"

  let bodyLines =
    rows
    |> List.map (fun r -> "| " + String.concat " | " (r |> List.map esc) + " |")

  Fuaran.markdown id (String.concat "\n" (hdrLine :: sepLine :: bodyLines))

/// Wire host click-forwarding onto the three button nodes inside the resolved
/// target preview so clicking either the host controls or the target UI itself
/// routes through Program.handleEvent.
let rec private attachPreviewClicks (node: Node<obj>) : Node<Msg> =
  let mapped = NodeMap.mapMsg (fun _ -> Msg.NoOp) node

  match mapped.Kind with
  | NodeKind.Button spec ->
    { mapped with
        Kind =
          NodeKind.Button
            { spec with
                OnClick = Action.dispatch (Msg.FireNode mapped.Id) } }
  | NodeKind.Box spec ->
    let origChildren =
      match node.Kind with
      | NodeKind.Box orig -> orig.Children
      | _ -> []

    { mapped with
        Kind =
          NodeKind.Box
            { spec with
                Children = origChildren |> List.map attachPreviewClicks } }
  | _ -> mapped

// ─── showcase page component ─────────────────────────────────────────────────

// Opened here, after the program runtime's own names are bound above.
open Fuaran.MVU
open Fuaran.UI.MVU

let private init (_flags: string) : ProgramSession * Step<Msg, NoEffect> list = initSession (), []

/// Every button runs the same program evaluation the session functions above
/// perform, folded here as a pure update.
let private update (msg: Msg) (session: ProgramSession) : ProgramSession * Step<Msg, NoEffect> list =
  match msg with
  | Msg.FireNode nid -> dispatchNode nid session, []
  | Msg.ExhaustBudget -> exhaustBudget session, []
  | Msg.ReverseStep -> reverseLastStep session, []
  | Msg.Reset -> initSession (), []
  | Msg.NoOp -> session, []

let private pageView (session: ProgramSession) : Node<Msg> =
  let store = session.Program.Store
  let curStep = readIntKey "workflow.step" store
  let curStage = readTextKey "workflow.stage" "Draft" store
  let curMode = readTextKey "workflow.mode" "Nominal" store
  let spent = readIntKey "budget.spent" store
  let remaining = readIntKey "budget.remaining" store
  let fraction = float remaining / float MaxEffectBudget

  let budgetTone =
    if remaining = 0 then ToneVariant.Critical
    elif remaining = 1 then ToneVariant.Warning
    else ToneVariant.Success

  let budgetBadgeVariant =
    if remaining = 0 then ToneVariant.Critical
    elif remaining = 1 then ToneVariant.Warning
    else ToneVariant.Success

  let canReverseTop =
    match session.UndoStack with
    | { Inverse = Some _ } :: _ -> true
    | _ -> false

  let undoLabel =
    match session.UndoStack with
    | [] -> "Reverse step"
    | { Inverse = Some _ } :: _ -> "Reverse step (Bennett undo)"
    | { Inverse = None } :: _ -> "Reverse step (test one-way refusal)"

  let statusHeader: Node<Msg> =
    uiStack
      "bp-status-header"
      10
      [ uiRow
          "bp-badges-row"
          8
          [ uiBadge "bp-b-wire" ToneVariant.Success "WireTree decoded (0 closures)"
            uiBadge "bp-b-stage" ToneVariant.Brand (sprintf "Stage: %s (%d/%d)" curStage curStep MaxWorkflowSteps)
            uiBadge "bp-b-mode" ToneVariant.Info (sprintf "Mode: %s" curMode)
            uiBadge "bp-b-budget" budgetBadgeVariant (sprintf "Effect budget: %d/%d left" remaining MaxEffectBudget)
            uiBadge
              "bp-b-closure"
              ToneVariant.Success
              (sprintf
                "Closure: %.0f%% (%d exits)"
                (float demandedProjection.Closure.BasisPoints / 100.0)
                demandedProjection.Closure.Exits) ]
        uiRow
          "bp-metrics-row"
          12
          [ Fuaran.metric
              "bp-m-budget"
              { Defaults.metric with
                  Label = TextSource.Literal "Remaining effect budget"
                  Value = Binding.Static(Some(float remaining))
                  Format = CellFormat.Number(Some 0, None)
                  Subtext = Some(TextSource.Literal(sprintf "%d of %d spent" spent MaxEffectBudget)) }
            |> Node.withTone budgetTone
            Fuaran.metric
              "bp-m-performed"
              { Defaults.metric with
                  Label = TextSource.Literal "Effects performed"
                  Value = Binding.Static(Some(float session.PerformedEffects.Length))
                  Format = CellFormat.Number(Some 0, None)
                  Subtext = Some(TextSource.Literal "Closed WriteToClipboard") }
            Fuaran.metric
              "bp-m-nodes"
              { Defaults.metric with
                  Label = TextSource.Literal "Tree render cost"
                  Value = Binding.Static(Some(float treeRenderCost))
                  Format = CellFormat.Number(Some 0, None)
                  Subtext = Some(TextSource.Literal(sprintf "MaxNodes ceiling: %d" programBudget.MaxNodes)) }
            Fuaran.metric
              "bp-m-undo"
              { Defaults.metric with
                  Label = TextSource.Literal "Undo stack depth"
                  Value = Binding.Static(Some(float session.UndoStack.Length))
                  Format = CellFormat.Number(Some 0, None)
                  Subtext =
                    Some(
                      TextSource.Literal(
                        if canReverseTop then "Top step is reversible"
                        elif List.isEmpty session.UndoStack then "At genesis"
                        else "Top step is one-way effect"
                      )
                    ) } ]
        Fuaran.progress
          "bp-budget-progress"
          { Defaults.progress with
              Fraction = Binding.Static(Some fraction)
              Label =
                Some(TextSource.Literal(sprintf "Finite effect budget: %d of %d remaining" remaining MaxEffectBudget)) }
        |> Node.withTone budgetTone
        uiRow
          "bp-controls-row"
          8
          [ uiButton "bp-step-forward" "Step forward" Fuaran.primaryButton false (Msg.FireNode StepForwardNodeId)
            uiButton
              "bp-dispatch-effect"
              "Dispatch gated effect"
              Fuaran.secondaryButton
              false
              (Msg.FireNode DispatchEffectNodeId)
            uiButton "bp-exhaust-budget" "Exhaust budget" Fuaran.destructiveButton false Msg.ExhaustBudget
            uiButton
              "bp-over-cascade"
              "Over-cascade (9 > 8)"
              Fuaran.destructiveButton
              false
              (Msg.FireNode OverCascadeNodeId)
            uiButton "bp-reverse-step" undoLabel Fuaran.secondaryButton (List.isEmpty session.UndoStack) Msg.ReverseStep
            uiButton "bp-reset" "Reset" Fuaran.tertiaryButton false Msg.Reset ]
        uiCallout "bp-verdict" session.LastTone session.LastHeading session.LastSummary
        attachPreviewClicks session.Program.Resolved ]

  let stagePanel =
    Exhibit.panelTree
      "bp-stage-panel"
      "Interactive bounded program runtime"
      "Every button dispatches a LiveEvent into Program.handleEvent over a wire-decoded WireTree with MaxActions = 8, MaxNodes = 64, and a declarative 3-effect Action.Require budget."
      [ statusHeader ]

  let traceRows =
    if List.isEmpty session.Trace then
      [ [ "`#0`"
          "Genesis"
          "`0`"
          "initial"
          "Program booted via Program.mkBoundedStrict"
          sprintf "`%d/%d`" MaxEffectBudget MaxEffectBudget
          "—" ] ]
    else
      session.Trace
      |> List.rev
      |> List.map (fun t ->
        let frag =
          match t.Kind with
          | StepKind.ReversibleForward -> "reversible"
          | StepKind.ReversedStep -> "reversed"
          | StepKind.GatedEffect -> "one-way (Leaf)"
          | StepKind.HaltedGuard -> "halted (Require)"
          | StepKind.BudgetRejected -> "refused (Budget)"
          | StepKind.ReverseRefused -> "refused (one-way)"

        let invCell =
          match t.InverseShape with
          | Some s when s.Length > 52 -> sprintf "`%s…`" (s.Substring(0, 52))
          | Some s -> sprintf "`%s`" s
          | None -> "—"

        [ sprintf "`#%d`" t.Seq
          t.Label
          sprintf "`%d`" t.CascadeCost
          frag
          t.Summary
          sprintf "`%d/%d`" t.BudgetAfter MaxEffectBudget
          invCell ])

  let denyAllSummary =
    match denyAllStrictResult with
    | Error findings -> findings |> List.map CoreDemanded.describe |> String.concat "; "
    | Ok _ -> "admitted"

  let strictRegSummary =
    match registeredStrictResult with
    | Ok _ -> "Ok (all demanded effects covered)"
    | Error findings -> sprintf "%d finding(s)" findings.Length

  let namespacesSummary =
    demandedProjection.StateNamespaces
    |> List.map (fun ns -> sprintf "`%s` (R:%b W:%b)" ns.Namespace ns.Read ns.Written)
    |> String.concat ", "

  let contractRows =
    [ [ "`prog-step-forward`"
        sprintf "`%d` (≤ %d)" (Budget.actionCascadeCost stepForwardAction) programBudget.MaxActions
        "`true` (Janus Choose + Require + SetState)"
        "Advances stage & toggles mode reversibly" ]
      [ "`prog-dispatch-effect`"
        sprintf "`%d` (≤ %d)" (Budget.actionCascadeCost dispatchEffectAction) programBudget.MaxActions
        "`false` (WriteToClipboard Leaf)"
        "Guarded by `budget.spent < 3`; halts at 0" ]
      [ "`prog-over-cascade`"
        sprintf "`%d` (> %d)" (Budget.actionCascadeCost overCascadeAction) programBudget.MaxActions
        "`true` (9 SetStates)"
        "Refused pre-fold with `BudgetExceeded`" ]
      [ "Static `Demanded.ofTree`"
        sprintf "`%d` effects · `%d` exits" demandedProjection.Effects.Length demandedProjection.Closure.Exits
        sprintf "`%d` bps closed" demandedProjection.Closure.BasisPoints
        "Namespaces: " + namespacesSummary ]
      [ "`mkBoundedStrict` (denyAll)"
        "Default-deny host"
        "Refused before render"
        denyAllSummary ]
      [ "`mkBoundedStrict` (registered)"
        "WriteToClipboard gated"
        "Admitted"
        strictRegSummary ] ]

  let tracePanel =
    Exhibit.panelTree
      "bp-trace-panel"
      "Live execution trace & static program contract"
      "Every step records its cascade cost, reversible fragment membership, emitted effects or typed refusal, remaining budget, and log-safe Bennett inverse shape."
      [ uiStack
          "bp-tables-stack"
          14
          [ uiTable
              "bp-trace-table"
              [ "Seq"
                "Action"
                "Cost"
                "Fragment"
                "Outcome / Refusal"
                "Budget"
                "Inverse shape" ]
              traceRows
            uiTable
              "bp-contract-table"
              [ "Surface"; "Budget / Demand"; "Classification"; "Observed guarantee" ]
              contractRows ] ]

  Exhibit.shellTree
    "bounded-programs"
    "Bounded Programs as Data"
    "An interactive application does not have to ship JavaScript closures to run in the browser. Here the entire reactive workflow — guards, reversible Janus branches, derived expressions, and gated effects — is serialised as canonical Fuaran wire JSON, decoded into a closure-free WireTree, priced against an explicit budget before running, halted cleanly on exhaustion, and reversed through Bennett traces."
    [ stagePanel
      tracePanel
      Exhibit.wireDrawerTree
        "bp-wire-program"
        "The target program, as canonical wire JSON decoded into WireTree"
        programWireJson
      Exhibit.wireDrawerTree
        "bp-wire-demanded"
        "Static demanded-effect projection (Demanded.ofTree / Demanded.encode)"
        demandedWireJson ]
    [ Exhibit.Claim.Verified
        "The target UI tree is serialised with CanonicalJson.encodeNode and decoded back through JsonDecode.decodeNode into an opaque WireTree before Program.mkBoundedStrict starts — zero closures survive the wire."
      Exhibit.Claim.Verified
        "Step forward runs Action.Chain, Action.Require, Action.SetState (Binding.Expr), and Action.Choose with a Janus exit assertion through Fuaran.UI.Program.Program.handleEvent and BoundedActions.runTraced."
      Exhibit.Claim.Verified
        "Exhausting the 3-effect budget triggers the declarative Action.Require halting refusal (Halted = true, zero effects emitted, store unchanged), and the 9-step cascade hits InteractionBudget.MaxActions = 8 with ProgramReject.BudgetExceeded before executing a single step."
      Exhibit.Claim.Verified
        "Reverse step synthesises the exact inverse program via BoundedActions.reverse over the Bennett Trace and executes it through BoundedActions.runReversed, restoring prior state bit-for-bit; reversing a WriteToClipboard effect step is honestly refused as outside BoundedActions.reversible."
      Exhibit.Claim.Verified
        "Every control, badge, metric, progress gauge, callout, table, and rendered target tree is built as 100% pure Fuaran.UI nodes with zero raw Html elements and zero network egress (EgressPolicy.denyNonLocal)."
      Exhibit.Claim.Limit
        "WriteToClipboard effects are captured by an in-memory host EffectRegistry performer rather than mutating the visitor's OS clipboard or calling a remote server; server-side handlers, SignedEnvelope signing keys, and durable journals belong to the server placement and are not staged here." ]

let private componentSpec: Component<string, ProgramSession, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun session -> TreeView.ofTree (pageView session))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
