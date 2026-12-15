module Fuaran.Showcase.Testing.WavefrontTrilaterationProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `WavefrontTrilateration.fs`.
//  Imported by `test/wavefrontTrilateration.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.Showcase.Geo3D

module WT = Fuaran.Showcase.WavefrontTrilateration
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Classify the three-way meet at a given wavefront radius `r`:
/// returns `[| fixKind; circle12Kind; sqRadiusStr |]`.
let wtClassifyAt (radius: float) : string array =
  let s = initSession (WT.seedOpsAt radius)
  let info = WT.analyze s.State

  let fixKind =
    match info.Fix with
    | WT.FixClass.Real _ -> "Real"
    | WT.FixClass.Tangent _ -> "Tangent"
    | WT.FixClass.Imaginary _ -> "Imaginary"
    | WT.FixClass.Degenerate m -> "Degenerate:" + m

  let r2 =
    info.PointPairSqRadius
    |> Option.map (sprintf "%.6f")
    |> Option.defaultValue "none"

  [| fixKind; info.Circle12Kind; r2 |]

/// Expand all three spheres via `GeometricOp.Scale`, rewind one step via
/// `GeometricOps.invert`, verify consecutive `Translate` compaction on E3, and
/// confirm `Scale ×0` refuses with `NonPositiveFactor` without breaking the chain.
let wtStreamLifecycle () : string array =
  let s0 = WT.initialSession ()

  let s1 =
    s0
    |> appendOp (GeometricOp.Translate("e3", (0.0, 0.2, 0.0)))
    |> appendOp (GeometricOp.Translate("e3", (0.0, 0.2, 0.0)))
    |> appendOp (GeometricOp.Translate("e3", (0.0, 0.2, 0.0)))

  let raw1, comp1 = compactedOps s1
  let s2 = s1 |> appendOp (GeometricOp.Scale("e1", WT.e1Centre, 1.25)) |> invertLastOp
  let s3 = s2 |> appendOp (GeometricOp.Scale("e1", WT.e1Centre, 0.0))
  let chainOk, replayOk, _ = verifySession s3

  [| string raw1.Length
     string comp1.Length
     (s3.LastRefusal |> Option.defaultValue "none")
     (if chainOk && replayOk then "ok" else "fault") |]

/// Canonical wire JSON of the 3D Drawing node.
let wtFigureWire () : string =
  CJson.encodeNode (WT.figure defaultCamera true (WT.initialSession ()))

/// The labels the figure draws at the page's opening state, as
/// `DrawnLabels.rows`: the viewBox, then one box per label.
let wtOpeningLabels () : string array =
  WT.figure defaultCamera true (WT.initialSession ()) |> DrawnLabels.nodeRows
