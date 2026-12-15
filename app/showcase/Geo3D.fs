module Fuaran.Showcase.Geo3D

// ============================================================================
//  Thin consumer-side CGA-to-`Fuaran.UI.Drawing3D` adapter, declarative
//  `DrawingSpec.Manipulation` camera wiring, and `GeometricAlgebraOps` stream
//  helpers for the 3D geometric-algebra physics exhibits (Magnetic Bivector,
//  Method of Images, Wavefront Trilateration).
//
//  Every geometric object, product, versor and op-stream transition comes from
//  `Fuaran.Compute.GeometricAlgebra`, `Fuaran.Compute.GeometricAlgebraOps` and
//  `Fuaran.Core.OpStream`. All 3D projection, near-plane clipping, directional
//  shading, painter's depth sorting, and camera-space pan/zoom math delegate
//  directly to `Fuaran.UI.Drawing3D`, with a CGA `Rotor` sandwich product
//  supplied as `Camera3D.Orient`.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Drawing3D
open Fuaran.UI.Renderer
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps

// ─── basic 3D vector helpers ─────────────────────────────────────────────────

type V3 = float * float * float

let toVec3 ((x, y, z): V3) : Vec3 = Vec3.create x y z
let vAdd ((ax, ay, az): V3) ((bx, by, bz): V3) : V3 = ax + bx, ay + by, az + bz
let vSub ((ax, ay, az): V3) ((bx, by, bz): V3) : V3 = ax - bx, ay - by, az - bz
let vScale (s: float) ((x, y, z): V3) : V3 = s * x, s * y, s * z
let vDot ((ax, ay, az): V3) ((bx, by, bz): V3) : float = ax * bx + ay * by + az * bz

let vCross ((ax, ay, az): V3) ((bx, by, bz): V3) : V3 =
  ay * bz - az * by, az * bx - ax * bz, ax * by - ay * bx

let vNorm (v: V3) : float = sqrt (vDot v v)

let vUnit (v: V3) : V3 =
  let n = vNorm v
  if n > 1e-12 then vScale (1.0 / n) v else 0.0, 0.0, 1.0

/// Two orthonormal vectors spanning the plane perpendicular to `n`.
let tangentFrame (n: V3) : V3 * V3 =
  let u = vUnit n
  let _, _, uz = u
  let refVec = if abs uz < 0.9 then 0.0, 0.0, 1.0 else 1.0, 0.0, 0.0
  let e1 = vUnit (vCross refVec u)
  let e2 = vCross u e1
  e1, e2

// ─── bits & formatting ───────────────────────────────────────────────────────

let private hexDigits = "0123456789abcdef"

/// IEEE 754 bit pattern of a double as 16 lowercase hex digits.
let bitsOf (x: float) : string =
  let u = uint64 (BitConverter.DoubleToInt64Bits x)

  String.init 16 (fun i ->
    let nibble = int ((u >>> (60 - 4 * i)) &&& 15UL)
    string hexDigits.[nibble])

let fmt3 ((x, y, z): V3) : string = sprintf "(%.2f, %.2f, %.2f)" x y z

// ─── Cl(4,1) Euclidean multivector helpers ───────────────────────────────────
// Basis order:
//   grade 1: 1=n0, 2=e1, 3=e2, 4=e3, 5=n∞
//   grade 2: 10=e1∧e2, 11=e1∧e3, 13=e2∧e3
//   grade 3: 22=e1∧e2∧e3 (Euclidean pseudoscalar I3)

let idxE1 = 2
let idxE2 = 3
let idxE3 = 4
let idxE12 = 10
let idxE13 = 11
let idxE23 = 13
let idxI3 = 22

/// Build a Euclidean 1-vector `x e1 + y e2 + z e3` inside Cl(4,1).
let vecMv ((x, y, z): V3) : Multivector =
  Multivector.init (fun i ->
    match i with
    | 2 -> x
    | 3 -> y
    | 4 -> z
    | _ -> 0.0)

/// Read the Euclidean 1-vector components `(e1, e2, e3)` from a multivector.
let mvToVec (m: Multivector) : V3 =
  Multivector.coefficient idxE1 m, Multivector.coefficient idxE2 m, Multivector.coefficient idxE3 m

/// Build a Euclidean 2-blade `b12 (e1∧e2) + b13 (e1∧e3) + b23 (e2∧e3)` inside Cl(4,1).
let bivMv (b12: float, b13: float, b23: float) : Multivector =
  Multivector.init (fun i ->
    match i with
    | 10 -> b12
    | 11 -> b13
    | 13 -> b23
    | _ -> 0.0)

/// Read the Euclidean bivector coefficients `(e1∧e2, e1∧e3, e2∧e3)` from a multivector.
let mvToBiv (m: Multivector) : float * float * float =
  Multivector.coefficient idxE12 m, Multivector.coefficient idxE13 m, Multivector.coefficient idxE23 m

/// The Euclidean 3D pseudoscalar `I3 = e1 ∧ e2 ∧ e3`.
let pseudoscalar3: Multivector = Multivector.basis idxI3

