module Fuaran.Showcase.Geo3D

// ============================================================================
//  Shared 3D conformal-rotor camera, depth-sorted `Drawing` projection and
//  `Fuaran.Compute.GeometricAlgebraOps` stream helpers for the 3D geometric-
//  algebra physics exhibits (Magnetic Bivector, Method of Images, Wavefront
//  Trilateration).
//
//  Every geometric object, product, versor and op-stream transition comes from
//  `Fuaran.Compute.GeometricAlgebra`, `Fuaran.Compute.GeometricAlgebraOps` and
//  `Fuaran.Core.OpStream`. Only the perspective screen projection and painter's
//  depth ordering are this module's ordinary arithmetic for placing SVG pixels.
// ============================================================================

open System
open Fable.Core
open Feliz
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps

// ─── basic 3D vector helpers (pixel-projection only) ─────────────────────────

type V3 = float * float * float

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

let round2 (x: float) : float = Math.Round(x * 100.0) / 100.0

let fmt3 ((x, y, z): V3) : string = sprintf "(%.2f, %.2f, %.2f)" x y z

// ─── Cl(4,1) Euclidean multivector helpers ───────────────────────────────────
// Basis order (D85 item 2):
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

// ─── 3D camera driven by a CGA Rotor ─────────────────────────────────────────

/// Orbit camera angles (radians) and projection constants.
type Camera =
  { Yaw: float
    Pitch: float
    Distance: float
    Scale: float
    Width: float
    Height: float }

let defaultCamera: Camera =
  { Yaw = -0.58
    Pitch = 0.42
    Distance = 12.0
    Scale = 120.0
    Width = 100.0
    Height = 68.0 }

/// Build the camera's rotation as a composed CGA `Rotor`: yaw about the world
/// z-axis, then pitch about the screen's horizontal x-axis.
let cameraRotor (cam: Camera) : Rotor =
  let rYaw =
    match Rotor.ofAxisAngle (0.0, 0.0, 1.0) cam.Yaw with
    | Ok r -> r
    | Error _ -> Rotor.ofMultivector (Multivector.ofScalar 1.0)

  let rPitch =
    match Rotor.ofAxisAngle (1.0, 0.0, 0.0) (cam.Pitch - Math.PI / 2.0) with
    | Ok r -> r
    | Error _ -> Rotor.ofMultivector (Multivector.ofScalar 1.0)

  Rotor.compose rPitch rYaw

/// Rotate a 3D point into camera space through the CGA `Rotor` sandwich, then
/// apply perspective projection to SVG viewBox coordinates plus camera depth `z`.
type Projected =
  { X: float
    Y: float
    Depth: float
    Scale: float }

let project (cam: Camera) (r: Rotor) (p: V3) : Projected =
  let cx, cy, cz =
    match Point.up p with
    | Ok cp ->
      match Rotor.applyToPoint r cp |> Point.coordinates with
      | Ok coords -> coords
      | Error _ -> p
    | Error _ -> p

  let zCam = cam.Distance - cz
  let denom = if zCam < 1.5 then 1.5 else zCam
  let f = cam.Scale / denom
  let sx = cam.Width * 0.5 + cx * f
  let sy = cam.Height * 0.5 - cy * f

  { X = sx
    Y = sy
    Depth = cz
    Scale = f }

// ─── depth-sorted `Drawing` shapes ───────────────────────────────────────────

type DepthShape =
  { Depth: float
    Shape: Fuaran.UI.Types.Shape }

let paint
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

let labelStyle (colour: string) (size: float) (anchor: TextAnchor) : DrawStyle =
  { paint (Some colour) None None None with
      FontSize = Some size
      TextAnchor = Some anchor }

let sortShapes (items: DepthShape list) : Fuaran.UI.Types.Shape list =
  items |> List.sortBy (fun d -> d.Depth) |> List.map (fun d -> d.Shape)

