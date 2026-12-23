module Fuaran.Showcase.Testing.Charts3DPageProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `Charts3DPage.fs` (Phase 3264).
//  Imported by `test/charts3dExhibit.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI.Types
open Fuaran.UI.Charts3D

module C3D = Fuaran.Showcase.Charts3DPage
module Validate = Fuaran.UI.PreEmitValidate
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private configFor (mode: string) : C3D.SceneConfig =
  match mode.ToLowerInvariant() with
  | "surface-shaded" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Surface
        PaintMode = C3D.SurfacePaintMode.ShadedForm }
  | "surface-clean" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Surface
        SurfaceGaps = false }
  | "points" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Points }
  | "slice-x" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Slice
        SliceAxis = SliceAcross.X
        SliceLayer = 8 }
  | "slice-y" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Slice
        SliceAxis = SliceAcross.Y
        SliceLayer = 8 }
  | "slice-z" ->
    { C3D.defaultConfig with
        Kind = C3D.SceneKind.Slice
        SliceAxis = SliceAcross.Z
        SliceLayer = 8 }
  | _ -> C3D.defaultConfig

/// Inspect a `Chart3D` configuration:
/// `[| hasNoProblem; summary; stateKeysCsv; tableRowCount; shapeCount; wireValidates |]`.
let c3dInspectMode (mode: string) : string array =
  let chart = C3D.buildChart3D (configFor mode)
  let node: Node<obj> = chart.Node("c3d-probe")
  let drawing = chart.Drawing

  let validates =
    match Validate.validate node with
    | Ok() -> true
    | Error _ -> false

  let totalRows = chart.Table |> Option.map _.RowCount |> Option.defaultValue 0

  let boolStr b = if b then "true" else "false"

  [| boolStr chart.Problem.IsNone
     chart.Summary
     String.concat "," chart.StateKeys
     string totalRows
     string drawing.Shapes.Length
     boolStr validates |]

/// Verify `Chart3D.NodeFrom` responds to turned yaw/pitch values in the reader map.
let c3dTurningChangesWire () : bool =
  let chart = C3D.buildChart3D C3D.defaultConfig
  let restNode: Node<obj> = chart.NodeFrom("c3d-turn-probe", fun _ -> None)

  let turnedMap =
    Map.ofList [ C3D.TurnKey + ".yaw", 0.75; C3D.TurnKey + ".pitch", 0.85 ]

  let turnedNode: Node<obj> =
    chart.NodeFrom("c3d-turn-probe", fun k -> Map.tryFind k turnedMap)

  CJson.encodeNode restNode <> CJson.encodeNode turnedNode