/// Euclidean dual of a bivector `B`: `B * I3` gives the axial direction
/// corresponding to `B`'s circulation plane (`e2∧e1 = -e1∧e2 -> +e3`).
let bivectorNormal (b: Multivector) : V3 =
  Multivector.geometricProduct b pseudoscalar3 |> mvToVec

// ─── CGA Rotor camera adapter over Fuaran.UI.Drawing3D ───────────────────────

let defaultViewBox: ViewBox =
  { MinX = 0.0
    MinY = 0.0
    Width = 100.0
    Height = 68.0 }

/// Default initial camera channel values for the 3D physics exhibits.
let defaultCamera: CameraState =
  { Yaw = -0.58
    Pitch = 0.42
    PanX = 0.0
    PanY = 0.0
    Zoom = 1.0 }

/// Build the camera's rotation as a composed CGA `Rotor`: yaw about world `e3`,
/// then pitch about camera horizontal `e1`.
let cgaRotor (yaw: float) (pitch: float) : Rotor =
  let rYaw =
    match Rotor.ofAxisAngle (0.0, 0.0, 1.0) yaw with
    | Ok r -> r
    | Error _ -> Rotor.ofMultivector (Multivector.ofScalar 1.0)

  let rPitch =
    match Rotor.ofAxisAngle (1.0, 0.0, 0.0) (pitch - Math.PI / 2.0) with
    | Ok r -> r
    | Error _ -> Rotor.ofMultivector (Multivector.ofScalar 1.0)

  Rotor.compose rPitch rYaw

/// Lift a CGA `Rotor` sandwich product into `Camera3D.Orient`.
let rotorOrient (rotor: Rotor) : Vec3 -> Vec3 =
  fun (v: Vec3) ->
    match Point.up (v.X, v.Y, v.Z) with
    | Ok cp ->
      match Rotor.applyToPoint rotor cp |> Point.coordinates with
      | Ok(cx, cy, cz) -> Vec3.create cx cy cz
      | Error _ -> v
    | Error _ -> v

/// Construct a `Fuaran.UI.Drawing3D.Camera3D` driven by the CGA `Rotor` for
/// `(Yaw, Pitch)` with camera-space `(PanX, PanY)` and `Zoom` applied.
let cameraFor (state: CameraState) : Camera3D =
  Camera3D.defaults
  |> Camera3D.withOrient (rotorOrient (cgaRotor state.Yaw state.Pitch))
  |> Camera3D.withDistance 12.0
  |> Camera3D.withProjection (ProjectionMode.Perspective 32.0)
  |> Camera3D.applyPanZoom state.PanX state.PanY state.Zoom

let cameraManipulationConfig: CameraManipulationConfig =
  { CameraManipulationConfig.defaults with
      InitialYaw = defaultCamera.Yaw
      InitialPitch = defaultCamera.Pitch
      MinPitch = -1.35
      MaxPitch = 1.35
      OrbitSensitivity = 0.025
      OrbitStep = 0.14
      PanLimit = Some 8.0
      PanSensitivity = 0.04
      PanStep = 0.2
      InitialZoom = defaultCamera.Zoom
      MinZoom = 0.4
      MaxZoom = 3.0
      Reset = true }

let cameraKeys (prefix: string) : CameraManipulationKeys =
  CameraManipulationKeys.withPrefix prefix

/// The five camera channel keys under `prefix`, as the renderer writes them.
let cameraStateKeySet (prefix: string) : Set<string> =
  let keys = cameraKeys prefix

  [ keys.YawKey; keys.PitchKey; keys.PanXKey; keys.PanYKey; keys.ZoomKey ]
  |> List.choose id
  |> Set.ofList

/// Declarative five-channel orbit/pan/zoom/reset `DrawingManipulation` slot
/// bound to `<prefix>.{yaw,pitch,panX,panY,zoom}`.
/// Positive pitch tilts the CGA rotor's front face downward (`+sy` on screen),
/// so positive `Y` sensitivity keeps vertical drag aligned with horizontal drag
/// (grab-the-object feel on both axes).
let cameraManipulation (prefix: string) : DrawingManipulation =
  let m = Camera3D.manipulation (cameraKeys prefix) cameraManipulationConfig

  { m with
      Y =
        m.Y
        |> Option.map (fun y ->
          { y with
              Sensitivity = y.Sensitivity |> Option.map abs }) }

/// Read the current `CameraState` for `prefix` from a state store snapshot: a
/// placed page's drawing writes its camera channels to its own scope's store.
let readCameraStateFrom (snapshot: Map<string, obj>) (prefix: string) : CameraState =
  let sources =
    { BindingResolver.empty with
        State = snapshot }

  let tryRead (key: string) : float option =
    match BindingResolver.resolveScalarFloat sources (Binding.State(key, None)) with
    | BindingResolver.Resolved v when Limits.isFinite v -> Some v
    | _ -> None

  CameraState.fromReader (cameraKeys prefix) defaultCamera tryRead

// ─── thin CGA-to-Primitive3D adapter ─────────────────────────────────────────

