module Fuaran.Showcase.Testing.MagneticBivectorProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `MagneticBivector.fs`.
//  Imported by `test/magneticBivector.test.ts` from the Fable output.
// ============================================================================

open System
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.Showcase.Geo3D

module M = Fuaran.Showcase.MagneticBivector
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Check Lorentz contraction, orthogonality, coplanarity and mirror parity
/// invariants for a given tilt, charge sign and mirror kind ("wall" | "floor").
/// Returns `[| parityResidual; orthoResidual; planarResidual; bDotBRef |]`.
let mbInvariants (tiltRad: float) (q: float) (mirror: string) : float array =
  let b = M.fieldBivector tiltRad
  let axis = bivectorNormal b |> vUnit
  let u, _ = tangentFrame axis
  let pos = vScale M.cyclotronRadius u
  let vel = M.particleVelocity pos axis q 0.45
  let vMv = vecMv vel

  let mKind =
    if mirror = "floor" then
      M.MirrorKind.FloorXY
    else
      M.MirrorKind.WallYZ

  let nMv = vecMv (M.mirrorNormal mKind |> vUnit)
  let parity, ortho, planar = M.checkInvariants q vMv b nMv
  let bRef = M.reflectBivector nMv b
  let bDot = vDot (bivectorNormal b) (bivectorNormal bRef)
  [| parity; ortho; planar; bDot |]

/// Run `n` consecutive same-axis helical `Screw` steps on the SHA-256 OpStream,
/// verify the chain, compact the stream, and verify that raw and compacted
/// streams replay to the same particle coordinates.
/// Returns `[| rawCount; compactedCount; chainOk(1/0); replayDiff |]`.
let mbHelixCompaction (n: int) : float array =
  let s0 = M.initialSession ()
  let b = M.fieldBivector 0.0
  let axis = bivectorNormal b |> vUnit

  let ops =
    [ for _ in 1..n -> GeometricOp.Screw("particle", (0.0, 0.0, 0.0), axis, -Math.PI / 6.0, 0.1) ]

  let s1 = appendOps ops s0
  let raw, comp = compactedOps s1
  let chainOk, replayOk, _ = verifySession s1

  let coordsOf (st: GeometricState<string>) =
    match GeometricState.tryFind "particle" st with
    | Some(GeometricObject.Point p) ->
      match Point.coordinates p with
      | Ok c -> c
      | Error _ -> 0.0, 0.0, 0.0
    | _ -> 0.0, 0.0, 0.0

  let stComp =
    let s2 = initSession comp
    s2.State

  let diff = vNorm (vSub (coordsOf s1.State) (coordsOf stComp))

  [| float raw.Length
     float comp.Length
     (if chainOk && replayOk then 1.0 else 0.0)
     diff |]

/// Step once, invert via `GeometricOps.invert`, and measure distance back to
/// the original particle position plus chain verification.
let mbInvertRoundtrip () : float array =
  let s0 = M.initialSession ()
  let axis = M.fieldBivector 0.0 |> bivectorNormal |> vUnit

  let s1 =
    appendOp (GeometricOp.Screw("particle", (0.0, 0.0, 0.0), axis, -0.5, 0.25)) s0

  let s2 = invertLastOp s1
  let chainOk, replayOk, _ = verifySession s2

  let ptOf (st: GeometricState<string>) =
    match GeometricState.tryFind "particle" st with
    | Some(GeometricObject.Point p) ->
      match Point.coordinates p with
      | Ok c -> c
      | Error _ -> 0.0, 0.0, 0.0
    | _ -> 0.0, 0.0, 0.0

  let dist = vNorm (vSub (ptOf s0.State) (ptOf s2.State))
  [| dist; (if chainOk && replayOk then 1.0 else 0.0); float s2.Records.Length |]

/// Step 5 helical Screw ops, walk backward to seed via `stepBack` / `jumpToSeed`,
/// walk forward back to tip via `stepForward` / `jumpToTip`, and verify the
/// replayed particle coordinates match at both ends.
/// Returns `[| tipCursor; midCursor; seedDist; tipDist |]`.
let mbWalkStream () : float array =
  let s0 = M.initialSession ()
  let axis = M.fieldBivector 0.0 |> bivectorNormal |> vUnit

  let ops =
    [ for _ in 1..5 -> GeometricOp.Screw("particle", (0.0, 0.0, 0.0), axis, -Math.PI / 6.0, 0.15) ]

  let sTip = appendOps ops s0
  let sMid = sTip |> stepBack |> stepBack
  let sAtSeed = sMid |> jumpToSeed
  let sBackAtTip = sAtSeed |> stepForward |> stepForward |> jumpToTip

  let ptOf (st: GeometricState<string>) =
    match GeometricState.tryFind "particle" st with
    | Some(GeometricObject.Point p) ->
      match Point.coordinates p with
      | Ok c -> c
      | Error _ -> 0.0, 0.0, 0.0
    | _ -> 0.0, 0.0, 0.0

  let seedDist = vNorm (vSub (ptOf (viewedState s0)) (ptOf (viewedState sAtSeed)))
  let tipDist = vNorm (vSub (ptOf (viewedState sTip)) (ptOf (viewedState sBackAtTip)))
  [| float sTip.Cursor; float sMid.Cursor; seedDist; tipDist |]

/// Canonical wire JSON of the 3D Drawing node.
let mbFigureWire () : string =
  CJson.encodeNode (M.figure defaultCamera M.initialConfig (M.initialSession ()))

/// The labels the figure draws after `steps` presses of "Step helix" from the
/// opening state (0 is the opening state itself), at the default camera, as
/// `DrawnLabels.rows`: the viewBox, then one box per label.
let mbLabelsAfterSteps (steps: int) : string array =
  let s0 = M.initialSession ()
  let axis = M.fieldBivector M.initialConfig.TiltRad |> bivectorNormal |> vUnit
  let s1 = appendOps (M.stepHelixOps M.initialConfig axis steps) s0
  M.figure defaultCamera M.initialConfig s1 |> DrawnLabels.nodeRows
