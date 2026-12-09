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
open Feliz
open Fuaran.UI
open Fuaran.UI.Types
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

let figure (cam: Camera) (q: float) (showInversions: bool) (session: OpSession) : Node<obj> =
  let r = cameraRotor cam
  let st = session.State
  let sphere = findSphere "conductor" st
  let charge = findPoint "charge" st
  let ray = findLine "ray" st
  let sheet = findPlane "sheet" st
  let info = analyze q st

  let shapes =
    [ yield! axesShapes cam r 3.0
      // Grounded conducting sphere
      match sphere with
      | Some s -> yield! cgaSphereShapes cam r s "#60a5fa" "#1d4ed8" 0.14 0.72
      | None -> ()
      // Reference plane ("sheet") and its conformal image (a sphere through the centre!)
      match sheet with
      | Some pl ->
        let n = Plane.normal pl |> vUnit
        let d = Plane.distance pl
        let p0 = vScale d n
        yield! planePatchShapes cam r p0 n 2.0 "#f59e0b" "#b45309" 0.10 3

        if showInversions then
          match sphere |> Option.bind (fun s -> invertPlane s pl) with
          | Some invSp -> yield! cgaSphereShapes cam r invSp "#f59e0b" "#b45309" 0.16 0.65
          | None -> ()
      | None -> ()
      // Reference line ("ray") and its conformal image (a circle through the centre!)
      match ray with
      | Some l ->
        yield! cgaLineShapes cam r l 2.8 "#0d9488" 0.45 0.75

        if showInversions then
          match sphere |> Option.bind (fun s -> invertLine s l) with
          | Some invC -> yield! cgaCircleShapes cam r invC 44 "#0d9488" 0.6 0.92 0.35
          | None -> ()
      | None -> ()
      // Radial chord linking sphere centre, Kelvin image charge, and external charge
      match info.ImagePos with
      | Some imgPos ->
        yield segmentShape cam r info.ConductorCentre info.ChargePos "#64748b" 0.28 0.55
        yield segmentShape cam r info.ConductorCentre imgPos "#7c3aed" 0.35 0.7
        // Kelvin image charge (size reflects |q'/q|)
        let qRatio =
          match info.ImageCharge with
          | Some qp -> Math.Max(0.75, Math.Min(1.8, abs qp))
          | None -> 1.0

        yield! pointShapes cam r imgPos (1.25 * qRatio) "#7c3aed" (Some "#c084fc") (Some "q′ (image)")
      | None -> ()
      // External charge point
      match charge with
      | Some _ ->
        let col =
          match info.Side with
          | Some Side.Inside -> "#2f9e5b"
          | Some Side.On -> "#c78a12"
          | _ -> "#dc2626"

        yield! pointShapes cam r info.ChargePos 1.5 col (Some "#f59e0b") (Some "+q")
      | None -> () ]
    |> sortShapes

  Fuaran.drawingSpec
    "method-of-images-figure"
    { Defaults.drawing with
        ViewBox =
          { MinX = 0.0
            MinY = 0.0
            Width = cam.Width
            Height = cam.Height }
        Shapes = shapes
        Title =
          Some(
            TextSource.Literal
              "3D grounded conducting sphere, external charge, Kelvin image charge, and conformally inverted line and plane"
          )
        Description =
          Some(
            TextSource.Literal(
              sprintf
                "Conducting sphere radius %.2f, charge at %s, %d ops in stream."
                info.ConductorRadius
                (fmt3 info.ChargePos)
                session.Records.Length
            )
          ) }

// ─── React page ──────────────────────────────────────────────────────────────

