module Fuaran.Showcase.Testing.SolverAndUnitsBenchProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `SolverAndUnitsBench.fs`.
//  Imported by `test/solverAndUnitsBench.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute
open Fuaran.Compute.Solvers

module SB = Fuaran.Showcase.SolverAndUnitsBench
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private cellAt (tbl: Table) (colName: string) (rowIdx: int) : string =
  match Fuaran.Core.Table.tryColumn colName tbl with
  | Some col -> DataFrame.cellString (Fuaran.Core.Column.cell rowIdx col)
  | None -> ""

let private fieldUnitText (tbl: Table) (colName: string) : string =
  match Fuaran.Core.Table.tryField colName tbl |> Option.bind _.Unit with
  | Some u -> Unit.render u
  | None -> ""

/// Probe `Root.bisect` convergence on `x³ − x − 2` over `[1.0, 2.0]`:
/// `[| status; state; value; iterations; arm; stepCount; firstWidth; lastWidth |]`.
let sbBisectConverges () : string array =
  let run = SB.runSolver SB.defaultConfig
  let firstW = run.Steps |> List.tryHead |> Option.map _.Width |> Option.defaultValue 0.0
  let lastW = run.Steps |> List.tryLast |> Option.map _.Width |> Option.defaultValue 0.0

  match run.Outcome with
  | Ok s ->
    [| "ok"
       sprintf "%.12f" s.State
       sprintf "%.12e" s.Value
       string s.Iterations
       SB.formatArm s.Arm
       string run.Steps.Length
       sprintf "%.12e" firstW
       sprintf "%.12e" lastW |]
  | Error err ->
    let name, _ = SB.formatSolverError err
    [| name; "0"; "0"; "0"; name; string run.Steps.Length; "0"; "0" |]

/// Probe `Root.bracketedNewton` quadratic convergence on `x³ − x − 2`:
/// `[| status; state; value; iterations; arm; stepCount |]`.
let sbNewtonConverges () : string array =
  let run = SB.runSolver SB.newtonConfig

  match run.Outcome with
  | Ok s ->
    [| "ok"
       sprintf "%.14f" s.State
       sprintf "%.12e" s.Value
       string s.Iterations
       SB.formatArm s.Arm
       string run.Steps.Length |]
  | Error err ->
    let name, _ = SB.formatSolverError err
    [| name; "0"; "0"; "0"; name; string run.Steps.Length |]

/// Probe `Minimise.goldenSection` convergence on `g(x) = (x³ − x − 2)²` over `[1.0, 2.0]`:
/// converges to the exact same root `x* ≈ 1.5213797068` as `Bisect` and `BracketedNewton`.
/// `[| status; state; value; iterations; arm; stepCount |]`.
let sbGoldenConverges () : string array =
  let run = SB.runSolver SB.goldenConfig

  match run.Outcome with
  | Ok s ->
    [| "ok"
       sprintf "%.12f" s.State
       sprintf "%.12e" s.Value
       string s.Iterations
       SB.formatArm s.Arm
       string run.Steps.Length |]
  | Error err ->
    let name, _ = SB.formatSolverError err
    [| name; "0"; "0"; "0"; name; string run.Steps.Length |]

/// Run all three solvers (`Bisect`, `BracketedNewton`, `GoldenSection` on `f(x)²`)
/// on an arbitrary degree-4 polynomial and bracket:
/// `[| formula; bisectStatus; bisectX; newtonStatus; newtonX; goldenStatus; goldenX; goldenVal |]`.
let sbCompareMethodsOnPoly
  (c4: float)
  (c3: float)
  (c2: float)
  (c1: float)
  (c0: float)
  (lo: float)
  (hi: float)
  : string array =
  let poly: SB.PolySpec = { C4 = c4; C3 = c3; C2 = c2; C1 = c1; C0 = c0 }

  let runMethod (m: SB.SolverMethod) =
    let r =
      SB.runSolver
        { Method = m
          Poly = poly
          Lo = lo
          Hi = hi
          TolExp = 7
          Cap = 60
          Stopping = SB.StoppingChoice.AbsoluteStep }

    match r.Outcome with
    | Ok s -> "ok", sprintf "%.12f" s.State, sprintf "%.12e" s.Value
    | Error err -> fst (SB.formatSolverError err), "0", "0"

  let bStatus, bX, _ = runMethod SB.SolverMethod.Bisect
  let nStatus, nX, _ = runMethod SB.SolverMethod.BracketedNewton
  let gStatus, gX, gVal = runMethod SB.SolverMethod.GoldenSection

  [| SB.formatPoly poly; bStatus; bX; nStatus; nX; gStatus; gX; gVal |]

/// Probe `StoppingTest.BracketUlps` stopping-arm attribution (`StoppingArm.Bracket`).
let sbUlpBracketConverges () : string array =
  let run = SB.runSolver SB.ulpBracketConfig

  match run.Outcome with
  | Ok s -> [| "ok"; sprintf "%.14f" s.State; string s.Iterations; SB.formatArm s.Arm |]
  | Error err ->
    let name, _ = SB.formatSolverError err
    [| name; "0"; "0"; name |]

