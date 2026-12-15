module Fuaran.Showcase.Viewport3D

// ============================================================================
//  3D Viewport & Handles — domain-neutral CAD preview over `Fuaran.UI.Drawing3D`,
//  declarative `DrawingSpec.Manipulation`, and linked 2D `DrawingSpec.Handles`.
//
//  Every 3D primitive (shaded roof cladding, steel portal frames, truss web
//  struts, tension cross-bracing, base reference grid, world axes, and 3D
//  dimension callouts) lowers deterministically into a pure `Fuaran.UI`
//  `Drawing` node via `Fuaran.UI.Drawing3D.Project.toInteractiveDrawing`.
//
//  Every interaction on the page runs strictly through declarative
//  `Action.SetState` on `StateStore`:
//   * 3D orbit, Shift+drag `Camera3D.Target` pan, zoom, and double-click / `0`
//     reset via `DrawingSpec.Manipulation`.
//   * Live `ProjectionMode.Perspective` <-> `ProjectionMode.Orthographic`
//     switching, `Shaded` <-> `Wireframe` toggling, bay count selection, and
//     camera presets (`Isometric`, `Front Elevation`, `Plan`, `Side`).
//   * Linked 2D side-elevation profile `Drawing` with declarative
//     `DrawingSpec.Handles` so dragging the Ridge, Eave, or Bay handles
//     reshapes the 3D structural frame in real time.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Drawing3D
open Fuaran.UI.Renderer

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── domain-neutral structural frame model ───────────────────────────────────

[<RequireQualifiedAccess>]
type ProjectionChoice =
  | Perspective
  | Orthographic

[<RequireQualifiedAccess>]
type ShadingMode =
  | Shaded
  | Wireframe

[<RequireQualifiedAccess>]
type CameraPreset =
  | Isometric
  | FrontElevation
  | Plan
  | Side

type FrameParams =
  { Span: float
    EaveHeight: float
    RidgeRise: float
    BayDepth: float
    Bays: int }

type FrameMetrics =
  { Span: float
    EaveHeight: float
    RidgeHeight: float
    RidgeRise: float
    BayDepth: float
    Bays: int
    TotalLength: float
    RoofPitchDeg: float
    RafterLength: float
    FootprintArea: float
    RoofSurfaceArea: float
    MemberCount: int
    TotalMemberLength: float }

type StructuralMember =
  { Group: string
    Start: Vec3
    Finish: Vec3
    Colour: string
    Width: float
    Dashed: bool }

let defaultParams: FrameParams =
  { Span = 7.2
    EaveHeight = 2.6
    RidgeRise = 1.5
    BayDepth = 2.8
    Bays = 2 }

// ─── state keys & 2D elevation coordinate mapping ────────────────────────────

let cameraPrefix = "vp3d-cam"

let cameraKeys: CameraManipulationKeys =
  CameraManipulationKeys.withPrefix cameraPrefix

let keyProjection = "vp3d.projection"
let keyShading = "vp3d.shading"
let keyBays = "vp3d.bays"
let keyEaveX = "vp3d.profile.eaveX"
let keyEaveY = "vp3d.profile.eaveY"
let keyRidgeY = "vp3d.profile.ridgeY"
let keyBayX = "vp3d.profile.bayX"

let viewportViewBox: ViewBox =
  { MinX = 0.0
    MinY = 0.0
    Width = 100.0
    Height = 68.0 }

let elevationViewBox: ViewBox =
  { MinX = 0.0
    MinY = 0.0
    Width = 100.0
    Height = 68.0 }

let private elevCenterX = 50.0
let private elevGroundY = 56.0
let private elevScale = 7.5
let private bayTrackMinX = 26.0
let private bayTrackMaxX = 74.0
let private bayTrackY = 63.0
let private bayMinM = 1.8
let private bayMaxM = 4.2
let private bayScale = (bayTrackMaxX - bayTrackMinX) / (bayMaxM - bayMinM)

let private minEaveX = 65.0
let private maxEaveX = 87.5
let private minEaveY = 26.0
let private maxEaveY = 44.0
let private minRidgeY = 9.5
let private maxRidgeY = 38.0

let private clamp (lo: float) (hi: float) (v: float) : float =
  if Limits.isFinite v then max lo (min hi v) else lo

/// Convert structural `FrameParams` into the 2D elevation viewBox handle
/// coordinates `(eaveX, eaveY, ridgeY, bayX)`.
let handleCoordsFromParams (p: FrameParams) : float * float * float * float =
  let eaveX = clamp minEaveX maxEaveX (elevCenterX + (p.Span * 0.5) * elevScale)
  let eaveY = clamp minEaveY maxEaveY (elevGroundY - p.EaveHeight * elevScale)

  let ridgeY =
    clamp minRidgeY maxRidgeY (elevGroundY - (p.EaveHeight + p.RidgeRise) * elevScale)

  let bayX =
    clamp bayTrackMinX bayTrackMaxX (bayTrackMinX + (p.BayDepth - bayMinM) * bayScale)

  eaveX, eaveY, ridgeY, bayX

/// Convert 2D elevation viewBox handle coordinates `(eaveX, eaveY, ridgeY, bayX)`
/// and bay count into sanitized structural `FrameParams`.
let paramsFromHandleCoords (eaveX: float) (eaveY: float) (ridgeY: float) (bayX: float) (bays: int) : FrameParams =
  let ex = clamp minEaveX maxEaveX eaveX
  let ey = clamp minEaveY maxEaveY eaveY
  let ry = clamp minRidgeY maxRidgeY ridgeY
  let bx = clamp bayTrackMinX bayTrackMaxX bayX

  let halfSpan = (ex - elevCenterX) / elevScale
  let eaveH = (elevGroundY - ey) / elevScale
  let rawRidgeH = (elevGroundY - ry) / elevScale
  let rise = max 0.35 (rawRidgeH - eaveH)
  let bayDepth = bayMinM + (bx - bayTrackMinX) / bayScale
  let safeBays = if bays >= 3 then 3 else 2

  { Span = 2.0 * halfSpan
    EaveHeight = eaveH
    RidgeRise = rise
    BayDepth = bayDepth
    Bays = safeBays }

let private defaultEaveX, defaultEaveY, defaultRidgeY, defaultBayX =
  handleCoordsFromParams defaultParams