[<ReactComponent>]
let private MethodOfImagesView () : ReactElement =
  let cam, setCam = React.useState defaultCamera
  let session, setSession = React.useState initialSession
  let showInversions, setShowInversions = React.useState true
  let q = 1.0

  let info = analyze q session.State
  let node = figure cam q showInversions session

  let nudgeCharge (dx, dy, dz) =
    setSession (appendOp (GeometricOp.Translate("charge", (dx, dy, dz))) session)

  let scaleConductor (factor: float) =
    setSession (appendOp (GeometricOp.Scale("conductor", info.ConductorCentre, factor)) session)

  let reflectCharge () =
    setSession (appendOp (GeometricOp.Reflect("charge", (1.0, 0.0, 0.0), 0.0)) session)

  let toggleSheet () =
    if info.HasSheet then
      setSession (appendOp (GeometricOp.Remove "sheet") session)
    else
      setSession (appendOp (GeometricOp.Add("sheet", Form.Plane((1.0, 0.0, 0.0), 2.55))) session)

  let controls =
    Html.div
      [ prop.className "geo3d-controls"
        prop.children
          [ Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> nudgeCharge (-0.35, 0.0, 0.0))
                        prop.text "Move charge closer (−x Translate)" ]
                    Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> nudgeCharge (0.35, 0.0, 0.0))
                        prop.text "Move charge farther (+x Translate)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> nudgeCharge (0.0, 0.35, 0.15))
                        prop.text "Shift charge (+y,+z)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> scaleConductor 1.15)
                        prop.text "Grow sphere ×1.15 (Dilator Scale)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> scaleConductor 0.87)
                        prop.text "Shrink sphere ×0.87 (Dilator Scale)" ] ] ]
            Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> reflectCharge ())
                        prop.text "Reflect charge across x = 0 (Reflect)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> toggleSheet ())
                        prop.text (
                          if info.HasSheet then
                            "Remove plane (non-invertible)"
                          else
                            "Re-add plane (Add)"
                        ) ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setSession (invertLastOp session))
                        prop.text "Undo last op (invert)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setShowInversions (not showInversions))
                        prop.text (
                          if showInversions then
                            "Hide inverted Line/Plane"
                          else
                            "Show inverted Line/Plane"
                        ) ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setSession (initialSession ()))
                        prop.text "Reset" ] ] ] ] ]

  let sideLabel =
    match info.Side with
    | Some Side.Inside -> "inside the conducting sphere (image charge leaps outside!)"
    | Some Side.On -> "on the conducting sphere (image coincides with charge)"
    | Some Side.Outside -> "outside the conducting sphere (Kelvin image sits inside)"
    | None -> "not classified"

  let sideCol =
    match info.Side with
    | Some Side.Inside -> "#2f9e5b"
    | Some Side.On -> "#c78a12"
    | _ -> "#dc2626"

  let verdict =
    Html.p
      [ prop.className "geo-verdict"
        prop.role "status"
        prop.children
          [ Html.span [ prop.className "geo-dot"; prop.style [ style.backgroundColor sideCol ] ]
            Html.strong [ prop.text ("Charge +q is " + sideLabel + ".") ]
            Html.span (
              match info.ImagePos, info.ImageCharge, info.SurfaceResidual with
              | Some ip, Some qp, Some res ->
                sprintf " Image q′ = %.3f at %s · max |V| on grounded shell = %.2e (zero to rounding)." qp (fmt3 ip) res
              | _ -> " Charge lies at the sphere centre (image is at n∞)."
            ) ] ]

  let stagePanel =
    Exhibit.panel
      "Conformal inversion in a grounded conducting sphere"
      "Blue sphere: grounded conductor S. Red point: charge +q. Purple point: Kelvin image q′ = s P̂ s⁻¹. Teal line inverts into the teal circle through the origin; amber plane inverts into the amber sphere through the origin."
      [ OrbitStage
          cam
          setCam
          defaultCamera
          "3D grounded conducting sphere, external charge, Kelvin image charge, and conformally inverted line and plane. Drag or press arrow keys to orbit."
          node
        controls
        verdict ]

  let readoutTable =
    Exhibit.panel
      "One inversion formula, three geometric types"
      "Every inverted object is computed by the exact same sandwich product s X̂ s⁻¹ where s = S* (Multivector.dual) and s⁻¹ = Blade.inverse s."
      [ Html.table
          [ prop.className "geo-bits"
            prop.children
              [ Html.thead [ Html.tr [ Html.th "Object X"; Html.th "Conformal image s X̂ s⁻¹"; Html.th "Reading" ] ]
                Html.tbody
                  [ Html.tr
                      [ Html.td "Charge Point +q"
                        Html.td "Kelvin image Point q′"
                        Html.td (
                          match info.ImagePos, info.ImageCharge, info.ImageWeight with
                          | Some ip, Some qp, Some w ->
                            sprintf "pos %s · weight w = d²/R² = %.4f · q′ = %.4f" (fmt3 ip) w qp
                          | _ -> "at infinity (n∞)"
                        ) ]
                    Html.tr
                      [ Html.td "Charge vs. Sphere S"
                        Html.td "Sphere.side & Sphere.power"
                        Html.td (
                          match info.Side, info.Power with
                          | Some sd, Some pw -> sprintf "%A · power = %.4f" sd pw
                          | _ -> "—"
                        ) ]
                    Html.tr
                      [ Html.td "Teal Line (field ray)"
                        Html.td "Circle through sphere centre"
                        Html.td (
                          match info.InvertedCircleRadius with
                          | Some r -> sprintf "round circle, radius = %.3f" r
                          | None -> "flat line (passes through centre)"
                        ) ]
                    Html.tr
                      [ Html.td "Amber Plane (equipotential)"
                        Html.td "Sphere through sphere centre"
                        Html.td (
                          match info.InvertedSphereRadius with
                          | Some r -> sprintf "round sphere, radius = %.3f" r
                          | None ->
                            if info.HasSheet then
                              "flat plane"
                            else
                              "removed from GeometricState"
                        ) ]
                    Html.tr
                      [ Html.td "Grounded shell potential"
                        Html.td "max |q/|p−x| + q′/|p−x′||"
                        Html.td (
                          match info.SurfaceResidual with
                          | Some res -> sprintf "%.2e (6 cardinal surface probes)" res
                          | None -> "—"
                        ) ] ] ] ] ]

  let opsPanel =
    streamPanel
      "Apparatus edits, compaction boundaries & non-invertible Remove"
      "Click 'Move charge closer' several times and watch GeometricOps.compact merge those consecutive Translate ops into one. Then click 'Grow sphere' (Scale) or 'Reflect' to see a compaction barrier. Click 'Remove plane' followed by 'Undo last op' to see GeometricOps.invert refuse cleanly with NotInvertible(\"Remove\")."
      session

  Exhibit.shell
    "method-of-images"
    "Method of Images"
    "In electrostatics, finding the image charge of a point near a grounded conducting sphere is spherical inversion. In conformal geometric algebra, spherical inversion is one sandwich product s X̂ s⁻¹ with the dual of the sphere blade: the same expression maps the charge to its exact Kelvin image, a straight line to a circle through the centre, and a flat plane to a tangent sphere — while every apparatus edit rides a hash-chained GeometricAlgebraOps stream."
    [ stagePanel
      readoutTable
      opsPanel
      Exhibit.wireDrawer "The 3D figure, as the Drawing node the renderer drew" (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "The Kelvin image point, its unnormalised weight w = d²/R² (giving q′ = −q/√w), the inverted circle from the line, and the inverted sphere from the plane are all computed by s X̂ s⁻¹ in Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "The six-point grounded-shell potential check V(p) = q/|p−x| + q′/|p−x′| is recomputed live from the CGA coordinates and verifies V = 0 to floating-point rounding."
      Exhibit.Claim.Verified
        "Translate, Scale (Dilator), Reflect, Add and Remove ride GeometricOps.streamWitness on a SHA-256 OpStream; Undo calls GeometricOps.invert (refusing Remove as NotInvertible) and Compact calls GeometricOps.compact."
      Exhibit.Claim.Limit
        "Only the final 3D-to-SVG perspective projection and painter's depth ordering are ordinary page arithmetic; the conformal inversions and op stream are entirely the published packages."
      Exhibit.Claim.Limit
        "The electrostatic boundary check samples the six cardinal points of the conducting sphere rather than integrating a continuous field mesh." ]

let page: ReactElement = MethodOfImagesView()