/// Orthogonal world axes (`e₁`, `e₂`, `e₃`) plus an origin marker.
let axesPrimitives (extent: float) : Primitive3D list =
  let axisStyle =
    Style3D.defaults
    |> Style3D.withoutStroke
    |> Style3D.withStrokeWidth 0.32
    |> Style3D.withOpacity 0.55
    |> Style3D.withFontSize 2.8

  [ Primitive3D.Axes3D(Vec3.zero, extent, Some("e₁", "e₂", "e₃"), axisStyle)
    Primitive3D.point
      Vec3.zero
      0.55
      (Style3D.defaults
       |> Style3D.withFill "var(--fuaran-surface-muted-ink)"
       |> Style3D.withoutStroke
       |> Style3D.withOpacity 0.6) ]

/// 3D line segment between two world points.
let segmentPrimitive (a: V3) (b: V3) (colour: string) (width: float) (opacity: float) : Primitive3D =
  Style3D.defaults
  |> Style3D.withStroke colour
  |> Style3D.withStrokeWidth width
  |> Style3D.withOpacity opacity
  |> Primitive3D.segment (toVec3 a) (toVec3 b)

/// 3D arrow from `origin` to `origin + vec`, with an optional tip label.
let arrowPrimitives
  (origin: V3)
  (vec: V3)
  (colour: string)
  (width: float)
  (opacity: float)
  (label: string option)
  : Primitive3D list =
  let tip = vAdd origin vec

  let style =
    Style3D.defaults
    |> Style3D.withStroke colour
    |> Style3D.withFill colour
    |> Style3D.withStrokeWidth width
    |> Style3D.withOpacity opacity

  [ yield Primitive3D.Arrow3D(toVec3 origin, toVec3 tip, 2.4, style)
    match label with
    | Some text ->
      let labelPos = vAdd origin (vScale 1.12 vec)

      yield
        Primitive3D.label
          (toVec3 labelPos)
          (TextSource.Literal text)
          (0.0, 0.0)
          (Style3D.defaults
           |> Style3D.withFill colour
           |> Style3D.withoutStroke
           |> Style3D.withFontSize 3.1
           |> Style3D.withTextAnchor TextAnchor.Middle)
    | None -> () ]

/// 3D point marker (dot + optional highlight ring + optional label).
let pointPrimitives
  (pos: V3)
  (radius: float)
  (fill: string)
  (ring: string option)
  (label: string option)
  : Primitive3D list =
  let p = toVec3 pos

  [ match ring with
    | Some rc ->
      yield
        Primitive3D.point
          p
          (radius * 1.75)
          (Style3D.defaults
           |> Style3D.withFill "none"
           |> Style3D.withStroke rc
           |> Style3D.withStrokeWidth 0.55
           |> Style3D.withOpacity 0.9)
    | None -> ()
    yield
      Primitive3D.point
        p
        radius
        (Style3D.defaults
         |> Style3D.withFill fill
         |> Style3D.withStroke "var(--fuaran-surface-bg)"
         |> Style3D.withStrokeWidth 0.35)
    match label with
    | Some text ->
      yield
        Primitive3D.label
          p
          (TextSource.Literal text)
          (radius + 1.4, -radius * 0.6)
          (Style3D.defaults
           |> Style3D.withFill fill
           |> Style3D.withoutStroke
           |> Style3D.withFontSize 3.0
           |> Style3D.withTextAnchor TextAnchor.Start)
    | None -> () ]

// ─── labels that keep clear of one another ───────────────────────────────────

/// The box `(left, top, right, bottom)` a drawn label's glyphs occupy, measured
/// as the projection measures a label against the drawing's edge: the language
/// tier's `TextMetrics.width` placed by the anchor, one line of the chart style's
/// line height standing on the baseline.
let private labelBox (x: float) (y: float) (text: string) (style: DrawStyle) : float * float * float * float =
  let size = style.FontSize |> Option.defaultValue 0.0
  let w = TextMetrics.width size text

  let left =
    match style.TextAnchor with
    | Some TextAnchor.Middle -> x - w / 2.0
    | Some TextAnchor.End -> x - w
    | _ -> x

  left, y - TextMetrics.lineHeight size Charts.ChartStyle.defaults.TextLineHeightFactor, left + w, y

/// The boxes of the labels `prims` draw through `cam`.
let private drawnLabelBoxes (cam: Camera3D) (prims: Primitive3D list) : (float * float * float * float) list =
  (Project.project cam (Scene3D.create defaultViewBox prims)).Shapes
  |> List.choose (fun shape ->
    match shape with
    | Shape.Label(x, y, TextSource.Literal s, style) -> Some(labelBox x y s style)
    | _ -> None)

let private boxesMeet (l1, t1, r1, b1) (l2, t2, r2, b2) : bool =
  l1 < r2 && l2 < r1 && t1 < b2 && t2 < b1

/// Whether a primitive is a text label.
let isLabelPrimitive (p: Primitive3D) : bool =
  match p with
  | Primitive3D.Label3D _ -> true
  | _ -> false