/// Declarative 2D profile handles driving `Span`, `EaveHeight`, `RidgeHeight`,
/// and `BayDepth` through `Action.SetState` on `StateStore`.
let profileHandles: DrawingHandle list =
  [ { Fuaran.drawingHandle "ridge-handle" "Ridge height" None (Some keyRidgeY) with
        X = Some elevCenterX
        Y = Some defaultRidgeY
        YBounds = Some { Min = minRidgeY; Max = maxRidgeY }
        HitRadius = Some 4.5
        Step = Some 1.0 }
    { Fuaran.drawingHandle "eave-handle" "Span and eave height" (Some keyEaveX) (Some keyEaveY) with
        X = Some defaultEaveX
        Y = Some defaultEaveY
        XBounds = Some { Min = minEaveX; Max = maxEaveX }
        YBounds = Some { Min = minEaveY; Max = maxEaveY }
        HitRadius = Some 4.5
        Step = Some 1.0 }
    { Fuaran.drawingHandle "bay-handle" "Bay depth" (Some keyBayX) None with
        X = Some defaultBayX
        Y = Some bayTrackY
        XBounds =
          Some
            { Min = bayTrackMinX
              Max = bayTrackMaxX }
        HitRadius = Some 4.5
        Step = Some 1.0 } ]

// ─── camera presets, projection & direct grab-the-object orbit polarity ──────

/// Fixed world focus point around which the camera orbits and from which
/// camera-space panning offsets `Camera3D.Target`.
let baseTarget: Vec3 = Vec3.create 0.0 1.8 0.0

let presetCamera (preset: CameraPreset) : CameraState =
  match preset with
  | CameraPreset.Isometric ->
    { Yaw = -0.62
      Pitch = 0.42
      PanX = 0.0
      PanY = 0.0
      Zoom = 1.0 }
  | CameraPreset.FrontElevation ->
    { Yaw = 0.0
      Pitch = 0.0
      PanX = 0.0
      PanY = 0.0
      Zoom = 1.0 }
  | CameraPreset.Plan ->
    { Yaw = 0.0
      Pitch = 1.46
      PanX = 0.0
      PanY = 0.0
      Zoom = 1.0 }
  | CameraPreset.Side ->
    { Yaw = -Math.PI / 2.0
      Pitch = 0.0
      PanX = 0.0
      PanY = 0.0
      Zoom = 1.0 }

let defaultCamera: CameraState = presetCamera CameraPreset.Isometric

let cameraManipulationConfig: CameraManipulationConfig =
  { CameraManipulationConfig.defaults with
      InitialYaw = defaultCamera.Yaw
      InitialPitch = defaultCamera.Pitch
      MinPitch = -1.46
      MaxPitch = 1.46
      OrbitSensitivity = 0.025
      OrbitStep = 0.14
      PanLimit = Some 8.0
      PanSensitivity = 0.05
      PanStep = 0.25
      InitialZoom = defaultCamera.Zoom
      MinZoom = 0.45
      MaxZoom = 3.0
      Reset = true }

/// Declarative five-channel orbit / Shift+drag pan / zoom / reset manipulation
/// slot bound to `vp3d-cam.{yaw,pitch,panX,panY,zoom}`.
///
/// In `Fuaran.UI.Drawing3D` 0.114.0, `Camera3D.orientYawPitch` applies
/// `x1 = cos(yaw)*X - sin(yaw)*Z` and `y2 = cos(pitch)*Y - sin(pitch)*z1` with
/// `sy = cy - y2 * scale`. Flipping both `X` (`-orbitSens`) and `Y` (`+orbitSens`)
/// sensitivity signs ensures direct grab-the-object polarity on both axes:
/// dragging right rotates the front face right (`+sx`), and dragging down rotates
/// the front face downward (`+sy`).
let viewportManipulation: DrawingManipulation =
  let m = Camera3D.manipulation cameraKeys cameraManipulationConfig

  { m with
      X =
        m.X
        |> Option.map (fun x ->
          { x with
              Sensitivity = x.Sensitivity |> Option.map (fun s -> -(abs s)) })
      Y =
        m.Y
        |> Option.map (fun y ->
          { y with
              Sensitivity = y.Sensitivity |> Option.map abs }) }

/// Build a `Camera3D` for `state` and `projection` using `Camera3D.orientYawPitch`,
/// movable `Target` panning (`PanX`, `PanY`), and zoom scaling.
let cameraFor (state: CameraState) (projection: ProjectionChoice) : Camera3D =
  let mode =
    match projection with
    | ProjectionChoice.Perspective -> ProjectionMode.Perspective 36.0
    | ProjectionChoice.Orthographic -> ProjectionMode.Orthographic 4.9

  Camera3D.defaults
  |> Camera3D.withTarget baseTarget
  |> Camera3D.withDistance 15.0
  |> Camera3D.withProjection mode
  |> Camera3D.withOrient (Camera3D.orientYawPitch state.Yaw state.Pitch)
  |> Camera3D.applyPanZoom state.PanX state.PanY state.Zoom

// ─── 3D braced roof truss / structural portal frame construction ─────────────