/// Subtle 3D world axes tripod (x, y, z).
let axesShapes (cam: Camera) (r: Rotor) (extent: float) : DepthShape list =
  let o = project cam r (0.0, 0.0, 0.0)

  let axis (dir: V3) (lbl: string) (colour: string) =
    let tip = project cam r (vScale extent dir)
    let neg = project cam r (vScale (-extent * 0.5) dir)
    let lblP = project cam r (vScale (extent + 0.35) dir)

    [ { Depth = (neg.Depth + tip.Depth) * 0.5 - 20.0
        Shape =
          Shape.Line(
            round2 neg.X,
            round2 neg.Y,
            round2 tip.X,
            round2 tip.Y,
            paint None (Some colour) (Some 0.28) (Some 0.45)
          ) }
      { Depth = lblP.Depth - 19.0
        Shape =
          Shape.Label(round2 lblP.X, round2 lblP.Y, TextSource.Literal lbl, labelStyle colour 2.8 TextAnchor.Middle) } ]

  [ yield! axis (1.0, 0.0, 0.0) "e₁" "#c25a4a"
    yield! axis (0.0, 1.0, 0.0) "e₂" "#3a8f5c"
    yield! axis (0.0, 0.0, 1.0) "e₃" "#3c6fb8"
    { Depth = o.Depth - 19.5
      Shape = Shape.Circle(round2 o.X, round2 o.Y, 0.55, paint (Some "#6c7682") None None (Some 0.6)) } ]

/// 3D line segment between two world points.
let segmentShape
  (cam: Camera)
  (r: Rotor)
  (a: V3)
  (b: V3)
  (colour: string)
  (width: float)
  (opacity: float)
  : DepthShape =
  let pa = project cam r a
  let pb = project cam r b

  { Depth = (pa.Depth + pb.Depth) * 0.5
    Shape =
      Shape.Line(
        round2 pa.X,
        round2 pa.Y,
        round2 pb.X,
        round2 pb.Y,
        paint None (Some colour) (Some width) (Some opacity)
      ) }

/// 3D arrow from `origin` to `origin + vec`, with a 2D-projected arrowhead and optional label.
let arrowShapes
  (cam: Camera)
  (r: Rotor)
  (origin: V3)
  (vec: V3)
  (colour: string)
  (width: float)
  (opacity: float)
  (label: string option)
  : DepthShape list =
  let tip3 = vAdd origin vec
  let pa = project cam r origin
  let pb = project cam r tip3
  let dx = pb.X - pa.X
  let dy = pb.Y - pa.Y
  let len = sqrt (dx * dx + dy * dy)
  let depth = (pa.Depth + pb.Depth) * 0.5 + 0.1

  let shaft =
    { Depth = depth
      Shape =
        Shape.Line(
          round2 pa.X,
          round2 pa.Y,
          round2 pb.X,
          round2 pb.Y,
          paint None (Some colour) (Some width) (Some opacity)
        ) }

  let head =
    if len > 1.0 then
      let ux, uy = dx / len, dy / len
      let px, py = -uy, ux
      let hl = Math.Min(2.4, len * 0.35)
      let hw = hl * 0.45
      let p1: DrawPoint = { X = round2 pb.X; Y = round2 pb.Y }

      let p2: DrawPoint =
        { X = round2 (pb.X - ux * hl + px * hw)
          Y = round2 (pb.Y - uy * hl + py * hw) }

      let p3: DrawPoint =
        { X = round2 (pb.X - ux * hl - px * hw)
          Y = round2 (pb.Y - uy * hl - py * hw) }

      [ { Depth = pb.Depth + 0.15
          Shape = Shape.Polygon([ p1; p2; p3 ], paint (Some colour) None None (Some opacity)) } ]
    else
      []

  let lbl =
    match label with
    | Some text when len > 0.5 ->
      let ux, uy = dx / len, dy / len

      [ { Depth = pb.Depth + 0.2
          Shape =
            Shape.Label(
              round2 (pb.X + ux * 2.6),
              round2 (pb.Y + uy * 2.6),
              TextSource.Literal text,
              labelStyle colour 3.1 TextAnchor.Middle
            ) } ]
    | _ -> []

  shaft :: head @ lbl

