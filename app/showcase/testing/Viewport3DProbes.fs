module Fuaran.Showcase.Testing.Viewport3DProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `Viewport3D.fs`.
//  Imported by `test/viewport3D.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI.Types
open Fuaran.UI.Drawing3D

module VP = Fuaran.Showcase.Viewport3D
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Compute live structural metrics for the default portal frame:
/// `[| span; eaveHeight; ridgeHeight; bayDepth; roofPitchDeg; rafterLength; footprintArea; roofSurfaceArea; totalMemberLength; memberCount |]`.
let vp3dInitialMetrics () : float array =
  let m = VP.computeMetrics VP.defaultParams

  [| m.Span
     m.EaveHeight
     m.RidgeHeight
     m.BayDepth
     m.RoofPitchDeg
     m.RafterLength
     m.FootprintArea
     m.RoofSurfaceArea
     m.TotalMemberLength
     float m.MemberCount |]

/// Round-trip the default `FrameParams` through 2D handle coordinates and back:
/// `[| span; eaveHeight; ridgeRise; bayDepth; bays |]`.
let vp3dHandleRoundTrip () : float array =
  let ex, ey, ry, bx = VP.handleCoordsFromParams VP.defaultParams
  let p = VP.paramsFromHandleCoords ex ey ry bx VP.defaultParams.Bays
  [| p.Span; p.EaveHeight; p.RidgeRise; p.BayDepth; float p.Bays |]

/// Reshape the 3D structural frame from 2D elevation handle coordinates and return
/// `[| span; eaveHeight; ridgeHeight; bayDepth; roofPitchDeg; totalMemberLength; memberCount |]`.
let vp3dReshapeFromHandles (eaveX: float) (eaveY: float) (ridgeY: float) (bayX: float) (bays: int) : float array =
  let p = VP.paramsFromHandleCoords eaveX eaveY ridgeY bayX bays
  let m = VP.computeMetrics p

  [| m.Span
     m.EaveHeight
     m.RidgeHeight
     m.BayDepth
     m.RoofPitchDeg
     m.TotalMemberLength
     float m.MemberCount |]

/// Canonical wire JSON of the 3D Perspective shaded `Drawing` node.
let vp3dPerspectiveWire () : string =
  CJson.encodeNode (
    VP.viewportFigure VP.defaultCamera VP.ProjectionChoice.Perspective VP.ShadingMode.Shaded VP.defaultParams
  )

/// Canonical wire JSON of the 3D Orthographic shaded `Drawing` node.
let vp3dOrthographicWire () : string =
  CJson.encodeNode (
    VP.viewportFigure VP.defaultCamera VP.ProjectionChoice.Orthographic VP.ShadingMode.Shaded VP.defaultParams
  )

/// Canonical wire JSON of the 3D Perspective wireframe `Drawing` node.
let vp3dWireframeWire () : string =
  CJson.encodeNode (
    VP.viewportFigure VP.defaultCamera VP.ProjectionChoice.Perspective VP.ShadingMode.Wireframe VP.defaultParams
  )

/// Canonical wire JSON of the linked 2D elevation `Drawing` node with declarative `Handles`.
let vp3dElevationWire () : string =
  CJson.encodeNode (VP.elevationFigure VP.defaultParams VP.ShadingMode.Shaded)

/// Project front-gable and rear-gable eave points at `FrontElevation` under both
/// `Perspective` and `Orthographic` projection modes:
/// `[| perspFrontX; perspRearX; orthoFrontX; orthoRearX |]`.
let vp3dProjectionForeshortening () : float array =
  let frontCamState = VP.presetCamera VP.CameraPreset.FrontElevation
  let perspCam = VP.cameraFor frontCamState VP.ProjectionChoice.Perspective
  let orthoCam = VP.cameraFor frontCamState VP.ProjectionChoice.Orthographic
  let halfSpan = VP.defaultParams.Span * 0.5
  let halfLen = float VP.defaultParams.Bays * VP.defaultParams.BayDepth * 0.5
  let frontEave = Vec3.create halfSpan VP.defaultParams.EaveHeight halfLen
  let rearEave = Vec3.create halfSpan VP.defaultParams.EaveHeight (-halfLen)

  let screenX cam pt =
    Project.projectPointRaw cam VP.viewportViewBox pt
    |> Option.map (fun p -> p.Screen.X)
    |> Option.defaultValue 0.0

  [| screenX perspCam frontEave
     screenX perspCam rearEave
     screenX orthoCam frontEave
     screenX orthoCam rearEave |]