/// Enumerate every 3D structural steel member of the parametric portal frame.
let buildMembers (p: FrameParams) : StructuralMember list =
  let halfSpan = p.Span * 0.5
  let eaveH = p.EaveHeight
  let ridgeH = p.EaveHeight + p.RidgeRise
  let totalLen = float p.Bays * p.BayDepth
  let zStart = -totalLen * 0.5
  let frameZ i = zStart + float i * p.BayDepth

  let mk group a b colour width dashed : StructuralMember =
    { Group = group
      Start = a
      Finish = b
      Colour = colour
      Width = width
      Dashed = dashed }

  let portalFrames =
    [ for i in 0 .. p.Bays do
        let z = frameZ i
        let leftBase = Vec3.create (-halfSpan) 0.0 z
        let rightBase = Vec3.create halfSpan 0.0 z
        let leftEave = Vec3.create (-halfSpan) eaveH z
        let rightEave = Vec3.create halfSpan eaveH z
        let ridge = Vec3.create 0.0 ridgeH z
        let tieMid = Vec3.create 0.0 eaveH z
        let leftMidRafter = Vec3.lerp 0.5 leftEave ridge
        let rightMidRafter = Vec3.lerp 0.5 rightEave ridge

        // Columns
        yield mk "column" leftBase leftEave "var(--fuaran-surface-ink)" 0.85 false
        yield mk "column" rightBase rightEave "var(--fuaran-surface-ink)" 0.85 false
        // Main rafters
        yield mk "rafter" leftEave ridge "var(--fuaran-chart-series-1)" 0.80 false
        yield mk "rafter" rightEave ridge "var(--fuaran-chart-series-1)" 0.80 false
        // Bottom tie chord
        yield mk "tie" leftEave rightEave "var(--fuaran-surface-secondary-ink)" 0.55 false
        // King post
        yield mk "web" tieMid ridge "var(--fuaran-surface-secondary-ink)" 0.52 false
        // Diagonal Fink truss struts
        yield mk "web" tieMid leftMidRafter "var(--fuaran-surface-muted-ink)" 0.44 false
        yield mk "web" tieMid rightMidRafter "var(--fuaran-surface-muted-ink)" 0.44 false ]

  let longitudinalAndBracing =
    [ for b in 0 .. p.Bays - 1 do
        let z0 = frameZ b
        let z1 = frameZ (b + 1)
        let lBase0 = Vec3.create (-halfSpan) 0.0 z0
        let lBase1 = Vec3.create (-halfSpan) 0.0 z1
        let rBase0 = Vec3.create halfSpan 0.0 z0
        let rBase1 = Vec3.create halfSpan 0.0 z1
        let lEave0 = Vec3.create (-halfSpan) eaveH z0
        let lEave1 = Vec3.create (-halfSpan) eaveH z1
        let rEave0 = Vec3.create halfSpan eaveH z0
        let rEave1 = Vec3.create halfSpan eaveH z1
        let ridge0 = Vec3.create 0.0 ridgeH z0
        let ridge1 = Vec3.create 0.0 ridgeH z1
        let lPurlin0 = Vec3.lerp 0.5 lEave0 ridge0
        let lPurlin1 = Vec3.lerp 0.5 lEave1 ridge1
        let rPurlin0 = Vec3.lerp 0.5 rEave0 ridge0
        let rPurlin1 = Vec3.lerp 0.5 rEave1 ridge1

        // Eaves beams, ridge beam, and mid-slope purlins
        yield mk "eave-beam" lEave0 lEave1 "var(--fuaran-surface-ink)" 0.62 false
        yield mk "eave-beam" rEave0 rEave1 "var(--fuaran-surface-ink)" 0.62 false
        yield mk "ridge-beam" ridge0 ridge1 "var(--fuaran-chart-series-2)" 0.72 false
        yield mk "purlin" lPurlin0 lPurlin1 "var(--fuaran-surface-secondary-ink)" 0.42 false
        yield mk "purlin" rPurlin0 rPurlin1 "var(--fuaran-surface-secondary-ink)" 0.42 false

        // Wall X-bracing & roof wind bracing in outer bays
        if b = 0 || b = p.Bays - 1 then
          yield mk "brace" lBase0 lEave1 "var(--fuaran-chart-series-4)" 0.36 true
          yield mk "brace" lBase1 lEave0 "var(--fuaran-chart-series-4)" 0.36 true
          yield mk "brace" rBase0 rEave1 "var(--fuaran-chart-series-4)" 0.36 true
          yield mk "brace" rBase1 rEave0 "var(--fuaran-chart-series-4)" 0.36 true

        if b = 0 then
          yield mk "roof-brace" lEave0 ridge1 "var(--fuaran-chart-series-4)" 0.34 true
          yield mk "roof-brace" lEave1 ridge0 "var(--fuaran-chart-series-4)" 0.34 true
          yield mk "roof-brace" rEave0 ridge1 "var(--fuaran-chart-series-4)" 0.34 true
          yield mk "roof-brace" rEave1 ridge0 "var(--fuaran-chart-series-4)" 0.34 true ]

  portalFrames @ longitudinalAndBracing

/// Compute exact geometric dimensions and total steel member length for `p`.
let computeMetrics (p: FrameParams) : FrameMetrics =
  let halfSpan = p.Span * 0.5
  let ridgeH = p.EaveHeight + p.RidgeRise
  let totalLen = float p.Bays * p.BayDepth
  let rafterLen = sqrt (halfSpan * halfSpan + p.RidgeRise * p.RidgeRise)
  let pitchDeg = Math.Atan2(p.RidgeRise, halfSpan) * 180.0 / Math.PI
  let members = buildMembers p
  let totalMemberLen = members |> List.sumBy (fun m -> Vec3.distance m.Start m.Finish)

  { Span = p.Span
    EaveHeight = p.EaveHeight
    RidgeHeight = ridgeH
    RidgeRise = p.RidgeRise
    BayDepth = p.BayDepth
    Bays = p.Bays
    TotalLength = totalLen
    RoofPitchDeg = pitchDeg
    RafterLength = rafterLen
    FootprintArea = p.Span * totalLen
    RoofSurfaceArea = 2.0 * rafterLen * totalLen
    MemberCount = members.Length
    TotalMemberLength = totalMemberLen }