/// 3D point marker (depth-scaled dot + optional ring + optional label).
let pointShapes
  (cam: Camera)
  (r: Rotor)
  (pos: V3)
  (radius: float)
  (fill: string)
  (ring: string option)
  (label: string option)
  : DepthShape list =
  let p = project cam r pos
  let sr = Math.Max(0.8, radius * (p.Scale / 10.0))

  [ match ring with
    | Some rc ->
      { Depth = p.Depth + 0.22
        Shape =
          Shape.Circle(round2 p.X, round2 p.Y, round2 (sr * 1.75), paint (Some "none") (Some rc) (Some 0.55) (Some 0.9)) }
    | None -> ()
    { Depth = p.Depth + 0.25
      Shape = Shape.Circle(round2 p.X, round2 p.Y, round2 sr, paint (Some fill) (Some "#ffffff") (Some 0.35) None) }
    match label with
    | Some text ->
      { Depth = p.Depth + 0.3
        Shape =
          Shape.Label(
            round2 (p.X + sr + 1.4),
            round2 (p.Y - sr * 0.6),
            TextSource.Literal text,
            labelStyle fill 3.0 TextAnchor.Start
          ) }
    | None -> () ]

/// 3D polyline split into depth-sorted segments so curves wrap naturally around spheres/planes.
let curveShapes
  (cam: Camera)
  (r: Rotor)
  (pts: V3 list)
  (colour: string)
  (width: float)
  (frontOpacity: float)
  (backOpacity: float)
  (refDepth: float)
  : DepthShape list =
  let arr = Array.ofList pts

  [ for i in 0 .. arr.Length - 2 do
      let pa = project cam r arr.[i]
      let pb = project cam r arr.[i + 1]
      let d = (pa.Depth + pb.Depth) * 0.5
      let op = if d >= refDepth then frontOpacity else backOpacity

      yield
        { Depth = d
          Shape =
            Shape.Line(
              round2 pa.X,
              round2 pa.Y,
              round2 pb.X,
              round2 pb.Y,
              paint None (Some colour) (Some width) (Some op)
            ) } ]

/// 3D circle given by centre, radius and normal vector, rendered as depth-sorted segments.
let circleRingShapes
  (cam: Camera)
  (r: Rotor)
  (centre: V3)
  (radius: float)
  (normal: V3)
  (segments: int)
  (colour: string)
  (width: float)
  (frontOpacity: float)
  (backOpacity: float)
  : DepthShape list =
  let u, v = tangentFrame normal
  let cProj = project cam r centre

  let pts =
    [ for i in 0..segments do
        let a = 2.0 * Math.PI * float i / float segments
        let p = vAdd centre (vAdd (vScale (radius * cos a) u) (vScale (radius * sin a) v))
        yield p ]

  curveShapes cam r pts colour width frontOpacity backOpacity cProj.Depth

/// Render a CGA `Circle` directly (when it is a finite real round circle).
let cgaCircleShapes
  (cam: Camera)
  (r: Rotor)
  (c: Circle)
  (segments: int)
  (colour: string)
  (width: float)
  (frontOpacity: float)
  (backOpacity: float)
  : DepthShape list =
  match Circle.kind 0.0 c, Circle.centre c, Circle.squaredRadius c with
  | Ok(CircleKind.Round Reality.Real), Ok centre, Ok r2 when r2 > 1e-8 && not (Double.IsInfinity r2) ->
    let n = Circle.plane c |> Plane.normal
    circleRingShapes cam r centre (sqrt r2) n segments colour width frontOpacity backOpacity
  | _ -> []

/// Render a 3D sphere as a translucent silhouette disk plus equator and meridian rings.
let sphereShapes
  (cam: Camera)
  (r: Rotor)
  (centre: V3)
  (radius: float)
  (fill: string)
  (stroke: string)
  (fillOpacity: float)
  (strokeOpacity: float)
  : DepthShape list =
  let cProj = project cam r centre
  let screenR = radius * cProj.Scale

  if screenR < 0.3 || Double.IsNaN screenR || Double.IsInfinity screenR then
    []
  else
    let disk =
      { Depth = cProj.Depth - 0.05
        Shape =
          Shape.Circle(
            round2 cProj.X,
            round2 cProj.Y,
            round2 screenR,
            paint (Some fill) (Some stroke) (Some 0.55) (Some fillOpacity)
          ) }

    let eq =
      circleRingShapes cam r centre radius (0.0, 0.0, 1.0) 32 stroke 0.32 strokeOpacity (strokeOpacity * 0.28)

    let m1 =
      circleRingShapes cam r centre radius (1.0, 0.0, 0.0) 28 stroke 0.25 (strokeOpacity * 0.7) (strokeOpacity * 0.22)

    let m2 =
      circleRingShapes cam r centre radius (0.0, 1.0, 0.0) 28 stroke 0.25 (strokeOpacity * 0.7) (strokeOpacity * 0.22)

    disk :: eq @ m1 @ m2