/// Place `labels` (each a `Label3D`) so that no two drawn labels overlap. The
/// labels `drawn` lowers to (its `Label3D`s and its axis captions) stand where
/// they are; each of `labels`, in order, is tried
/// at its own place, then one of its lines below it, then one above, and takes
/// the first place whose drawn box meets no label already drawn. A label with no
/// such place is withheld. A label clear at its own place is drawn exactly there,
/// so it returns to its own place the moment what crowded it moves away.
let clearOfDrawnLabels (camState: CameraState) (drawn: Primitive3D list) (labels: Primitive3D list) : Primitive3D list =
  let cam = cameraFor camState

  let moved (dy: float) (p: Primitive3D) : Primitive3D =
    match p with
    | Primitive3D.Label3D(pos, text, (dx, oy), style) -> Primitive3D.Label3D(pos, text, (dx, oy + dy), style)
    | other -> other

  let lineOf (p: Primitive3D) : float =
    match p with
    | Primitive3D.Label3D(_, _, _, style) ->
      TextMetrics.lineHeight (style.FontSize |> Option.defaultValue 0.0) Charts.ChartStyle.defaults.TextLineHeightFactor
    | _ -> 0.0

  let standing = drawnLabelBoxes cam drawn

  labels
  |> List.fold
    (fun (boxes, placed) label ->
      let line = lineOf label

      let place =
        [ 0.0; line; -line ]
        |> List.tryPick (fun dy ->
          let candidate = moved dy label

          match drawnLabelBoxes cam [ candidate ] with
          | [ box ] when boxes |> List.forall (boxesMeet box >> not) -> Some(candidate, box)
          | _ -> None)

      match place with
      | Some(candidate, box) -> box :: boxes, placed @ [ candidate ]
      | None -> boxes, placed)
    (standing, [])
  |> snd

/// Depth-faded 3D polyline curve.
let curvePrimitive (pts: V3 list) (colour: string) (width: float) (opacity: float) : Primitive3D =
  Style3D.defaults
  |> Style3D.withStroke colour
  |> Style3D.withoutFill
  |> Style3D.withStrokeWidth width
  |> Style3D.withOpacity opacity
  |> Style3D.withDepthFade true
  |> Primitive3D.polyline (pts |> List.map toVec3)

/// 3D wireframe circle given by centre, radius and normal vector.
let circleRingPrimitive
  (centre: V3)
  (radius: float)
  (normal: V3)
  (segments: int)
  (colour: string)
  (width: float)
  (opacity: float)
  (dashed: bool)
  : Primitive3D =
  let baseStyle =
    Style3D.defaults
    |> Style3D.withStroke colour
    |> Style3D.withoutFill
    |> Style3D.withStrokeWidth width
    |> Style3D.withOpacity opacity
    |> Style3D.withDepthFade true

  let style =
    if dashed then
      Style3D.withDashPattern 1.4 1.0 baseStyle
    else
      baseStyle

  Primitive3D.Circle3D(toVec3 centre, toVec3 normal, radius, segments, style)

/// Adapt a CGA `Circle` into a `Primitive3D` when it is a finite real round circle.
let cgaCirclePrimitives
  (c: Circle)
  (segments: int)
  (colour: string)
  (width: float)
  (opacity: float)
  : Primitive3D list =
  match Circle.kind 0.0 c, Circle.centre c, Circle.squaredRadius c with
  | Ok(CircleKind.Round Reality.Real), Ok centre, Ok r2 when r2 > 1e-8 && not (Double.IsInfinity r2) ->
    let n = Circle.plane c |> Plane.normal
    [ circleRingPrimitive centre (sqrt r2) n segments colour width opacity false ]
  | _ -> []

/// Adapt a CGA `Sphere` into a shaded wireframe `Primitive3D.Sphere3D` when real.
let cgaSpherePrimitives (s: Sphere) (fill: string) (stroke: string) (opacity: float) : Primitive3D list =
  match Sphere.kind 0.0 s, Sphere.centre s, Sphere.squaredRadius s with
  | Ok(SphereKind.Round Reality.Real), Ok centre, Ok r2 when r2 > 1e-8 && not (Double.IsInfinity r2) ->
    let style =
      Style3D.defaults
      |> Style3D.withFill fill
      |> Style3D.withStroke stroke
      |> Style3D.withStrokeWidth 0.32
      |> Style3D.withOpacity opacity
      |> Style3D.withShaded true

    [ Primitive3D.Sphere3D(toVec3 centre, sqrt r2, 2, style) ]
  | _ -> []

/// Adapt a bounded 3D plane patch into `Primitive3D.PlanePatch3D`.
let planePatchPrimitive
  (origin: V3)
  (normal: V3)
  (halfExtent: float)
  (fill: string)
  (stroke: string)
  (fillOpacity: float)
  (gridSteps: int)
  : Primitive3D =
  let style =
    Style3D.defaults
    |> Style3D.withFill fill
    |> Style3D.withStroke stroke
    |> Style3D.withStrokeWidth 0.35
    |> Style3D.withOpacity fillOpacity
    |> Style3D.withShaded true

  Primitive3D.PlanePatch3D(toVec3 origin, toVec3 normal, halfExtent, halfExtent, gridSteps, style)