/// Build the domain-neutral `Scene3D` for the braced structural portal frame.
let buildScene3D (p: FrameParams) (shading: ShadingMode) : Scene3D =
  let metrics = computeMetrics p
  let halfSpan = p.Span * 0.5
  let eaveH = p.EaveHeight
  let ridgeH = metrics.RidgeHeight
  let totalLen = metrics.TotalLength
  let zStart = -totalLen * 0.5
  let zEnd = totalLen * 0.5
  let frameZ i = zStart + float i * p.BayDepth
  let members = buildMembers p
  let isWireframe = shading = ShadingMode.Wireframe

  let gridHalfX = max 5.6 (halfSpan + 1.4)
  let gridHalfZ = max 4.8 (totalLen * 0.5 + 1.4)

  let baseGrid =
    let st =
      Style3D.defaults
      |> Style3D.withStroke "var(--fuaran-surface-rule)"
      |> Style3D.withStrokeWidth 0.24
      |> Style3D.withOpacity (if isWireframe then 0.38 else 0.55)
      |> (if isWireframe then
            Style3D.withoutFill
          else
            Style3D.withFill "var(--fuaran-tone-subdued-bg)")

    Primitive3D.planePatch (Vec3.create 0.0 0.0 0.0) Vec3.unitY gridHalfX gridHalfZ 8 st

  let worldAxes =
    let axesOrigin = Vec3.create (-gridHalfX + 0.35) 0.04 (-gridHalfZ + 0.35)

    let axStyle =
      Style3D.defaults
      |> Style3D.withoutStroke
      |> Style3D.withStrokeWidth 0.42
      |> Style3D.withOpacity 0.85
      |> Style3D.withFontSize 2.9

    Primitive3D.Axes3D(axesOrigin, 1.8, Some("X", "Y", "Z"), axStyle)

  let roofPanels =
    if isWireframe then
      []
    else
      let panelStyle =
        Style3D.defaults
        |> Style3D.withFill "#3b82f6"
        |> Style3D.withStroke "var(--fuaran-chart-series-1)"
        |> Style3D.withStrokeWidth 0.26
        |> Style3D.withOpacity 0.34
        |> Style3D.withShaded true

      let gableStyle =
        Style3D.defaults
        |> Style3D.withFill "#93c5fd"
        |> Style3D.withStroke "var(--fuaran-chart-series-1)"
        |> Style3D.withStrokeWidth 0.2
        |> Style3D.withOpacity 0.16
        |> Style3D.withShaded true

      [ for b in 0 .. p.Bays - 1 do
          let z0 = frameZ b
          let z1 = frameZ (b + 1)
          let lEave0 = Vec3.create (-halfSpan) eaveH z0
          let lEave1 = Vec3.create (-halfSpan) eaveH z1
          let rEave0 = Vec3.create halfSpan eaveH z0
          let rEave1 = Vec3.create halfSpan eaveH z1
          let ridge0 = Vec3.create 0.0 ridgeH z0
          let ridge1 = Vec3.create 0.0 ridgeH z1

          yield Primitive3D.polygon [ lEave0; ridge0; ridge1; lEave1 ] panelStyle
          yield Primitive3D.polygon [ ridge0; rEave0; rEave1; ridge1 ] panelStyle

        // Front and rear gable infill triangles
        yield
          Primitive3D.polygon
            [ Vec3.create (-halfSpan) eaveH zEnd
              Vec3.create halfSpan eaveH zEnd
              Vec3.create 0.0 ridgeH zEnd ]
            gableStyle

        yield
          Primitive3D.polygon
            [ Vec3.create halfSpan eaveH zStart
              Vec3.create (-halfSpan) eaveH zStart
              Vec3.create 0.0 ridgeH zStart ]
            gableStyle ]

  let memberPrims =
    members
    |> List.map (fun m ->
      let baseStyle =
        Style3D.defaults
        |> Style3D.withStroke m.Colour
        |> Style3D.withStrokeWidth (if isWireframe then m.Width * 0.92 else m.Width)
        |> Style3D.withOpacity (if isWireframe then 0.92 else 0.96)
        |> Style3D.withDepthFade isWireframe

      let style =
        if m.Dashed then
          Style3D.withDashPattern 1.3 0.9 baseStyle
        else
          baseStyle

      Primitive3D.segment m.Start m.Finish style)

  let jointMarkers =
    let baseplateStyle =
      Style3D.defaults
      |> Style3D.withFill "var(--fuaran-surface-ink)"
      |> Style3D.withStroke "var(--fuaran-surface-bg)"
      |> Style3D.withStrokeWidth 0.25

    let eaveJointStyle =
      Style3D.defaults
      |> Style3D.withFill "var(--fuaran-chart-series-1)"
      |> Style3D.withStroke "var(--fuaran-surface-bg)"
      |> Style3D.withStrokeWidth 0.28

    let ridgeJointStyle =
      Style3D.defaults
      |> Style3D.withFill "var(--fuaran-chart-series-2)"
      |> Style3D.withStroke "var(--fuaran-surface-bg)"
      |> Style3D.withStrokeWidth 0.28

    [ for i in 0 .. p.Bays do
        let z = frameZ i
        yield Primitive3D.point (Vec3.create (-halfSpan) 0.0 z) 0.72 baseplateStyle
        yield Primitive3D.point (Vec3.create halfSpan 0.0 z) 0.72 baseplateStyle
        yield Primitive3D.point (Vec3.create (-halfSpan) eaveH z) 0.75 eaveJointStyle
        yield Primitive3D.point (Vec3.create halfSpan eaveH z) 0.75 eaveJointStyle
        yield Primitive3D.point (Vec3.create 0.0 ridgeH z) 0.85 ridgeJointStyle ]

  let dimCallouts =
    let dimLineStyle =
      Style3D.defaults
      |> Style3D.withStroke "var(--fuaran-surface-secondary-ink)"
      |> Style3D.withStrokeWidth 0.28
      |> Style3D.withOpacity 0.78
      |> Style3D.withDashPattern 1.1 0.8

    let dimLabelStyle =
      Style3D.defaults
      |> Style3D.withFill "var(--fuaran-surface-ink)"
      |> Style3D.withoutStroke
      |> Style3D.withFontSize 2.65
      |> Style3D.withTextAnchor TextAnchor.Middle

    let spanZ = zEnd + 0.72
    let heightX = halfSpan + 0.72

    [ Primitive3D.segment (Vec3.create (-halfSpan) 0.03 spanZ) (Vec3.create halfSpan 0.03 spanZ) dimLineStyle
      Primitive3D.label
        (Vec3.create 0.0 0.03 spanZ)
        (TextSource.Literal(sprintf "Span %.2f m" p.Span))
        (0.0, 2.8)
        dimLabelStyle
      Primitive3D.segment (Vec3.create heightX 0.0 zEnd) (Vec3.create heightX ridgeH zEnd) dimLineStyle
      Primitive3D.label
        (Vec3.create heightX (ridgeH * 0.55) zEnd)
        (TextSource.Literal(sprintf "Ridge %.2f m" ridgeH))
        (6.4, 0.0)
        { dimLabelStyle with
            TextAnchor = Some TextAnchor.Start }
      Primitive3D.segment
        (Vec3.create heightX 0.03 zStart)
        (Vec3.create heightX 0.03 (zStart + p.BayDepth))
        dimLineStyle
      Primitive3D.label
        (Vec3.create heightX 0.03 (zStart + p.BayDepth * 0.5))
        (TextSource.Literal(sprintf "Bay %.2f m" p.BayDepth))
        (5.5, 2.2)
        { dimLabelStyle with
            TextAnchor = Some TextAnchor.Start } ]

  let title = "3D braced structural portal frame CAD preview"

  let desc =
    sprintf
      "Parametric %d-bay portal frame: span %.2f m, eave %.2f m, ridge %.2f m, pitch %.1f deg, bay %.2f m."
      p.Bays
      p.Span
      p.EaveHeight
      ridgeH
      metrics.RoofPitchDeg
      p.BayDepth

  Scene3D.create viewportViewBox (baseGrid :: worldAxes :: (roofPanels @ memberPrims @ jointMarkers @ dimCallouts))
  |> Scene3D.withTitleText title
  |> Scene3D.withDescriptionText desc

