module Fuaran.Showcase.Testing.MethodOfImagesProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `MethodOfImages.fs`.
//  Imported by `test/methodOfImages.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.UI.Drawing3D
open Fuaran.Showcase.Geo3D

module MI = Fuaran.Showcase.MethodOfImages
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Compute Kelvin image analysis for the initial apparatus:
/// `[| imageX; imageY; imageZ; imageCharge; surfacePotentialResidual; invCircleR; invSphereR |]`.
let miInitialAnalysis () : float array =
  let s = MI.initialSession ()
  let info = MI.analyze 1.0 s.State
  let ix, iy, iz = info.ImagePos |> Option.defaultValue (0.0, 0.0, 0.0)
  let qp = info.ImageCharge |> Option.defaultValue 0.0
  let res = info.SurfaceResidual |> Option.defaultValue 1.0
  let cr = info.InvertedCircleRadius |> Option.defaultValue 0.0
  let sr = info.InvertedSphereRadius |> Option.defaultValue 0.0
  [| ix; iy; iz; qp; res; cr; sr |]

/// Move the charge across the conducting sphere boundary and return the
/// `Sphere.side` label before and after, plus whether the image moved outside.
let miCrossBoundary () : string array =
  let s0 = MI.initialSession ()
  let before = MI.analyze 1.0 s0.State
  // Translate charge from x = 2.55 to x = 0.75 (inside radius 1.35 sphere)
  let s1 = appendOp (GeometricOp.Translate("charge", (-1.8, 0.0, 0.0))) s0
  let after = MI.analyze 1.0 s1.State
  let imgDist = after.ImagePos |> Option.map vNorm |> Option.defaultValue 0.0

  let sideStr s =
    match s with
    | Some sd -> sprintf "%A" sd
    | None -> "none"

  [| sideStr before.Side
     sideStr after.Side
     (if imgDist > after.ConductorRadius then
        "outside"
      else
        "inside") |]

/// Test `GeometricOps.compact` merging consecutive Translates and stopping at Scale,
/// plus `GeometricOps.invert` refusing `Remove` with `NotInvertible("Remove")`.
let miOpsAndRefusal () : string array =
  let s0 = MI.initialSession ()

  let s1 =
    s0
    |> appendOp (GeometricOp.Translate("charge", (-0.2, 0.0, 0.0)))
    |> appendOp (GeometricOp.Translate("charge", (-0.2, 0.0, 0.0)))
    |> appendOp (GeometricOp.Translate("charge", (-0.2, 0.0, 0.0)))

  let raw1, comp1 = compactedOps s1
  let s2 = s1 |> appendOp (GeometricOp.Remove "sheet") |> invertLastOp
  let chainOk, replayOk, _ = verifySession s2

  [| string raw1.Length
     string comp1.Length
     (s2.LastRefusal |> Option.defaultValue "none")
     (if chainOk && replayOk then "ok" else "fault") |]

/// Canonical wire JSON of the 3D Drawing node.
let miFigureWire () : string =
  CJson.encodeNode (MI.figure defaultCamera 1.0 true (MI.initialSession ()))

/// Project a point on the front face of the conducting sphere before and after
/// positive horizontal (`+10`) and vertical (`+10`) viewBox drags using the
/// declared `DrawingSpec.Manipulation` sensitivities:
/// `[| dsxRight; dsyDown; sensX; sensY |]`.
let miOrbitDragResponse () : float array =
  let manip = cameraManipulation MI.cameraPrefix
  let sensX = manip.X |> Option.bind _.Sensitivity |> Option.defaultValue 0.0
  let sensY = manip.Y |> Option.bind _.Sensitivity |> Option.defaultValue 0.0

  // World point directly on the front face of the conducting sphere at defaultCamera.
  let c = cos (-defaultCamera.Yaw)
  let s = sin (-defaultCamera.Yaw)
  let frontPt = Vec3.create (1.35 * s) (-1.35 * c) 0.0

  let projectScreen (state: CameraState) =
    Project.projectPointRaw (cameraFor state) defaultViewBox frontPt
    |> Option.map _.Screen
    |> Option.defaultValue { X = 0.0; Y = 0.0 }

  let p0 = projectScreen defaultCamera

  let pRight =
    projectScreen
      { defaultCamera with
          Yaw = defaultCamera.Yaw + 10.0 * sensX }

  let pDown =
    projectScreen
      { defaultCamera with
          Pitch = defaultCamera.Pitch + 10.0 * sensY }

  [| pRight.X - p0.X; pDown.Y - p0.Y; sensX; sensY |]

/// The labels the figure draws at the page's opening state, as
/// `DrawnLabels.rows`: the viewBox, then one box per label.
let miOpeningLabels () : string array =
  MI.figure defaultCamera 1.0 true (MI.initialSession ()) |> DrawnLabels.nodeRows
