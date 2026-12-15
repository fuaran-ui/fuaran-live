module Fuaran.Showcase.MethodOfImages

// ============================================================================
//  Method of Images — Kelvin's electrostatic image charge in a grounded
//  conducting sphere as one conformal sandwich product `s X̂ s⁻¹` in Cl(4,1),
//  with apparatus editing on a hash-chained `GeometricAlgebraOps` stream.
//
//  Claims the reader can check directly on screen:
//
//   * SPHERICAL INVERSION IS ONE PRODUCT. The dual of the conducting sphere
//     blade `s = S*` is a 1-vector versor. Conjugating any blade `X` by
//     `s X̂ s⁻¹` (`Multivector.dual`, `Blade.inverse`, `gradeInvolution`,
//     `geometricProduct`) maps the external charge `Point` directly to its
//     exact Kelvin image `Point`, maps a straight `Line` into a `Circle`
//     through the sphere centre, and maps a flat `Plane` into a `Sphere`
//     through the sphere centre.
//   * THE IMAGE CHARGE WEIGHT SOLVES LAPLACE'S EQUATION. The unnormalised
//     inverted point carries weight `w = d² / R²`, so the Kelvin image charge
//     is `q′ = -q / √w = -q R / d`, making the total electrostatic potential
//     `V(p) = q/|p - x| + q′/|p - x′|` vanish identically across the grounded
//     conducting shell.
//   * CONFORMAL EDITING ON THE OP STREAM. Moving the charge (`Translate`),
//     resizing the conductor (`Scale` / `Dilator`), reflecting across a plane
//     (`Reflect`), and adding/removing a reference plane (`Add`/`Remove`) all
//     ride `GeometricOps.streamWitness`. Consecutive drags merge under
//     `GeometricOps.compact`, `Scale`/`Reflect` mark compaction boundaries,
//     and attempting `GeometricOps.invert` on `Remove` surfaces the typed
//     refusal `NotInvertible("Remove")` while leaving state untouched.
// ============================================================================

open System
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Drawing3D
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.Showcase.Geo3D

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── conformal spherical inversion (100% Fuaran.Compute.GeometricAlgebra) ────

/// Invert any Cl(4,1) OPNS blade `x` in the sphere `sphere`:
///   `X' = s X̂ s⁻¹`, where `s = sphere*` (the IPNS 1-vector dual of the 4-blade sphere).
/// Scale-invariant in `s`; maps points to Kelvin images, lines to circles through
/// the centre, and planes to spheres through the centre.
let invertInSphere (sphere: Sphere) (blade: Multivector) : Result<Multivector, GeometryRefusal> =
  let s = Multivector.dual (Sphere.toMultivector sphere)

  Blade.inverse s
  |> Result.map (fun sInv ->
    Multivector.geometricProduct (Multivector.geometricProduct s (Multivector.gradeInvolution blade)) sInv)

/// Kelvin image of a unit-weight point `p` in `sphere`: returns the inverted
/// `Point` (unnormalised, carrying weight `d²/R²`), its coordinates, and the
/// image charge `q' = -q / √|w|`.
let kelvinImage (q: float) (sphere: Sphere) (charge: Point) : (Point * V3 * float * float) option =
  match Point.normalise charge with
  | Error _ -> None
  | Ok unitCharge ->
    match invertInSphere sphere (Point.toMultivector unitCharge) with
    | Error _ -> None
    | Ok invMv ->
      let invPt = Point.ofMultivector invMv
      let w = Point.weight invPt

      match Point.coordinates invPt with
      | Ok coords when abs w > 1e-12 ->
        let qPrime = -q / sqrt (abs w)
        Some(invPt, coords, qPrime, w)
      | _ -> None

/// Invert a CGA `Line` in `sphere`: produces a `Circle` passing through the
/// sphere's centre (or a `Flat` line if the line already passes through the centre).
let invertLine (sphere: Sphere) (line: Line) : Circle option =
  match invertInSphere sphere (Line.toMultivector line) with
  | Ok mv -> Some(Circle.ofMultivector mv)
  | Error _ -> None