/// Render a CGA `Sphere` directly (when it is a finite real round sphere).
let cgaSphereShapes
  (cam: Camera)
  (r: Rotor)
  (s: Sphere)
  (fill: string)
  (stroke: string)
  (fillOpacity: float)
  (strokeOpacity: float)
  : DepthShape list =
  match Sphere.kind 0.0 s, Sphere.centre s, Sphere.squaredRadius s with
  | Ok(SphereKind.Round Reality.Real), Ok centre, Ok r2 when r2 > 1e-8 && not (Double.IsInfinity r2) ->
    sphereShapes cam r centre (sqrt r2) fill stroke fillOpacity strokeOpacity
  | _ -> []

/// Render a finite patch of a 3D plane (translucent quad + light grid lines).
let planePatchShapes
  (cam: Camera)
  (r: Rotor)
  (origin: V3)
  (normal: V3)
  (halfExtent: float)
  (fill: string)
  (stroke: string)
  (fillOpacity: float)
  (gridSteps: int)
  : DepthShape list =
  let u, v = tangentFrame normal

  let pt a b =
    vAdd origin (vAdd (vScale a u) (vScale b v))

  let corners =
    [ pt -halfExtent -halfExtent
      pt halfExtent -halfExtent
      pt halfExtent halfExtent
      pt -halfExtent halfExtent ]

  let projCorners = corners |> List.map (project cam r)
  let avgDepth = (projCorners |> List.averageBy (fun p -> p.Depth)) - 0.15

  let quad =
    { Depth = avgDepth
      Shape =
        Shape.Polygon(
          projCorners
          |> List.map (fun p -> ({ X = round2 p.X; Y = round2 p.Y }: DrawPoint)),
          paint (Some fill) (Some stroke) (Some 0.45) (Some fillOpacity)
        ) }

  let grid =
    if gridSteps <= 1 then
      []
    else
      [ for i in 1 .. gridSteps - 1 do
          let t = -halfExtent + 2.0 * halfExtent * (float i / float gridSteps)
          yield segmentShape cam r (pt t -halfExtent) (pt t halfExtent) stroke 0.18 0.28
          yield segmentShape cam r (pt -halfExtent t) (pt halfExtent t) stroke 0.18 0.28 ]

  quad :: grid

/// Render a 3D oriented bivector as a translucent disk in its plane with circulation
/// arrows showing orientation directly (no axial-vector right-hand-rule cheat).
/// `sign` > 0 circulates +u -> +v; `sign` < 0 circulates +v -> +u.
let bivectorDiskShapes
  (cam: Camera)
  (r: Rotor)
  (centre: V3)
  (normal: V3)
  (radius: float)
  (circulationSign: float)
  (fill: string)
  (stroke: string)
  : DepthShape list =
  let u, v = tangentFrame normal
  let steps = 32

  let rimPts =
    [ for i in 0 .. steps - 1 do
        let a = 2.0 * Math.PI * float i / float steps
        yield vAdd centre (vAdd (vScale (radius * cos a) u) (vScale (radius * sin a) v)) ]

  let projRim = rimPts |> List.map (project cam r)
  let cProj = project cam r centre

  let disk =
    { Depth = cProj.Depth - 0.12
      Shape =
        Shape.Polygon(
          projRim |> List.map (fun p -> ({ X = round2 p.X; Y = round2 p.Y }: DrawPoint)),
          paint (Some fill) (Some stroke) (Some 0.55) (Some 0.22)
        ) }

  // Four tangential circulation arrows around the disk rim showing the bivector's orientation.
  let dirSign = if circulationSign >= 0.0 then 1.0 else -1.0

  let arrows =
    [ 0; 1; 2; 3 ]
    |> List.collect (fun k ->
      let a = (float k + 0.25) * Math.PI * 0.5
      let p = vAdd centre (vAdd (vScale (radius * cos a) u) (vScale (radius * sin a) v))
      let tangent = vAdd (vScale (-sin a * dirSign) u) (vScale (cos a * dirSign) v)
      arrowShapes cam r p (vScale (radius * 0.42) tangent) stroke 0.6 0.92 None)

  disk :: arrows