/// Probe typed `SolverError.NotConverged` when the iteration cap is exhausted:
/// `[| errorKind; lastState; lastIterations; lastArm; stepCount |]`.
let sbNotConvergedRefusal () : string array =
  let run = SB.runSolver SB.notConvergedConfig

  match run.Outcome with
  | Error(SolverError.NotConverged last) ->
    [| "NotConverged"
       sprintf "%.12f" last.State
       string last.Iterations
       SB.formatArm last.Arm
       string run.Steps.Length |]
  | Ok s -> [| "ok"; sprintf "%.12f" s.State; string s.Iterations; SB.formatArm s.Arm; string run.Steps.Length |]
  | Error err ->
    let name, _ = SB.formatSolverError err
    [| name; "0"; "0"; name; string run.Steps.Length |]

/// Probe typed `SolverError.BracketInvalid` for both same-sign root brackets and reversed minimisation bounds:
/// `[| bisectErr; bisectSteps; goldenReversedErr; goldenSteps |]`.
let sbBracketInvalidRefusal () : string array =
  let rBisect = SB.runSolver SB.bracketInvalidConfig

  let rGoldenRev =
    SB.runSolver
      { SB.goldenConfig with
          Lo = 2.5
          Hi = 1.0 }

  let errName (r: SB.SolverRun) =
    match r.Outcome with
    | Error err -> fst (SB.formatSolverError err)
    | Ok _ -> "ok"

  [| errName rBisect
     string rBisect.Steps.Length
     errName rGoldenRev
     string rGoldenRev.Steps.Length |]

/// Probe live DataFrame unit conversion (`m -> km`, `km/h -> m/s`) and derived compound unit (`m/s`):
/// `[| status; distKm0; speedMs0; cruiseMs0; deltaSpeed0; unitDistKm; unitSpeedMs; kmhToMsRatio |]`.
let sbUnitValidConversion () : string array =
  let run = SB.runUnitScenario SB.UnitScenarioId.ValidConversionAndRate

  let ratioTxt =
    match Unit.conversionFactor SB.unitKmh SB.unitMs with
    | Ok r -> r.ToString()
    | Error _ -> "error"

  match run.Outcome with
  | Ok tbl ->
    [| "ok"
       cellAt tbl "distance_km" 0
       cellAt tbl "speed_ms" 0
       cellAt tbl "cruise_ms" 0
       cellAt tbl "delta_speed" 0
       fieldUnitText tbl "distance_km"
       fieldUnitText tbl "speed_ms"
       ratioTxt |]
  | Error err -> [| EvalError.kind err; ""; ""; ""; ""; ""; ""; ratioTxt |]

/// Probe typed `EvalError.UnitMismatch` refusals (unconverted `m + km`, incompatible `m + s`, incompatible `kg -> m`)
/// plus `Unit.parse "Cel"` (`NonRatioUnit`).
let sbUnitRefusals () : string array =
  let runErr s =
    match (SB.runUnitScenario s).Outcome with
    | Error err -> EvalError.kind err, SB.formatEvalError err
    | Ok _ -> "ok", "ok"

  let k1, m1 = runErr SB.UnitScenarioId.SameDimensionUnconverted
  let k2, m2 = runErr SB.UnitScenarioId.IncompatibleAdd
  let k3, m3 = runErr SB.UnitScenarioId.IncompatibleConvert

  let celErr =
    match Unit.parse "Cel" with
    | Error(UnitRefusal.NonRatioUnit(tok, _)) -> sprintf "NonRatioUnit(%s)" tok
    | Error other -> sprintf "%A" other
    | Ok _ -> "ok"

  [| k1; m1; k2; m2; k3; m3; celErr |]

/// Probe exact `Decimal` arithmetic (`Binary`, `Quotient`, `Rounded`) vs IEEE-754 `Float` drift
/// and typed `EvalError.TypeError` refusals on raw decimal division and mixed decimal/float addition.
let sbDecimalBench () : string array =
  let he = SB.runDecimalBench RoundingMode.HalfEven 2
  let hu = SB.runDecimalBench RoundingMode.HalfUp 2

  [| he.ExactSum
     he.FloatSum
     he.ExactTenTimes
     he.ExactQuotient
     he.Tie25
     he.Tie35
     hu.Tie25
     hu.Tie35
     he.RawDivRefusal
     he.MixedTypeRefusal |]

/// Canonical wire JSON of the pure `Fuaran.UI` 2D `Drawing` node for the solver bench.
let sbFigureWire () : string =
  CJson.encodeNode (SB.solverFigure (SB.runSolver SB.defaultConfig) None)

/// Canonical wire JSON of the valid unit-checking and exact Decimal DataFrame pipelines.
let sbPipelineWires () : string array =
  let unitWire = (SB.runUnitScenario SB.UnitScenarioId.ValidConversionAndRate).WireJson
  let decWire = (SB.runDecimalBench RoundingMode.HalfEven 2).PipelineWire
  [| unitWire; decWire |]