/// Invert a CGA `Plane` in `sphere`: produces a `Sphere` passing through the
/// sphere's centre (or a `Flat` plane if it already passes through the centre).
let invertPlane (sphere: Sphere) (plane: Plane) : Sphere option =
  match invertInSphere sphere (Plane.toMultivector plane) with
  | Ok mv -> Some(Sphere.ofMultivector mv)
  | Error _ -> None

/// Maximum absolute electrostatic potential `|V(p)| = |q/|p-x| + q'/|p-x'||`
/// evaluated at the six cardinal probe points on the conducting sphere's surface.
/// Equals 0 to floating-point rounding for a grounded conductor.
let maxSurfacePotential (q: float) (chargePos: V3) (qPrime: float) (imagePos: V3) (centre: V3) (radius: float) : float =
  let dirs =
    [ 1.0, 0.0, 0.0
      -1.0, 0.0, 0.0
      0.0, 1.0, 0.0
      0.0, -1.0, 0.0
      0.0, 0.0, 1.0
      0.0, 0.0, -1.0 ]

  dirs
  |> List.map (fun d ->
    let p = vAdd centre (vScale radius d)
    let r1 = vNorm (vSub p chargePos)
    let r2 = vNorm (vSub p imagePos)

    if r1 < 1e-9 || r2 < 1e-9 then
      Double.PositiveInfinity
    else
      abs (q / r1 + qPrime / r2))
  |> List.max

// ─── initial scene on GeometricAlgebraOps ────────────────────────────────────

let initialChargePos: V3 = 2.55, 0.35, 0.25
let initialRadius = 1.35

let seedOps: GeometricOp<string> list =
  [ GeometricOp.Add("conductor", Form.Sphere((0.0, 0.0, 0.0), initialRadius))
    GeometricOp.Add("charge", Form.Point initialChargePos)
    GeometricOp.Add("ray", Form.Line((2.2, 0.0, 0.65), (0.0, 1.0, 0.25)))
    GeometricOp.Add("sheet", Form.Plane((1.0, 0.0, 0.0), 2.55)) ]

let initialSession () : OpSession = initSession seedOps

let private findSphere (name: string) (st: GeometricState<string>) : Sphere option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Sphere s) -> Some s
  | _ -> None

let private findPoint (name: string) (st: GeometricState<string>) : Point option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Point p) -> Some p
  | _ -> None

let private findLine (name: string) (st: GeometricState<string>) : Line option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Line l) -> Some l
  | _ -> None

let private findPlane (name: string) (st: GeometricState<string>) : Plane option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Plane p) -> Some p
  | _ -> None

// ─── 3D figure ───────────────────────────────────────────────────────────────

type ImageReadout =
  { ConductorCentre: V3
    ConductorRadius: float
    ChargePos: V3
    ImagePos: V3 option
    ImageCharge: float option
    ImageWeight: float option
    Side: Side option
    Power: float option
    SurfaceResidual: float option
    InvertedCircleRadius: float option
    InvertedSphereRadius: float option
    HasSheet: bool }