/// Lower the 3D structural CAD scene into an interactive `Fuaran.UI` `Drawing`
/// node with declarative `DrawingSpec.Manipulation`.
let viewportFigure
  (camState: CameraState)
  (projection: ProjectionChoice)
  (shading: ShadingMode)
  (p: FrameParams)
  : Node<obj> =
  let cam = cameraFor camState projection
  let scene = buildScene3D p shading
  Project.toInteractiveDrawing "viewport-3d-drawing" cam viewportManipulation scene

// ─── linked 2D elevation profile drawing with declarative Handles ────────────

let private round2 (v: float) : float = Math.Round(v * 100.0) / 100.0

let private drawPaint
  (fill: string option)
  (stroke: string option)
  (strokeWidth: float option)
  (opacity: float option)
  : DrawStyle =
  let bind v =
    v |> Option.map (fun x -> Binding.Static(Some x))

  { Defaults.drawStyle with
      Fill = bind fill
      Stroke = bind stroke
      StrokeWidth = bind strokeWidth
      Opacity = bind opacity }

/// Linked 2D portal cross-section and bay-depth profile `Drawing` carrying
/// declarative `DrawingSpec.Handles`. Dragging any handle writes directly to
/// `StateStore` via `Action.SetState` and reshapes the 3D structure live.
let elevationFigure (p: FrameParams) (shading: ShadingMode) : Node<obj> =
  let metrics = computeMetrics p
  let eaveX, eaveY, ridgeY, bayX = handleCoordsFromParams p
  let leftX = elevCenterX - (eaveX - elevCenterX)
  let rightX = eaveX
  let midLeftX = (leftX + elevCenterX) * 0.5
  let midRightX = (rightX + elevCenterX) * 0.5
  let midRafterY = (eaveY + ridgeY) * 0.5

  let gridLines =
    [ for m in 1..6 do
        let y = elevGroundY - float m * elevScale

        if y >= 8.0 then
          yield
            Shape.Line(
              8.0,
              round2 y,
              92.0,
              round2 y,
              drawPaint None (Some "var(--fuaran-surface-rule)") (Some 0.25) (Some 0.9)
            )
      // Centerline
      yield
        Shape.Line(
          elevCenterX,
          7.5,
          elevCenterX,
          elevGroundY + 1.5,
          drawPaint None (Some "var(--fuaran-chart-neutral)") (Some 0.3) (Some 0.7)
        )
      // Ground slab baseline
      yield
        Shape.Line(
          8.0,
          elevGroundY,
          92.0,
          elevGroundY,
          drawPaint None (Some "var(--fuaran-surface-secondary-ink)") (Some 0.7) None
        ) ]

  let roofFill =
    if shading = ShadingMode.Shaded then
      [ Shape.Polygon(
          [ { X = round2 leftX; Y = round2 eaveY }
            { X = elevCenterX; Y = round2 ridgeY }
            { X = round2 rightX; Y = round2 eaveY } ],
          drawPaint (Some "var(--fuaran-chart-series-1)") (Some "var(--fuaran-chart-series-1)") (Some 0.3) (Some 0.22)
        ) ]
    else
      []

  let trussLines =
    [ // Columns
      Shape.Line(
        round2 leftX,
        elevGroundY,
        round2 leftX,
        round2 eaveY,
        drawPaint None (Some "var(--fuaran-surface-ink)") (Some 1.2) None
      )
      Shape.Line(
        round2 rightX,
        elevGroundY,
        round2 rightX,
        round2 eaveY,
        drawPaint None (Some "var(--fuaran-surface-ink)") (Some 1.2) None
      )
      // Rafters
      Shape.Line(
        round2 leftX,
        round2 eaveY,
        elevCenterX,
        round2 ridgeY,
        drawPaint None (Some "var(--fuaran-chart-series-1)") (Some 1.1) None
      )
      Shape.Line(
        round2 rightX,
        round2 eaveY,
        elevCenterX,
        round2 ridgeY,
        drawPaint None (Some "var(--fuaran-chart-series-1)") (Some 1.1) None
      )
      // Tie chord, king post, and diagonal struts
      Shape.Line(
        round2 leftX,
        round2 eaveY,
        round2 rightX,
        round2 eaveY,
        drawPaint None (Some "var(--fuaran-surface-secondary-ink)") (Some 0.7) None
      )
      Shape.Line(
        elevCenterX,
        round2 eaveY,
        elevCenterX,
        round2 ridgeY,
        drawPaint None (Some "var(--fuaran-surface-secondary-ink)") (Some 0.65) None
      )
      Shape.Line(
        elevCenterX,
        round2 eaveY,
        round2 midLeftX,
        round2 midRafterY,
        drawPaint None (Some "var(--fuaran-surface-muted-ink)") (Some 0.55) None
      )
      Shape.Line(
        elevCenterX,
        round2 eaveY,
        round2 midRightX,
        round2 midRafterY,
        drawPaint None (Some "var(--fuaran-surface-muted-ink)") (Some 0.55) None
      ) ]

  let bayGauge =
    [ Shape.Line(
        bayTrackMinX,
        bayTrackY,
        bayTrackMaxX,
        bayTrackY,
        drawPaint None (Some "var(--fuaran-surface-rule)") (Some 1.2) None
      )
      Shape.Line(
        bayTrackMinX,
        bayTrackY,
        round2 bayX,
        bayTrackY,
        drawPaint None (Some "var(--fuaran-chart-series-4)") (Some 1.4) None
      )
      Shape.Label(
        bayTrackMinX - 2.0,
        bayTrackY + 1.0,
        TextSource.Literal "Bay 1.8m",
        { drawPaint (Some "var(--fuaran-surface-secondary-ink)") None None None with
            FontSize = Some 2.5
            TextAnchor = Some TextAnchor.End }
      )
      Shape.Label(
        bayTrackMaxX + 2.0,
        bayTrackY + 1.0,
        TextSource.Literal "4.2m",
        { drawPaint (Some "var(--fuaran-surface-secondary-ink)") None None None with
            FontSize = Some 2.5
            TextAnchor = Some TextAnchor.Start }
      ) ]

  let handleVisuals =
    let labelStyle colour anchor =
      { drawPaint (Some colour) None None None with
          FontSize = Some 2.75
          TextAnchor = Some anchor }

    [ // Ridge handle indicator
      Shape.Circle(
        elevCenterX,
        round2 ridgeY,
        2.0,
        drawPaint (Some "var(--fuaran-chart-series-2)") (Some "var(--fuaran-surface-bg)") (Some 0.55) None
      )
      Shape.Label(
        elevCenterX + 3.0,
        round2 (ridgeY - 1.4),
        TextSource.Literal(sprintf "Ridge %.2f m (%.1f°)" metrics.RidgeHeight metrics.RoofPitchDeg),
        labelStyle "var(--fuaran-chart-series-2)" TextAnchor.Start
      )
      // Eave handle indicator
      Shape.Circle(
        round2 rightX,
        round2 eaveY,
        2.0,
        drawPaint (Some "var(--fuaran-chart-series-1)") (Some "var(--fuaran-surface-bg)") (Some 0.55) None
      )
      Shape.Label(
        round2 (min 96.0 (rightX + 2.8)),
        round2 (eaveY + 1.0),
        TextSource.Literal(sprintf "Eave %.2f m" p.EaveHeight),
        labelStyle "var(--fuaran-chart-series-1)" TextAnchor.Start
      )
      // Span readout centered below ground
      Shape.Label(
        elevCenterX,
        59.4,
        TextSource.Literal(sprintf "Span %.2f m  ·  Bay %.2f m × %d" p.Span p.BayDepth p.Bays),
        labelStyle "var(--fuaran-surface-ink)" TextAnchor.Middle
      )
      // Bay handle indicator
      Shape.Circle(
        round2 bayX,
        bayTrackY,
        1.9,
        drawPaint (Some "var(--fuaran-chart-series-4)") (Some "var(--fuaran-surface-bg)") (Some 0.55) None
      ) ]

  Fuaran.drawingSpec
    "viewport-2d-elevation"
    { Defaults.drawing with
        ViewBox = elevationViewBox
        Shapes = gridLines @ roofFill @ trussLines @ bayGauge @ handleVisuals
        Title = Some(TextSource.Literal "2D portal frame cross-section and bay depth profile handles")
        Description =
          Some(
            TextSource.Literal(
              sprintf
                "Interactive 2D profile: span %.2f m, eave %.2f m, ridge %.2f m, bay depth %.2f m."
                p.Span
                p.EaveHeight
                metrics.RidgeHeight
                p.BayDepth
            )
          ) }
  |> Fuaran.withHandles profileHandles