/// Adapt an oriented 3D bivector into a shaded `Primitive3D.OrientedDisk3D`
/// surrounded by four tangential circulation arrows showing orientation directly.
let bivectorDiskPrimitives
  (centre: V3)
  (normal: V3)
  (radius: float)
  (circulationSign: float)
  (fill: string)
  (stroke: string)
  : Primitive3D list =
  let u, v = tangentFrame normal
  let dirSign = if circulationSign >= 0.0 then 1.0 else -1.0

  let diskStyle =
    Style3D.defaults
    |> Style3D.withFill fill
    |> Style3D.withStroke stroke
    |> Style3D.withStrokeWidth 0.55
    |> Style3D.withOpacity 0.24
    |> Style3D.withShaded true

  let disk =
    Primitive3D.OrientedDisk3D(toVec3 centre, toVec3 normal, radius, 32, false, diskStyle)

  let arrows =
    [ 0; 1; 2; 3 ]
    |> List.collect (fun k ->
      let a = (float k + 0.25) * Math.PI * 0.5
      let p = vAdd centre (vAdd (vScale (radius * cos a) u) (vScale (radius * sin a) v))
      let tangent = vAdd (vScale (-sin a * dirSign) u) (vScale (cos a * dirSign) v)
      arrowPrimitives p (vScale (radius * 0.42) tangent) stroke 0.6 0.92 None)

  disk :: arrows

/// Adapt a CGA `Line` into a finite `Primitive3D.Segment3D` through its nearest point.
let cgaLinePrimitives
  (line: Line)
  (halfLen: float)
  (colour: string)
  (width: float)
  (opacity: float)
  : Primitive3D list =
  match Line.nearestPoint line with
  | Ok p0 ->
    let d = Line.direction line |> vUnit
    let a = vSub p0 (vScale halfLen d)
    let b = vAdd p0 (vScale halfLen d)
    [ segmentPrimitive a b colour width opacity ]
  | Error _ -> []

/// Project `primitives` through `Fuaran.UI.Drawing3D` using the CGA `Rotor`
/// camera and attach declarative `DrawingSpec.Manipulation` for `camPrefix`.
let projectScene
  (id: string)
  (camPrefix: string)
  (camState: CameraState)
  (title: string)
  (description: string)
  (primitives: Primitive3D list)
  : Node<obj> =
  let cam = cameraFor camState

  Scene3D.create defaultViewBox primitives
  |> Scene3D.withTitleText title
  |> Scene3D.withDescriptionText description
  |> Project.toInteractiveDrawing id cam (cameraManipulation camPrefix)

// ─── pure Fuaran.UI composition helpers ──────────────────────────────────────

/// A Fuaran `Button` node dispatching `msg`, optionally disabled.
let uiButton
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

/// A horizontal wrapping flex row of Fuaran nodes.
let uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

/// A vertical flex stack of Fuaran nodes.
let uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

/// A 3D `Drawing` node above its interaction hint. The drawing's declarative
/// `DrawingSpec.Manipulation` writes the camera channels; nothing here handles a
/// pointer.
let stageTree (hintId: string) (drawingNode: Node<'msg>) : Node<'msg> =
  uiStack
    (hintId + "-stage")
    6
    [ drawingNode
      Fuaran.text
        hintId
        "Drag or arrow keys to orbit (CGA Rotor) · Shift+drag to pan · Ctrl+wheel or +/− to zoom · Double-click or 0 to reset" ]

/// A titled Fuaran `Card` box.
let uiCard (id: string) (heading: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

/// A Fuaran `Callout` node for live physics verdicts and typed refusals.
let uiCallout (id: string) (tone: ToneVariant) (heading: string option) (body: string) : Node<'msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = heading |> Option.map TextSource.Literal
        Body = TextSource.Literal body }
  |> Node.withTone tone

/// A Fuaran `Badge` node.
let uiBadge (id: string) (label: string) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label }
  |> Node.withTone ToneVariant.Info

/// A Fuaran `Fact` key-value readout node.
let uiFact (id: string) (label: string) (value: string) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

/// A Fuaran `Markdown` GFM table (escaped cleanly, rendered by `Fuaran.UI.Renderer`).
let uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  let esc (s: string) = s.Replace("|", "\\|")
  let hdrLine = "| " + String.concat " | " (headers |> List.map esc) + " |"

  let sepLine =
    "| " + String.concat " | " (headers |> List.map (fun _ -> "---")) + " |"

  let bodyLines =
    rows
    |> List.map (fun r -> "| " + String.concat " | " (r |> List.map esc) + " |")

  let md = String.concat "\n" (hdrLine :: sepLine :: bodyLines)
  Fuaran.markdown id md

// ─── GeometricAlgebraOps + OpStream session engine ───────────────────────────

/// Ordinal string naming for `GeometricAlgebraOps`, deterministic on every host.
let stringNaming: Naming<string> =
  { Compare = fun a b -> String.CompareOrdinal(a, b)
    Encode = id
    Decode = fun s -> if String.IsNullOrEmpty s then Error "empty name" else Ok s }

let geoWitness: StreamWitness<GeometricOp<string>, GeometricState<string>, GeometricOpRefusal<string>> =
  GeometricOps.streamWitness stringNaming

/// Canonical SHA-256 hash-chained `OpStream` over `GeometricAlgebraOps`.
let geoStream: Stream<GeometricOp<string>, GeometricState<string>, GeometricOpRefusal<string>> =
  OpStream.canonical OpStream.sha256Hash geoWitness

let emptyGeoState: GeometricState<string> = GeometricState.empty stringNaming

let visitorActor: Actor = Actor.Human "visitor"