let analyze (q: float) (st: GeometricState<string>) : ImageReadout =
  let sphere = findSphere "conductor" st
  let charge = findPoint "charge" st
  let ray = findLine "ray" st
  let sheet = findPlane "sheet" st

  let cCentre, cRadius =
    match sphere with
    | Some s ->
      match Sphere.centre s, Sphere.squaredRadius s with
      | Ok c, Ok r2 when r2 > 0.0 -> c, sqrt r2
      | _ -> (0.0, 0.0, 0.0), initialRadius
    | None -> (0.0, 0.0, 0.0), initialRadius

  let cPos =
    match
      charge
      |> Option.bind (fun p ->
        match Point.coordinates p with
        | Ok c -> Some c
        | Error _ -> None)
    with
    | Some c -> c
    | None -> initialChargePos

  let img =
    match sphere, charge with
    | Some s, Some p -> kelvinImage q s p
    | _ -> None

  let side =
    match sphere, charge with
    | Some s, Some p ->
      match Sphere.side 0.0 p s with
      | Ok sd -> Some sd
      | Error _ -> None
    | _ -> None

  let power =
    match sphere, charge with
    | Some s, Some p ->
      match Sphere.power p s with
      | Ok pw -> Some pw
      | Error _ -> None
    | _ -> None

  let surfRes =
    match img with
    | Some(_, imgPos, qPrime, _) -> Some(maxSurfacePotential q cPos qPrime imgPos cCentre cRadius)
    | None -> None

  let invCircleR =
    match sphere, ray with
    | Some s, Some l ->
      invertLine s l
      |> Option.bind (fun c ->
        match Circle.squaredRadius c with
        | Ok r2 when r2 > 0.0 && not (Double.IsInfinity r2) -> Some(sqrt r2)
        | _ -> None)
    | _ -> None

  let invSphereR =
    match sphere, sheet with
    | Some s, Some pl ->
      invertPlane s pl
      |> Option.bind (fun sp ->
        match Sphere.squaredRadius sp with
        | Ok r2 when r2 > 0.0 && not (Double.IsInfinity r2) -> Some(sqrt r2)
        | _ -> None)
    | _ -> None

  { ConductorCentre = cCentre
    ConductorRadius = cRadius
    ChargePos = cPos
    ImagePos = img |> Option.map (fun (_, pos, _, _) -> pos)
    ImageCharge = img |> Option.map (fun (_, _, qp, _) -> qp)
    ImageWeight = img |> Option.map (fun (_, _, _, w) -> w)
    Side = side
    Power = power
    SurfaceResidual = surfRes
    InvertedCircleRadius = invCircleR
    InvertedSphereRadius = invSphereR
    HasSheet = Option.isSome sheet }

let cameraPrefix = "mi-cam"

let figure (cam: CameraState) (q: float) (showInversions: bool) (session: OpSession) : Node<obj> =
  let st = viewedState session
  let sphere = findSphere "conductor" st
  let charge = findPoint "charge" st
  let ray = findLine "ray" st
  let sheet = findPlane "sheet" st
  let info = analyze q st

  let primitives: Primitive3D list =
    [ yield! axesPrimitives 3.0
      // Grounded conducting sphere
      match sphere with
      | Some s -> yield! cgaSpherePrimitives s "#60a5fa" "var(--fuaran-chart-series-1)" 0.24
      | None -> ()
      // Reference plane ("sheet") and its conformal image (a sphere through the centre!)
      match sheet with
      | Some pl ->
        let n = Plane.normal pl |> vUnit
        let d = Plane.distance pl
        let p0 = vScale d n
        yield planePatchPrimitive p0 n 2.0 "#f59e0b" "var(--fuaran-chart-series-2)" 0.12 3

        if showInversions then
          match sphere |> Option.bind (fun s -> invertPlane s pl) with
          | Some invSp -> yield! cgaSpherePrimitives invSp "#f59e0b" "var(--fuaran-chart-series-2)" 0.24
          | None -> ()
      | None -> ()
      // Reference line ("ray") and its conformal image (a circle through the centre!)
      match ray with
      | Some l ->
        yield! cgaLinePrimitives l 2.8 "var(--fuaran-chart-series-7)" 0.45 0.75

        if showInversions then
          match sphere |> Option.bind (fun s -> invertLine s l) with
          | Some invC -> yield! cgaCirclePrimitives invC 44 "var(--fuaran-chart-series-7)" 0.6 0.92
          | None -> ()
      | None -> ()
      // Radial chord linking sphere centre, Kelvin image charge, and external charge
      match info.ImagePos with
      | Some imgPos ->
        yield segmentPrimitive info.ConductorCentre info.ChargePos "var(--fuaran-surface-muted-ink)" 0.28 0.55
        yield segmentPrimitive info.ConductorCentre imgPos "var(--fuaran-chart-series-5)" 0.35 0.7
        // Kelvin image charge (size reflects |q'/q|)
        let qRatio =
          match info.ImageCharge with
          | Some qp -> Math.Max(0.75, Math.Min(1.8, abs qp))
          | None -> 1.0

        yield!
          pointPrimitives
            imgPos
            (1.25 * qRatio)
            "var(--fuaran-chart-series-5)"
            (Some "var(--fuaran-chart-series-5)")
            (Some "q′ (image)")
      | None -> ()
      // External charge point
      match charge with
      | Some _ ->
        let col =
          match info.Side with
          | Some Side.Inside -> "var(--fuaran-chart-positive)"
          | Some Side.On -> "var(--fuaran-tone-warning-fg)"
          | _ -> "var(--fuaran-chart-negative)"

        yield! pointPrimitives info.ChargePos 1.5 col (Some "var(--fuaran-chart-series-2)") (Some "+q")
      | None -> () ]

  let desc =
    sprintf
      "Conducting sphere radius %.2f, charge at %s, %d ops in stream."
      info.ConductorRadius
      (fmt3 info.ChargePos)
      session.Records.Length

  projectScene
    "method-of-images-figure"
    cameraPrefix
    cam
    "3D grounded conducting sphere, external charge, Kelvin image charge, and conformally inverted line and plane"
    desc
    primitives