/// Render a CGA `Line` as a clipped finite 3D segment through its nearest point.
let cgaLineShapes
  (cam: Camera)
  (r: Rotor)
  (line: Line)
  (halfLen: float)
  (colour: string)
  (width: float)
  (opacity: float)
  : DepthShape list =
  match Line.nearestPoint line with
  | Ok p0 ->
    let d = Line.direction line |> vUnit
    let a = vSub p0 (vScale halfLen d)
    let b = vAdd p0 (vScale halfLen d)
    [ segmentShape cam r a b colour width opacity ]
  | Error _ -> []

// ─── orbit stage (pointer drag + keyboard orbit) ─────────────────────────────

[<Emit("(function(el,id){ try { el.setPointerCapture(id); } catch(e) {} })($0,$1)")>]
let private capturePointer (el: obj) (id: float) : unit = jsNative

let clampPitch (p: float) : float = Math.Max(-1.35, Math.Min(1.35, p))

/// Interactive 3D orbit stage wrapping a `Fuaran.UI` `Drawing` node.
[<ReactComponent>]
let OrbitStage
  (cam: Camera)
  (onCamera: Camera -> unit)
  (resetCamera: Camera)
  (ariaLabel: string)
  (drawingNode: Node<obj>)
  : ReactElement =
  let dragRef = React.useRef<(float * float * float * float) option> None

  Html.div
    [ prop.className "geo3d-stage"
      prop.tabIndex 0
      prop.ariaLabel ariaLabel
      prop.onPointerDown (fun e ->
        dragRef.current <- Some(e.clientX, e.clientY, cam.Yaw, cam.Pitch)
        capturePointer e.currentTarget e.pointerId
        e.preventDefault ())
      prop.onPointerMove (fun e ->
        match dragRef.current with
        | Some(x0, y0, yaw0, pitch0) ->
          let dx = e.clientX - x0
          let dy = e.clientY - y0

          onCamera
            { cam with
                Yaw = yaw0 - dx * 0.008
                Pitch = clampPitch (pitch0 + dy * 0.008) }
        | None -> ())
      prop.onPointerUp (fun _ -> dragRef.current <- None)
      prop.onPointerCancel (fun _ -> dragRef.current <- None)
      prop.onKeyDown (fun e ->
        match e.key with
        | "ArrowLeft" ->
          onCamera { cam with Yaw = cam.Yaw - 0.14 }
          e.preventDefault ()
        | "ArrowRight" ->
          onCamera { cam with Yaw = cam.Yaw + 0.14 }
          e.preventDefault ()
        | "ArrowUp" ->
          onCamera
            { cam with
                Pitch = clampPitch (cam.Pitch + 0.12) }

          e.preventDefault ()
        | "ArrowDown" ->
          onCamera
            { cam with
                Pitch = clampPitch (cam.Pitch - 0.12) }

          e.preventDefault ()
        | "r"
        | "R" ->
          onCamera resetCamera
          e.preventDefault ()
        | _ -> ())
      prop.children
        [ Exhibit.renderStatic drawingNode
          Html.div
            [ prop.className "geo3d-hint"
              prop.text "Drag or use arrow keys to orbit (CGA Rotor) · R to reset view" ] ] ]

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

/// A live hash-chained `GeometricAlgebraOps` session.
type OpSession =
  { BaseState: GeometricState<string>
    State: GeometricState<string>
    Records: OpRecord<GeometricOp<string>> list
    LastRefusal: string option }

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
    { BaseState = emptyGeoState
      State = st
      Records = recs
      LastRefusal = None }
  | Error(idx, ref) ->
    { BaseState = emptyGeoState
      State = emptyGeoState
      Records = OpStream.empty
      LastRefusal = Some(sprintf "seed[%d]: %s" idx (formatRefusal ref)) }

/// Append one op onto the hash-chained stream. Refusals leave the state untouched.
let appendOp (op: GeometricOp<string>) (s: OpSession) : OpSession =
  match OpStream.append geoStream visitorActor op s.State s.Records with
  | Ok(st', recs') ->
    { s with
        State = st'
        Records = recs'
        LastRefusal = None }
  | Error ref ->
    { s with
        LastRefusal = Some(formatRefusal ref) }

/// Append several ops in order onto the hash-chained stream.
let appendOps (ops: GeometricOp<string> list) (s: OpSession) : OpSession =
  match OpStream.appendMany geoStream visitorActor ops s.State s.Records with
  | Ok(st', recs') ->
    { s with
        State = st'
        Records = recs'
        LastRefusal = None }
  | Error(idx, ref) ->
    { s with
        LastRefusal = Some(sprintf "step[%d]: %s" idx (formatRefusal ref)) }