/// A live hash-chained `GeometricAlgebraOps` session with a bi-directional
/// replay cursor (`0 <= Cursor <= Records.Length`) for walking backwards and
/// forwards along the immutable stream.
type OpSession =
  { BaseState: GeometricState<string>
    State: GeometricState<string>
    Records: OpRecord<GeometricOp<string>> list
    SeedCount: int
    Cursor: int
    LastRefusal: string option }

[<RequireQualifiedAccess>]
type StreamMsg =
  | JumpToSeed
  | StepBack
  | StepForward
  | JumpToTip

let formatRefusal (r: GeometricOpRefusal<string>) : string =
  match r with
  | GeometricOpRefusal.UnknownName n -> sprintf "UnknownName(%s)" n
  | GeometricOpRefusal.NameAlreadyPresent n -> sprintf "NameAlreadyPresent(%s)" n
  | GeometricOpRefusal.NotANumber n -> sprintf "NotANumber(%s)" n
  | GeometricOpRefusal.NotInvertible op -> sprintf "NotInvertible(%s)" op
  | GeometricOpRefusal.Geometry g -> sprintf "Geometry(%A)" g
  | GeometricOpRefusal.InverseRefused inner -> sprintf "InverseRefused(%A)" inner

let formatOp (op: GeometricOp<string>) : string =
  match op with
  | GeometricOp.Add(n, Form.Point p) -> sprintf "Add %s = Point%s" n (fmt3 p)
  | GeometricOp.Add(n, Form.PointPair(a, b)) -> sprintf "Add %s = PointPair(%s, %s)" n (fmt3 a) (fmt3 b)
  | GeometricOp.Add(n, Form.Line(p, d)) -> sprintf "Add %s = Line(%s, dir %s)" n (fmt3 p) (fmt3 d)
  | GeometricOp.Add(n, Form.Circle(c, r, norm)) -> sprintf "Add %s = Circle(%s, r=%.2f, n=%s)" n (fmt3 c) r (fmt3 norm)
  | GeometricOp.Add(n, Form.Plane(norm, d)) -> sprintf "Add %s = Plane(n=%s, d=%.2f)" n (fmt3 norm) d
  | GeometricOp.Add(n, Form.Sphere(c, r)) -> sprintf "Add %s = Sphere(%s, r=%.2f)" n (fmt3 c) r
  | GeometricOp.Remove n -> sprintf "Remove %s" n
  | GeometricOp.Rotate(n, p, d, a) -> sprintf "Rotate %s by %.2f rad about %s dir %s" n a (fmt3 p) (fmt3 d)
  | GeometricOp.Translate(n, v) -> sprintf "Translate %s by %s" n (fmt3 v)
  | GeometricOp.Scale(n, c, f) -> sprintf "Scale %s ×%.3f about %s" n f (fmt3 c)
  | GeometricOp.Reflect(n, norm, d) -> sprintf "Reflect %s across n=%s d=%.2f" n (fmt3 norm) d
  | GeometricOp.Screw(n, p, d, a, dist) -> sprintf "Screw %s (θ=%.2f rad, d=%.2f) on %s" n a dist (fmt3 p)

/// Create a fresh session by applying initial seed ops onto the empty state.
let initSession (seedOps: GeometricOp<string> list) : OpSession =
  match OpStream.appendMany geoStream visitorActor seedOps emptyGeoState OpStream.empty with
  | Ok(st, recs) ->
    let n = recs.Length

    { BaseState = emptyGeoState
      State = st
      Records = recs
      SeedCount = n
      Cursor = n
      LastRefusal = None }
  | Error(idx, ref) ->
    { BaseState = emptyGeoState
      State = emptyGeoState
      Records = OpStream.empty
      SeedCount = 0
      Cursor = 0
      LastRefusal = Some(sprintf "seed[%d]: %s" idx (formatRefusal ref)) }

/// The prefix of records up to the current replay cursor.
let viewedRecords (s: OpSession) : OpRecord<GeometricOp<string>> list = s.Records |> List.truncate s.Cursor

/// The `GeometricState` at the current replay cursor, computed by `OpStream.replay`.
let viewedState (s: OpSession) : GeometricState<string> =
  if s.Cursor >= s.Records.Length then
    s.State
  else
    match OpStream.replay geoWitness s.BaseState (viewedRecords s) with
    | Ok st -> st
    | Error _ -> s.BaseState

/// Move the replay cursor to `pos` (clamped to `0 .. Records.Length`).
let seekCursor (pos: int) (s: OpSession) : OpSession =
  let clamped = Math.Max(0, Math.Min(s.Records.Length, pos))
  { s with Cursor = clamped }

let stepBack (s: OpSession) : OpSession = seekCursor (s.Cursor - 1) s
let stepForward (s: OpSession) : OpSession = seekCursor (s.Cursor + 1) s
let jumpToSeed (s: OpSession) : OpSession = seekCursor s.SeedCount s
let jumpToTip (s: OpSession) : OpSession = seekCursor s.Records.Length s

let applyStreamMsg (msg: StreamMsg) (s: OpSession) : OpSession =
  match msg with
  | StreamMsg.JumpToSeed -> jumpToSeed s
  | StreamMsg.StepBack -> stepBack s
  | StreamMsg.StepForward -> stepForward s
  | StreamMsg.JumpToTip -> jumpToTip s