// ─── the page: a pure Fuaran MVU component ───────────────────────────────────

type private Model =
  { ScopeId: string
    Cam: CameraState
    ShowInversions: bool
    Session: OpSession }

[<RequireQualifiedAccess>]
type private Msg =
  | NudgeCharge of float * float * float
  | ScaleConductor of float
  | ReflectCharge
  | ToggleSheet
  | InvertLast
  | ToggleInversions
  | Reset
  | Stream of StreamMsg
  | CameraMoved of CameraState
  | NoOp

/// The point charge the page places, in units of q.
let private q = 1.0

let private updateModel (msg: Msg) (model: Model) : Model =
  let session = model.Session
  let tipInfo = analyze q session.State

  let append op =
    { model with
        Session = appendOp op session }

  match msg with
  | Msg.NudgeCharge(dx, dy, dz) -> append (GeometricOp.Translate("charge", (dx, dy, dz)))
  | Msg.ScaleConductor factor -> append (GeometricOp.Scale("conductor", tipInfo.ConductorCentre, factor))
  | Msg.ReflectCharge -> append (GeometricOp.Reflect("charge", (1.0, 0.0, 0.0), 0.0))
  | Msg.ToggleSheet ->
    if tipInfo.HasSheet then
      append (GeometricOp.Remove "sheet")
    else
      append (GeometricOp.Add("sheet", Form.Plane((1.0, 0.0, 0.0), 2.55)))
  | Msg.InvertLast ->
    { model with
        Session = invertLastOp session }
  | Msg.ToggleInversions ->
    { model with
        ShowInversions = not model.ShowInversions }
  | Msg.Reset ->
    { model with
        Session = initialSession () }
  | Msg.Stream sm ->
    { model with
        Session = applyStreamMsg sm session }
  | Msg.CameraMoved cam -> { model with Cam = cam }
  | Msg.NoOp -> model