/// Project a point directly on the front of the structural frame before and after
/// positive horizontal (`+10`) and vertical (`+10`) viewBox drags using the
/// declared `DrawingSpec.Manipulation` sensitivities in both Perspective and
/// Orthographic modes:
/// `[| perspDsxRight; perspDsyDown; orthoDsxRight; orthoDsyDown; sensX; sensY |]`.
let vp3dOrbitDragResponse () : float array =
  let manip = VP.viewportManipulation
  let sensX = manip.X |> Option.bind _.Sensitivity |> Option.defaultValue 0.0
  let sensY = manip.Y |> Option.bind _.Sensitivity |> Option.defaultValue 0.0

  let baseCam = VP.cameraFor VP.defaultCamera VP.ProjectionChoice.Perspective
  let basis = Camera3D.basis baseCam
  let frontPt = Vec3.add baseCam.Target (Vec3.scale 3.5 (Vec3.negate basis.Forward))

  let projectScreen (proj: VP.ProjectionChoice) (state: CameraState) =
    Project.projectPointRaw (VP.cameraFor state proj) VP.viewportViewBox frontPt
    |> Option.map (fun p -> p.Screen.X, p.Screen.Y)
    |> Option.defaultValue (0.0, 0.0)

  let rightState =
    { VP.defaultCamera with
        Yaw = VP.defaultCamera.Yaw + 10.0 * sensX }

  let downState =
    { VP.defaultCamera with
        Pitch = VP.defaultCamera.Pitch + 10.0 * sensY }

  let p0x, p0y = projectScreen VP.ProjectionChoice.Perspective VP.defaultCamera
  let pRightX, _ = projectScreen VP.ProjectionChoice.Perspective rightState
  let _, pDownY = projectScreen VP.ProjectionChoice.Perspective downState

  let o0x, o0y = projectScreen VP.ProjectionChoice.Orthographic VP.defaultCamera
  let oRightX, _ = projectScreen VP.ProjectionChoice.Orthographic rightState
  let _, oDownY = projectScreen VP.ProjectionChoice.Orthographic downState

  [| pRightX - p0x; pDownY - p0y; oRightX - o0x; oDownY - o0y; sensX; sensY |]

/// Verify movable `Camera3D.Target` panning shifts both the world target and the
/// projected screen position of the front ridge apex:
/// `[| targetShiftDist; dsx; dsy |]`.
let vp3dTargetPanShift () : float array =
  let baseCam = VP.cameraFor VP.defaultCamera VP.ProjectionChoice.Perspective

  let pannedState =
    { VP.defaultCamera with
        PanX = 1.5
        PanY = -0.75 }

  let pannedCam = VP.cameraFor pannedState VP.ProjectionChoice.Perspective
  let shiftDist = Vec3.distance baseCam.Target pannedCam.Target

  let ridgePt =
    Vec3.create 0.0 (VP.defaultParams.EaveHeight + VP.defaultParams.RidgeRise) 0.0

  let projectPt cam =
    Project.projectPointRaw cam VP.viewportViewBox ridgePt
    |> Option.map (fun p -> p.Screen.X, p.Screen.Y)
    |> Option.defaultValue (0.0, 0.0)

  let s0x, s0y = projectPt baseCam
  let s1x, s1y = projectPt pannedCam
  [| shiftDist; s1x - s0x; s1y - s0y |]

/// The labels the 3D viewport draws at the page's opening view (the default
/// camera, Perspective, Shaded, and the frame the default handle positions
/// describe), as `DrawnLabels.rows`: the viewBox, then one box per label.
let vp3dOpeningLabels () : string array =
  let ex, ey, ry, bx = VP.handleCoordsFromParams VP.defaultParams
  let p = VP.paramsFromHandleCoords ex ey ry bx VP.defaultParams.Bays

  VP.viewportFigure VP.defaultCamera VP.ProjectionChoice.Perspective VP.ShadingMode.Shaded p
  |> DrawnLabels.nodeRows