/// Append one op onto the tip of the hash-chained stream and advance the cursor
/// to the new tip. Refusals leave the state and stream untouched.
let appendOp (op: GeometricOp<string>) (s: OpSession) : OpSession =
  match OpStream.append geoStream visitorActor op s.State s.Records with
  | Ok(st', recs') ->
    { s with
        State = st'
        Records = recs'
        Cursor = recs'.Length
        LastRefusal = None }
  | Error ref ->
    { s with
        LastRefusal = Some(formatRefusal ref) }

/// Append several ops in order onto the tip of the hash-chained stream.
let appendOps (ops: GeometricOp<string> list) (s: OpSession) : OpSession =
  match OpStream.appendMany geoStream visitorActor ops s.State s.Records with
  | Ok(st', recs') ->
    { s with
        State = st'
        Records = recs'
        Cursor = recs'.Length
        LastRefusal = None }
  | Error(idx, ref) ->
    { s with
        LastRefusal = Some(sprintf "step[%d]: %s" idx (formatRefusal ref)) }

/// Invert the last op at the tip using `GeometricOps.invert` against the pre-op
/// state, and append its exact inverse onto the hash-chained stream (never
/// mutating history).
let invertLastOp (s: OpSession) : OpSession =
  match List.rev s.Records with
  | [] ->
    { s with
        LastRefusal = Some "Stream is empty: nothing to invert." }
  | last :: revPrefix ->
    let prefix = List.rev revPrefix

    match OpStream.replay geoWitness s.BaseState prefix with
    | Error(idx, ref) ->
      { s with
          LastRefusal = Some(sprintf "replay[%d]: %s" idx (formatRefusal ref)) }
    | Ok prevState ->
      match GeometricOps.invert last.Op prevState with
      | Error ref ->
        { s with
            LastRefusal = Some(formatRefusal ref) }
      | Ok invOp -> appendOp invOp s

/// Extract the viewed ops list (up to `Cursor`) and its compacted form via `GeometricOps.compact`.
let compactedOps (s: OpSession) : GeometricOp<string> list * GeometricOp<string> list =
  let raw = viewedRecords s |> List.map _.Op
  raw, GeometricOps.compact raw s.BaseState

/// Check chain integrity via `OpStream.verifyChain` and replay parity via `OpStream.replay`.
let verifySession (s: OpSession) : bool * bool * string =
  let chainOk = OpStream.verifyChain geoStream s.Records

  let replayOk =
    match OpStream.replay geoWitness s.BaseState s.Records with
    | Ok _ -> true
    | Error _ -> false

  let headHash =
    match viewedRecords s |> List.tryLast with
    | Some r -> r.Hash
    | None -> StreamConfig.canonical.Genesis

  chainOk, replayOk, headHash

/// Canonical JSON array of every op's bit-exact `GeometricOps.encode` output.
let encodeOpsJson (ops: GeometricOp<string> list) : string =
  let items = ops |> List.map (GeometricOps.encode stringNaming)
  "[\n  " + String.concat ",\n  " items + "\n]"