// ─── pure StateStore readers & declarative Action.SetState helpers ───────────

let private allStateKeys: Set<string> =
  [ cameraKeys.YawKey
    cameraKeys.PitchKey
    cameraKeys.PanXKey
    cameraKeys.PanYKey
    cameraKeys.ZoomKey
    Some keyProjection
    Some keyShading
    Some keyBays
    Some keyEaveX
    Some keyEaveY
    Some keyRidgeY
    Some keyBayX ]
  |> List.choose id
  |> Set.ofList

let private readFloatKey (sources: BindingResolver.BindingSources) (key: string) (fallback: float) : float =
  match BindingResolver.resolveScalarFloat sources (Binding.State(key, None)) with
  | BindingResolver.Resolved v when Limits.isFinite v -> v
  | _ -> fallback

/// The camera, projection, shading and frame the page's own scope store holds:
/// every control on the page writes there through `Action.SetState`.
let private readLiveState (snapshot: Map<string, obj>) : CameraState * ProjectionChoice * ShadingMode * FrameParams =
  let sources =
    { BindingResolver.empty with
        State = snapshot }

  let tryRead (key: string) : float option =
    match BindingResolver.resolveScalarFloat sources (Binding.State(key, None)) with
    | BindingResolver.Resolved v when Limits.isFinite v -> Some v
    | _ -> None

  let cam = CameraState.fromReader cameraKeys defaultCamera tryRead

  let projection =
    match Map.tryFind keyProjection snapshot |> Option.map string with
    | Some "orthographic" -> ProjectionChoice.Orthographic
    | _ -> ProjectionChoice.Perspective

  let shading =
    match Map.tryFind keyShading snapshot |> Option.map string with
    | Some "wireframe" -> ShadingMode.Wireframe
    | _ -> ShadingMode.Shaded

  let eaveX = readFloatKey sources keyEaveX defaultEaveX
  let eaveY = readFloatKey sources keyEaveY defaultEaveY
  let ridgeY = readFloatKey sources keyRidgeY defaultRidgeY
  let bayX = readFloatKey sources keyBayX defaultBayX
  let bays = int (Math.Round(readFloatKey sources keyBays (float defaultParams.Bays)))
  let frameParams = paramsFromHandleCoords eaveX eaveY ridgeY bayX bays

  cam, projection, shading, frameParams

let private presetAction (preset: CameraPreset) : Action<obj> =
  let st = presetCamera preset

  let setOpt keyOpt value =
    keyOpt |> Option.map (fun k -> Action.setState k (JFloat value))

  [ setOpt cameraKeys.YawKey st.Yaw
    setOpt cameraKeys.PitchKey st.Pitch
    setOpt cameraKeys.PanXKey st.PanX
    setOpt cameraKeys.PanYKey st.PanY
    setOpt cameraKeys.ZoomKey st.Zoom ]
  |> List.choose id
  |> Action.chain

let private resetGeometryAction: Action<obj> =
  Action.chain
    [ Action.setState keyEaveX (JFloat defaultEaveX)
      Action.setState keyEaveY (JFloat defaultEaveY)
      Action.setState keyRidgeY (JFloat defaultRidgeY)
      Action.setState keyBayX (JFloat defaultBayX)
      Action.setState keyBays (JFloat(float defaultParams.Bays)) ]