let private view (model: Model) : Node<Msg> =
  let session = model.Session
  let showInversions = model.ShowInversions
  let st = viewedState session
  let info = analyze q st
  let tipInfo = analyze q session.State
  let node = figure model.Cam q showInversions session

  let sideHeading, sideTone =
    match info.Side with
    | Some Side.Inside -> "Charge +q is inside the conducting sphere (image leaps outside)", ToneVariant.Success
    | Some Side.On -> "Charge +q is on the conducting sphere (image coincides)", ToneVariant.Warning
    | Some Side.Outside -> "Charge +q is outside the conducting sphere (Kelvin image sits inside)", ToneVariant.Info
    | None -> "Charge position not classified", ToneVariant.Default

  let verdictBody =
    match info.ImagePos, info.ImageCharge, info.SurfaceResidual with
    | Some ip, Some qp, Some res ->
      sprintf "Image q′ = %.3f at %s · max |V| on grounded shell = %.2e (zero to rounding)." qp (fmt3 ip) res
    | _ -> "Charge lies at the sphere centre (conformal image is at n∞)."

  let controlsAndVerdictTree: Node<Msg> =
    uiStack
      "mi-controls-root"
      8
      ([ uiTraverseRow "mi" session Msg.Stream Msg.InvertLast Msg.Reset
         uiRow
           "mi-actions-row"
           6
           [ uiButton "mi-closer" "Closer (−x)" Fuaran.primaryButton false (Msg.NudgeCharge(-0.35, 0.0, 0.0))
             uiButton "mi-farther" "Farther (+x)" Fuaran.primaryButton false (Msg.NudgeCharge(0.35, 0.0, 0.0))
             uiButton "mi-shift" "Shift (+y,+z)" Fuaran.secondaryButton false (Msg.NudgeCharge(0.0, 0.35, 0.15))
             uiButton "mi-grow" "Grow sphere ×1.15" Fuaran.secondaryButton false (Msg.ScaleConductor 1.15)
             uiButton "mi-shrink" "Shrink sphere ×0.87" Fuaran.secondaryButton false (Msg.ScaleConductor 0.87)
             uiButton "mi-reflect" "Reflect across x=0" Fuaran.secondaryButton false Msg.ReflectCharge
             uiButton
               "mi-sheet"
               (if tipInfo.HasSheet then "Remove plane" else "Re-add plane")
               (if tipInfo.HasSheet then
                  Fuaran.destructiveButton
                else
                  Fuaran.secondaryButton)
               false
               Msg.ToggleSheet
             uiButton
               "mi-toggle-inv"
               (if showInversions then
                  "Hide inversions"
                else
                  "Show inversions")
               Fuaran.tertiaryButton
               false
               Msg.ToggleInversions ] ]
       @ uiRefusalNodes "mi" session
       @ [ uiCallout "mi-verdict" sideTone (Some sideHeading) verdictBody ])

  let stagePanel =
    Exhibit.panelTree
      "mi-stage-panel"
      "Conformal inversion in a grounded conducting sphere"
      "Blue sphere: grounded conductor S. Red point: charge +q. Purple point: Kelvin image q′ = s P̂ s⁻¹. Teal line inverts into the teal circle through the origin; amber plane inverts into the amber sphere through the origin."
      [ stageTree "mi-orbit-hint" (Node.mapMsg (fun _ -> Msg.NoOp) node)
        controlsAndVerdictTree ]

  let readoutRows =
    [ [ "Charge Point +q"
        "Kelvin image Point q′"
        match info.ImagePos, info.ImageCharge, info.ImageWeight with
        | Some ip, Some qp, Some w -> sprintf "pos `%s` · weight w = d²/R² = %.4f · q′ = %.4f" (fmt3 ip) w qp
        | _ -> "at infinity (`n∞`)" ]
      [ "Charge vs. Sphere S"
        "`Sphere.side` & `Sphere.power`"
        match info.Side, info.Power with
        | Some sd, Some pw -> sprintf "`%A` · power = %.4f" sd pw
        | _ -> "—" ]
      [ "Teal Line (field ray)"
        "Circle through sphere centre"
        match info.InvertedCircleRadius with
        | Some rad -> sprintf "round circle, radius = %.3f" rad
        | None -> "flat line (passes through centre)" ]
      [ "Amber Plane (equipotential)"
        "Sphere through sphere centre"
        match info.InvertedSphereRadius with
        | Some rad -> sprintf "round sphere, radius = %.3f" rad
        | None ->
          if info.HasSheet then
            "flat plane"
          else
            "removed from `GeometricState`" ]
      [ "Grounded shell potential"
        "`max |q/|p−x| + q′/|p−x′||`"
        match info.SurfaceResidual with
        | Some res -> sprintf "`%.2e` (6 cardinal surface probes)" res
        | None -> "—" ] ]

  let readoutTable =
    Exhibit.panelTree
      "mi-readout-panel"
      "One inversion formula, three geometric types"
      "Every inverted object is computed by the exact same sandwich product s X̂ s⁻¹ where s = S* (Multivector.dual) and s⁻¹ = Blade.inverse s."
      [ uiTable "mi-readout-table" [ "Object X"; "Conformal image s X̂ s⁻¹"; "Reading" ] readoutRows ]

  let opsPanel =
    streamPanelTree
      "mi"
      "Apparatus edits, compaction boundaries & non-invertible Remove"
      "Use the traverse controls under the diagram to walk backwards and forwards through every move and dilation; inspect the recorded stream and GeometricOps.compact boundaries below."
      session

  Exhibit.shellTree
    "method-of-images"
    "Method of Images"
    "In electrostatics, finding the image charge of a point near a grounded conducting sphere is spherical inversion. In conformal geometric algebra, spherical inversion is one sandwich product s X̂ s⁻¹ with the dual of the sphere blade: the same expression maps the charge to its exact Kelvin image, a straight line to a circle through the centre, and a flat plane to a tangent sphere — while every apparatus edit rides a hash-chained GeometricAlgebraOps stream you can walk forwards and backwards."
    [ stagePanel
      readoutTable
      opsPanel
      Exhibit.wireDrawerTree
        "mi-figure-wire"
        "The 3D figure, as the Drawing node the renderer drew"
        (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "The Kelvin image point, its unnormalised weight w = d²/R² (giving q′ = −q/√w), the inverted circle from the line, and the inverted sphere from the plane are all computed by s X̂ s⁻¹ in Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Every control button, verdict callout, readout table, op-stream scrubber, and the 3D Drawing itself is rendered as a typed Fuaran.UI tree through Fuaran.UI.Renderer."
      Exhibit.Claim.Verified
        "Translate, Scale (Dilator), Reflect, Add and Remove ride GeometricOps.streamWitness on a SHA-256 OpStream; stepping backwards/forwards replays any prefix via OpStream.replay, Invert refuses Remove as NotInvertible, and Compact calls GeometricOps.compact."
      Exhibit.Claim.Verified
        "3D perspective projection, near-plane clipping, directional shading, painter's depth sorting, and interactive orbit/pan/zoom/reset all run declaratively through Fuaran.UI.Drawing3D and DrawingSpec.Manipulation (Action.SetState) with the CGA Rotor supplied as Camera3D.Orient." ]

open Fuaran.MVU
open Fuaran.UI.MVU

[<RequireQualifiedAccess>]
type private Resource = Camera of scopeId: string

let private pageId = "method-of-images"

let private componentSpec: Component<string, Model, Msg, NoEffect, Resource, TreeView<Msg>> =
  { Init =
      fun scopeId ->
        { ScopeId = scopeId
          Cam = defaultCamera
          ShowInversions = true
          Session = initialSession () },
        []
    Update = fun _ msg model -> updateModel msg model, []
    Resources = fun model -> Map [ ResourceKey [ "camera"; model.ScopeId ], Resource.Camera model.ScopeId ]
    View = view >> TreeView.ofTree }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase
    (fun _ -> invalidOp "method-of-images declares no commands")
    (fun _ (Resource.Camera scopeId) -> startCamera pageId scopeId cameraPrefix Msg.CameraMoved)
    componentSpec
  |> ChildBody.mapView (TreeView.map box)