/// Invert the last op using `GeometricOps.invert` against the pre-op state, and
/// append its exact inverse onto the hash-chained stream (never mutating history).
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

/// Extract the raw ops list and its compacted form via `GeometricOps.compact`.
let compactedOps (s: OpSession) : GeometricOp<string> list * GeometricOp<string> list =
  let raw = s.Records |> List.map (fun r -> r.Op)
  raw, GeometricOps.compact raw s.BaseState

/// Check chain integrity via `OpStream.verifyChain` and replay parity via `OpStream.replay`.
let verifySession (s: OpSession) : bool * bool * string =
  let chainOk = OpStream.verifyChain geoStream s.Records

  let replayOk =
    match OpStream.replay geoWitness s.BaseState s.Records with
    | Ok _ -> true
    | Error _ -> false

  let headHash =
    match List.tryLast s.Records with
    | Some r -> r.Hash
    | None -> StreamConfig.canonical.Genesis

  chainOk, replayOk, headHash

/// Canonical JSON array of every op's bit-exact `GeometricOps.encode` output.
let encodeOpsJson (ops: GeometricOp<string> list) : string =
  let items = ops |> List.map (GeometricOps.encode stringNaming)
  "[\n  " + String.concat ",\n  " items + "\n]"

/// Render the live `GeometricAlgebraOps` hash-chained op-stream and compaction inspector.
let streamPanel (title: string) (note: string) (session: OpSession) : ReactElement =
  let raw, compacted = compactedOps session
  let chainOk, replayOk, headHash = verifySession session

  let shortHash =
    if headHash.Length > 16 then
      headHash.Substring(0, 16) + "…"
    else
      headHash

  let saved = raw.Length - compacted.Length

  let recent = session.Records |> List.rev |> List.truncate 10 |> List.rev

  let compactedPreview = compacted |> List.rev |> List.truncate 10 |> List.rev

  Exhibit.panel
    title
    note
    [ Html.div
        [ prop.className "geo3d-chain-bar"
          prop.children
            [ Html.span
                [ prop.className (
                    if chainOk && replayOk then
                      "geo3d-badge geo3d-badge-ok"
                    else
                      "geo3d-badge geo3d-badge-err"
                  )
                  prop.text (
                    if chainOk && replayOk then
                      "SHA-256 chain verified"
                    else
                      "chain fault"
                  ) ]
              Html.span [ prop.className "geo3d-meta"; prop.text (sprintf "head: %s" shortHash) ]
              Html.span
                [ prop.className "geo3d-meta"
                  prop.text (
                    sprintf
                      "%d recorded ops → %d after GeometricOps.compact (%d merged)"
                      raw.Length
                      compacted.Length
                      saved
                  ) ] ] ]
      (match session.LastRefusal with
       | Some msg ->
         Html.p
           [ prop.className "geo3d-refusal"
             prop.role "alert"
             prop.text ("Typed refusal (state unchanged): " + msg) ]
       | None -> Html.none)
      Html.div
        [ prop.className "geo3d-stream-cols"
          prop.children
            [ Html.div
                [ prop.className "geo3d-stream-col"
                  prop.children
                    [ Html.h4 (sprintf "Recorded stream (%d, showing last %d)" raw.Length recent.Length)
                      Html.ol
                        [ prop.className "geo3d-op-list"
                          prop.children
                            [ for r in recent ->
                                Html.li [ Html.code (sprintf "#%d" r.Seq); Html.span (" " + formatOp r.Op) ] ] ] ] ]
              Html.div
                [ prop.className "geo3d-stream-col"
                  prop.children
                    [ Html.h4 (
                        sprintf "Compacted stream (%d, showing last %d)" compacted.Length compactedPreview.Length
                      )
                      Html.ol
                        [ prop.className "geo3d-op-list"
                          prop.children [ for op in compactedPreview -> Html.li [ Html.span (formatOp op) ] ] ] ] ] ] ]
      Exhibit.wireDrawer
        (sprintf "The op stream, bit-exact wire JSON (%d ops via GeometricOps.encode)" raw.Length)
        (encodeOpsJson raw) ]