// ─── pure Fuaran.UI composition helpers (zero raw HTML) ──────────────────────

let private uiButton (id: string) (label: string) (active: bool) (action: Action<obj>) : Node<obj> =
  let ctor =
    if active then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  ctor
    id
    { Defaults.button<obj> with
        Label = TextSource.Literal label
        OnClick = action }

let private uiRow (id: string) (gap: int) (children: Node<obj> list) : Node<obj> =
  Fuaran.box
    id
    { Defaults.box<obj> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<obj> list) : Node<obj> =
  Fuaran.box
    id
    { Defaults.box<obj> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCard (id: string) (heading: string) (children: Node<obj> list) : Node<obj> =
  Fuaran.box
    id
    { Defaults.box<obj> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<obj> =
  let esc (s: string) = s.Replace("|", "\\|")
  let hdrLine = "| " + String.concat " | " (headers |> List.map esc) + " |"

  let sepLine =
    "| " + String.concat " | " (headers |> List.map (fun _ -> "---")) + " |"

  let bodyLines =
    rows
    |> List.map (fun r -> "| " + String.concat " | " (r |> List.map esc) + " |")

  Fuaran.markdown id (String.concat "\n" (hdrLine :: sepLine :: bodyLines))

// ─── the page: a pure Fuaran MVU component ───────────────────────────────────

/// What the page's scope store holds, as the view reads it.
type private Live = CameraState * ProjectionChoice * ShadingMode * FrameParams

type private Model = { ScopeId: string; Live: Live }

[<RequireQualifiedAccess>]
type private Msg =
  | LiveChanged of Live
  | NoOp

let private view (model: Model) : Node<obj> =
  let camState, projection, shading, frameParams = model.Live
  let cam = cameraFor camState projection
  let metrics = computeMetrics frameParams
  let drawing3d = viewportFigure camState projection shading frameParams
  let drawing2d = elevationFigure frameParams shading

  let projLabel =
    match projection with
    | ProjectionChoice.Perspective -> "Perspective (36° FOV)"
    | ProjectionChoice.Orthographic -> "Orthographic (parallel)"

  let shadingLabel =
    match shading with
    | ShadingMode.Shaded -> "Shaded roof panels"
    | ShadingMode.Wireframe -> "Wireframe (depth-faded)"

  let radToDeg r = r * 180.0 / Math.PI

  let toolbarModeRow =
    uiRow
      "vp3d-mode-row"
      6
      [ uiButton
          "vp3d-proj-persp"
          "Perspective"
          (projection = ProjectionChoice.Perspective)
          (Action.setState keyProjection (JStr "perspective"))
        uiButton
          "vp3d-proj-ortho"
          "Orthographic"
          (projection = ProjectionChoice.Orthographic)
          (Action.setState keyProjection (JStr "orthographic"))
        uiButton
          "vp3d-shade-shaded"
          "Shaded"
          (shading = ShadingMode.Shaded)
          (Action.setState keyShading (JStr "shaded"))
        uiButton
          "vp3d-shade-wire"
          "Wireframe"
          (shading = ShadingMode.Wireframe)
          (Action.setState keyShading (JStr "wireframe"))
        uiButton "vp3d-bays-2" "2 Bays" (frameParams.Bays = 2) (Action.setState keyBays (JFloat 2.0))
        uiButton "vp3d-bays-3" "3 Bays" (frameParams.Bays = 3) (Action.setState keyBays (JFloat 3.0)) ]

  let toolbarPresetRow =
    uiRow
      "vp3d-preset-row"
      6
      [ uiButton "vp3d-preset-iso" "Isometric" false (presetAction CameraPreset.Isometric)
        uiButton "vp3d-preset-front" "Front Elevation" false (presetAction CameraPreset.FrontElevation)
        uiButton "vp3d-preset-plan" "Plan" false (presetAction CameraPreset.Plan)
        uiButton "vp3d-preset-side" "Side" false (presetAction CameraPreset.Side)
        uiButton "vp3d-reset-geom" "Reset Frame" false resetGeometryAction ]

  let stagesRow =
    uiRow
      "vp3d-stages"
      12
      [ uiCard
          "vp3d-card-3d"
          "3D CAD Viewport (Fuaran.UI.Drawing3D)"
          [ drawing3d
            Fuaran.text
              "vp3d-hint-3d"
              "Drag or arrow keys to orbit · Shift+drag to pan target · Ctrl+wheel or +/− to zoom · Double-click or 0 to reset" ]
        uiCard
          "vp3d-card-2d"
          "2D Elevation Profile (DrawingSpec.Handles)"
          [ drawing2d
            Fuaran.text
              "vp3d-hint-2d"
              "Drag the orange Ridge, blue Eave, or green Bay handles (or focus + arrow keys) to reshape the 3D frame live" ] ]

  let statusCallout =
    Fuaran.callout
      "vp3d-status"
      { Defaults.callout with
          Heading = Some(TextSource.Literal(sprintf "%s · %s" projLabel shadingLabel))
          Body =
            TextSource.Literal(
              sprintf
                "Span %.2f m · Eave %.2f m · Ridge %.2f m (pitch %.1f°) · %d bays × %.2f m = %.2f m · %d members (%.1f m total steel) · Camera yaw %.0f°, pitch %.0f°, zoom %.2f×, target (%.2f, %.2f, %.2f)."
                metrics.Span
                metrics.EaveHeight
                metrics.RidgeHeight
                metrics.RoofPitchDeg
                metrics.Bays
                metrics.BayDepth
                metrics.TotalLength
                metrics.MemberCount
                metrics.TotalMemberLength
                (radToDeg camState.Yaw)
                (radToDeg camState.Pitch)
                camState.Zoom
                cam.Target.X
                cam.Target.Y
                cam.Target.Z
            ) }

  let workspaceTree =
    uiStack "vp3d-workspace" 10 [ toolbarModeRow; toolbarPresetRow; stagesRow; statusCallout ]

  let metricRows =
    [ [ "Clear Span"
        sprintf "%.2f m" metrics.Span
        "Driven by 2D Eave handle (`vp3d.profile.eaveX`)" ]
      [ "Eave Height"
        sprintf "%.2f m" metrics.EaveHeight
        "Driven by 2D Eave handle (`vp3d.profile.eaveY`)" ]
      [ "Ridge Height"
        sprintf "%.2f m (rise %.2f m)" metrics.RidgeHeight metrics.RidgeRise
        "Driven by 2D Ridge handle (`vp3d.profile.ridgeY`)" ]
      [ "Roof Pitch"
        sprintf "%.1f°" metrics.RoofPitchDeg
        "Exact `atan2(ridgeRise, span / 2)`" ]
      [ "Rafter Length"
        sprintf "%.2f m per slope" metrics.RafterLength
        "Hypotenuse from eave to ridge" ]
      [ "Bay Depth & Total Length"
        sprintf "%.2f m × %d bays = %.2f m" metrics.BayDepth metrics.Bays metrics.TotalLength
        "Driven by 2D Bay handle (`vp3d.profile.bayX`) & bay toggle" ]
      [ "Footprint / Roof Surface Area"
        sprintf "%.1f m² / %.1f m²" metrics.FootprintArea metrics.RoofSurfaceArea
        "Plan footprint and combined cladding area" ]
      [ "Steel Member Count & Length"
        sprintf "%d members · %.2f m" metrics.MemberCount metrics.TotalMemberLength
        "Sum of exact 3D `Vec3.distance` across all struts and chords" ]
      [ "Camera Projection & Target"
        sprintf "%s · (%.2f, %.2f, %.2f)" projLabel cam.Target.X cam.Target.Y cam.Target.Z
        "Updated declaratively via `DrawingSpec.Manipulation` (`Action.SetState`)" ] ]

  let stagePanel =
    Exhibit.panelTree
      "vp3d-stage-panel"
      "Interactive 3D viewport & linked 2D profile handles"
      "Orbit, pan, zoom, switch between Perspective and Orthographic projection, or drag the 2D elevation handles on the right to reshape the structural portal frame in real time."
      [ workspaceTree ]

  let metricsPanel =
    Exhibit.panelTree
      "vp3d-metrics-panel"
      "Live structural dimensions & camera state"
      "Every dimension below recomputes from the same parametric 3D frame lowered into the SVG viewport."
      [ uiTable "vp3d-metrics-table" [ "Quantity"; "Live Reading"; "Source" ] metricRows ]

  Exhibit.shellTree
    "viewport-3d"
    "3D Viewport & Handles"
    "General-purpose 3D CAD and structural preview rendered as typed data. Fuaran.UI.Drawing3D projects a parametric 3D braced portal frame — shaded roof panels, trusses, cross-bracing, reference grid, axes, and dimension callouts — directly into an inline SVG Drawing node with declarative orbit, Shift+drag target panning, zoom, and reset. Beside it, a linked 2D elevation Drawing carries declarative handles that write to StateStore via Action.SetState so dragging the cross-section reshapes the 3D frame live."
    [ stagePanel
      metricsPanel
      Exhibit.wireDrawerTree
        "vp3d-viewport-wire"
        "The 3D viewport, as the Drawing node the renderer drew"
        (CJson.encodeNode drawing3d)
      Exhibit.wireDrawerTree
        "vp3d-elevation-wire"
        "The 2D elevation profile, as the Drawing node with Handles"
        (CJson.encodeNode drawing2d) ]
    [ Exhibit.Claim.Verified
        "The 3D braced portal frame, shaded roof panels, base grid, world axes, and dimension callouts are projected from domain-neutral Scene3D primitives by Fuaran.UI.Drawing3D using Camera3D.orientYawPitch, Perspective and Orthographic ProjectionMode, Lambertian shading, near-plane clipping, and painter's depth sorting."
      Exhibit.Claim.Verified
        "3D orbit, Shift+drag Camera3D.Target panning, zoom, double-click/0 reset (DrawingSpec.Manipulation), projection and shading switches, camera presets, and all three 2D profile handles (DrawingSpec.Handles) run strictly through declarative Action.SetState on StateStore with zero host pointer or drag interop."
      Exhibit.Claim.Verified
        "Every toolbar button, status callout, metrics table, and both interactive Drawings are authored as pure Fuaran.UI nodes rendered by Fuaran.UI.Renderer, with zero network egress and canonical wire bytes exposed in both drawers."
      Exhibit.Claim.Limit
        "Fuaran.UI.Drawing3D lowers scenes to 2D SVG shapes ordered by painter's algorithm rather than a per-pixel WebGL z-buffer, so overlapping polygons sort by mean depth instead of splitting along intersection lines."
      Exhibit.Claim.Limit
        "The structural table reports exact geometric dimensions and member lengths only; it does not perform load, wind, or finite-element stress calculations." ]

open Fuaran.MVU
open Fuaran.UI.MVU

[<RequireQualifiedAccess>]
type private Resource = ScopeStore of scopeId: string

let private liveKind: EffectKind =
  { Id = "viewport-3d/live"
    Shape = Stream
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [ "live" ] }

/// Emit what the scope store holds whenever a control writes one of its keys.
let private startResource (_key: ResourceKey) (res: Resource) : Started<Msg> =
  match res with
  | Resource.ScopeStore scopeId ->
    { Invocation =
        { Kind = liveKind.Id
          Args = Some scopeId
          Destination = Local }
      Start =
        fun emit ->
          let inst = StateStore.forScope scopeId

          let unsub =
            inst.SubscribeKeys(allStateKeys, fun () -> emit "live" (Msg.LiveChanged(readLiveState (inst.Snapshot()))))

          { new IDisposable with
              member _.Dispose() = unsub () } }

let private componentSpec: Component<string, Model, Msg, NoEffect, Resource, TreeView<Msg>> =
  { Init =
      fun scopeId ->
        { ScopeId = scopeId
          Live = readLiveState Map.empty },
        []
    Update =
      fun _ msg model ->
        match msg with
        | Msg.LiveChanged live -> { model with Live = live }, []
        | Msg.NoOp -> model, []
    Resources = fun model -> Map [ ResourceKey [ "live"; model.ScopeId ], Resource.ScopeStore model.ScopeId ]
    View = fun model -> view model |> Node.mapMsg (fun _ -> Msg.NoOp) |> TreeView.ofTree }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun _ -> invalidOp "viewport-3d declares no commands") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