/// Coherent op-stream traverse buttons (`|< Seed`, `< Back`, `Forward >`, `>| Tip`)
/// plus `Invert op`, `Reset` and a live cursor/compaction badge — placed right
/// beneath the 3D diagram so changes apply and dis-apply in full view.
let uiTraverseRow
  (prefix: string)
  (session: OpSession)
  (wrapStream: StreamMsg -> 'msg)
  (invertMsg: 'msg)
  (resetMsg: 'msg)
  : Node<'msg> =
  let _, compacted = compactedOps session
  let totalCount = session.Records.Length
  let atTip = session.Cursor >= totalCount
  let atStart = session.Cursor <= 0
  let atSeed = session.Cursor = session.SeedCount

  let cursorLabel =
    if atTip then
      sprintf "Tip %d/%d · %d compacted" session.Cursor totalCount compacted.Length
    else
      sprintf "Step %d/%d · %d compacted" session.Cursor totalCount compacted.Length

  uiRow
    (prefix + "-traverse-row")
    6
    [ uiButton (prefix + "-jump-seed") "|< Seed" Fuaran.secondaryButton atSeed (wrapStream StreamMsg.JumpToSeed)
      uiButton (prefix + "-step-back") "< Back" Fuaran.primaryButton atStart (wrapStream StreamMsg.StepBack)
      uiButton (prefix + "-step-fwd") "Forward >" Fuaran.primaryButton atTip (wrapStream StreamMsg.StepForward)
      uiButton (prefix + "-jump-tip") ">| Tip" Fuaran.secondaryButton atTip (wrapStream StreamMsg.JumpToTip)
      uiButton (prefix + "-invert") "Invert op" Fuaran.secondaryButton (totalCount = 0) invertMsg
      uiButton (prefix + "-reset") "Reset" Fuaran.tertiaryButton false resetMsg
      uiBadge (prefix + "-cursor-inline") cursorLabel ]

/// Optional typed refusal callout placed beside the controls when an op or
/// inversion is refused (state and stream remain unchanged).
let uiRefusalNodes (prefix: string) (session: OpSession) : Node<'msg> list =
  match session.LastRefusal with
  | Some msg ->
    [ uiCallout (prefix + "-refusal-inline") ToneVariant.Critical (Some "Typed refusal (state unchanged)") msg ]
  | None -> []

/// Pure `Fuaran.UI` tree for the op-stream inspection panel: chain verification,
/// cursor hash, and recorded-vs-compacted op tables.
let streamNode (prefix: string) (session: OpSession) : Node<'msg> =
  let rawViewed, compacted = compactedOps session
  let totalCount = session.Records.Length
  let chainOk, replayOk, headHash = verifySession session

  let shortHash =
    if headHash.Length > 16 then
      headHash.Substring(0, 16) + "…"
    else
      headHash

  let saved = rawViewed.Length - compacted.Length
  let atTip = session.Cursor >= totalCount

  let statusRow =
    uiRow
      (prefix + "-status")
      12
      [ uiBadge
          (prefix + "-chain-badge")
          (if chainOk && replayOk then
             "SHA-256 chain verified"
           else
             "Chain fault")
        uiBadge
          (prefix + "-cursor-badge")
          (if atTip then
             sprintf "Live tip · %d / %d ops" session.Cursor totalCount
           else
             sprintf "Time-travel · viewing %d / %d ops" session.Cursor totalCount)
        uiFact (prefix + "-head") "Cursor hash" shortHash false
        uiFact
          (prefix + "-compact-stat")
          "Compaction"
          (sprintf "%d → %d ops (%d merged)" rawViewed.Length compacted.Length saved)
          true ]

  let refusalNodes =
    match session.LastRefusal with
    | Some msg -> [ uiCallout (prefix + "-refusal") ToneVariant.Critical (Some "Typed refusal (state unchanged)") msg ]
    | None -> []

  // Show a window of up to 12 records centred around the cursor so stepping is always visible.
  let windowSize = 12

  let startIdx =
    Math.Max(0, Math.Min(Math.Max(0, totalCount - windowSize), session.Cursor - windowSize / 2))

  let windowRecords =
    session.Records |> List.skip startIdx |> List.truncate windowSize

  let recordedRows =
    windowRecords
    |> List.map (fun r ->
      let idx1 = r.Seq + 1

      let marker =
        if idx1 = session.Cursor then "▶ now"
        elif idx1 < session.Cursor then "applied"
        else "future"

      [ sprintf "`#%d`" r.Seq; marker; sprintf "`%s`" (formatOp r.Op) ])

  let compactedPreview = compacted |> List.rev |> List.truncate 10 |> List.rev

  let compactedRows =
    compactedPreview
    |> List.mapi (fun i op ->
      [ sprintf "`%d`" (compacted.Length - compactedPreview.Length + i + 1)
        sprintf "`%s`" (formatOp op) ])

  let tablesRow =
    uiRow
      (prefix + "-tables")
      14
      [ uiCard
          (prefix + "-recorded-card")
          (sprintf "Recorded stream (%d total · cursor at %d)" totalCount session.Cursor)
          [ uiTable (prefix + "-recorded-tbl") [ "Seq"; "Cursor"; "Parametric op" ] recordedRows ]
        uiCard
          (prefix + "-compacted-card")
          (sprintf "GeometricOps.compact up to cursor (%d → %d)" rawViewed.Length compacted.Length)
          [ uiTable (prefix + "-compacted-tbl") [ "#"; "Compacted op" ] compactedRows ] ]

  uiStack (prefix + "-stream-root") 12 ([ statusRow ] @ refusalNodes @ [ tablesRow ])

/// The live `GeometricAlgebraOps` hash-chained op-stream and compaction
/// inspector, with the stream's bit-exact wire JSON, as one panel.
let streamPanelTree (prefix: string) (title: string) (note: string) (session: OpSession) : Node<'msg> =
  let allOps = session.Records |> List.map _.Op

  Exhibit.panelTree
    (prefix + "-stream-panel")
    title
    note
    [ streamNode prefix session
      Exhibit.wireDrawerTree
        (prefix + "-stream-wire")
        (sprintf "The op stream, bit-exact wire JSON (%d ops via GeometricOps.encode)" allOps.Length)
        (encodeOpsJson allOps) ]

// ─── the camera, read from the page's own scope store ────────────────────────

open Fuaran.MVU

/// The effect kind a 3D page declares for its camera: a stream of the camera
/// channels its drawing writes, read from the page's own scope store.
let cameraKind (pageId: string) : EffectKind =
  { Id = pageId + "/camera"
    Shape = Stream
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [ "camera" ] }

/// Start the camera stream: emit the camera state whenever one of the five
/// channels under `prefix` changes in the scope store `scopeId`.
let startCamera (pageId: string) (scopeId: string) (prefix: string) (toMsg: CameraState -> 'msg) : Started<'msg> =
  { Invocation =
      { Kind = (cameraKind pageId).Id
        Args = Some scopeId
        Destination = Local }
    Start =
      fun emit ->
        let inst = StateStore.forScope scopeId

        let unsub =
          inst.SubscribeKeys(
            cameraStateKeySet prefix,
            fun () -> emit "camera" (toMsg (readCameraStateFrom (inst.Snapshot()) prefix))
          )

        { new IDisposable with
            member _.Dispose() = unsub () } }
