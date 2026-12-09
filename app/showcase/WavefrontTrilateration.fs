module Fuaran.Showcase.WavefrontTrilateration

// ============================================================================
//  Wavefront Trilateration — expanding Huygens spheres, 3D CGA blade meets
//  (`Sphere.meet` -> `Circle`, `Blade.meet` -> `PointPair`, `Sphere.meetPlane`),
//  typed `Real | Tangent | Imaginary` classification, and `GeometricAlgebraOps`
//  wavefront dilation & rewind in the browser.
//
//  Claims the reader can check directly on screen:
//
//   * MEET IS ONE ALGEBRAIC OPERATION. Intersecting two expanding spherical
//     wavefronts (`Sphere.meet`) yields a 3D `Circle` of equal time of arrival.
//     Meeting that circle with the third wavefront (`Blade.meet`) yields a
//     `PointPair` directly — no quadratic-formula branching, no special cases.
//   * IMAGINARY FIXES NEVER CRASH OR EMIT NaN. As the wavefront radius passes
//     through the critical grazing radius R = 1.23, `PointPair.points` moves
//     cleanly across `PairPoints.Real (p1, p2)` -> `PairPoints.Tangent p` ->
//     `PairPoints.Imaginary`, with `PointPair.squaredRadius` turning negative
//     and `PointPair.centre` still naming the closest point of approach.
//   * WAVEFRONT EXPANSION RIDES `GeometricAlgebraOps`. Expanding or shrinking
//     the spheres applies `GeometricOp.Scale` (`Dilator.ofCentreFactor`), moving
//     emitter E₃ applies `GeometricOp.Translate`, `invert` rewinds exact steps,
//     `compact` merges consecutive emitter nudges, and an invalid scale factor
//     (×0) returns the typed refusal `Geometry(NonPositiveFactor)`.
// ============================================================================

open System
open Feliz
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.Showcase.Geo3D

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── emitter geometry & exact presets ────────────────────────────────────────
// With E1 = (-1.2, 0, 0), E2 = (+1.2, 0, 0), E3 = (0, 1.5, 0) and equal radius R:
//   S1 ∩ S2 is real for R > 1.20.
//   S1 ∩ S2 ∩ S3 lies at x = 0, y = 0.27, z² = R² - 1.5129 = R² - 1.23².
// So R = 1.85 -> Real pair, R = 1.23 -> exact Tangent, R = 1.21 -> Real circle
// but Imaginary point pair, R = 0.95 -> Imaginary circle and Imaginary pair.

let e1Centre: V3 = -1.2, 0.0, 0.0
let e2Centre: V3 = 1.2, 0.0, 0.0
let e3Centre: V3 = 0.0, 1.5, 0.0
let horizonZ = -0.35
let tangentThreshold = 1e-5

let seedOpsAt (radius: float) : GeometricOp<string> list =
  [ GeometricOp.Add("e1", Form.Sphere(e1Centre, radius))
    GeometricOp.Add("e2", Form.Sphere(e2Centre, radius))
    GeometricOp.Add("e3", Form.Sphere(e3Centre, radius))
    GeometricOp.Add("horizon", Form.Plane((0.0, 0.0, 1.0), horizonZ)) ]

let initialRadius = 1.85
let initialSession () : OpSession = initSession (seedOpsAt initialRadius)

// ─── 3D CGA meet analysis (100% Fuaran.Compute.GeometricAlgebra) ─────────────

[<RequireQualifiedAccess>]
type FixClass =
  | Real of V3 * V3
  | Tangent of V3
  | Imaginary of centre: V3 * sqRadius: float
  | Degenerate of string

type TrilaterationReadout =
  { Spheres: (string * Sphere * V3 * float) list
    Horizon: Plane option
    Circle12: Circle option
    Circle12Kind: string
    Circle12Radius: float option
    PointPair123: PointPair option
    PointPairSqRadius: float option
    Fix: FixClass
    UpperFix: V3 option }

let private readSphere (name: string) (st: GeometricState<string>) : (string * Sphere * V3 * float) option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Sphere s) ->
    match Sphere.centre s, Sphere.squaredRadius s with
    | Ok c, Ok r2 when r2 >= 0.0 -> Some(name, s, c, sqrt r2)
    | _ -> None
  | _ -> None

let private readPlane (name: string) (st: GeometricState<string>) : Plane option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Plane p) -> Some p
  | _ -> None

/// Compute the full 3D CGA meet chain:
///   1. `c12 = Sphere.meet s1 s2`
///   2. `pp  = Blade.meet (Circle.toMultivector c12) (Sphere.toMultivector s3) |> PointPair.ofMultivector`
///   3. `PointPair.points tangentThreshold pp` -> `Real | Tangent | Imaginary`
///   4. Disambiguate real pair against the receiver-horizon `Plane` via `Plane.signedDistance`.
let analyze (st: GeometricState<string>) : TrilaterationReadout =
  let s1Opt = readSphere "e1" st
  let s2Opt = readSphere "e2" st
  let s3Opt = readSphere "e3" st
  let horizon = readPlane "horizon" st
  let spheres = [ s1Opt; s2Opt; s3Opt ] |> List.choose id

  let c12Opt =
    match s1Opt, s2Opt with
    | Some(_, s1, _, _), Some(_, s2, _, _) -> Some(Sphere.meet s1 s2)
    | _ -> None

  let c12Kind, c12Radius =
    match c12Opt with
    | Some c ->
      let kindStr =
        match Circle.kind tangentThreshold c with
        | Ok(CircleKind.Round Reality.Real) -> "Round (Real)"
        | Ok(CircleKind.Round Reality.Tangent) -> "Round (Tangent)"
        | Ok(CircleKind.Round Reality.Imaginary) -> "Round (Imaginary)"
        | Ok(CircleKind.Flat _) -> "Flat"
        | Ok CircleKind.AtInfinity -> "AtInfinity"
        | Ok CircleKind.Zero -> "Zero"
        | Ok CircleKind.NoObject -> "NoObject"
        | Error e -> sprintf "Refused(%A)" e

      let rad =
        match Circle.squaredRadius c with
        | Ok r2 when r2 > 0.0 && not (Double.IsInfinity r2) -> Some(sqrt r2)
        | _ -> None

      kindStr, rad
    | None -> "none", None

  let ppOpt =
    match c12Opt, s3Opt with
    | Some c12, Some(_, s3, _, _) ->
      let mv = Blade.meet (Circle.toMultivector c12) (Sphere.toMultivector s3)
      Some(PointPair.ofMultivector mv)
    | _ -> None

  let ppSqR =
    ppOpt
    |> Option.bind (fun pp ->
      match PointPair.squaredRadius pp with
      | Ok r2 -> Some r2
      | Error _ -> None)

  let fix =
    match ppOpt with
    | None -> FixClass.Degenerate "missing emitter"
    | Some pp ->
      match PointPair.points tangentThreshold pp with
      | Ok(PairPoints.Real(p1, p2)) ->
        match Point.coordinates p1, Point.coordinates p2 with
        | Ok a, Ok b -> FixClass.Real(a, b)
        | _ -> FixClass.Degenerate "unreadable real pair"
      | Ok(PairPoints.Tangent(x, y, z)) -> FixClass.Tangent(x, y, z)
      | Ok(PairPoints.Imaginary(ctr, r2)) -> FixClass.Imaginary(ctr, r2)
      | Error e -> FixClass.Degenerate(sprintf "%A" e)

  let upperFix =
    match fix, horizon with
    | FixClass.Real(a, b), Some pl ->
      let dist (v: V3) =
        match Point.up v |> Result.bind (fun p -> Plane.signedDistance p pl) with
        | Ok d -> d
        | Error _ -> Double.NegativeInfinity

      if dist a >= dist b then Some a else Some b
    | FixClass.Tangent p, _ -> Some p
    | _ -> None

  { Spheres = spheres
    Horizon = horizon
    Circle12 = c12Opt
    Circle12Kind = c12Kind
    Circle12Radius = c12Radius
    PointPair123 = ppOpt
    PointPairSqRadius = ppSqR
    Fix = fix
    UpperFix = upperFix }

// ─── 3D figure ───────────────────────────────────────────────────────────────

let private emitterPalette =
  [| "#3b82f6", "#1d4ed8"; "#10b981", "#047857"; "#f59e0b", "#b45309" |]

let figure (cam: Camera) (showHorizonRings: bool) (session: OpSession) : Node<obj> =
  let r = cameraRotor cam
  let info = analyze session.State

  let shapes =
    [ yield! axesShapes cam r 2.8
      // Receiver-horizon plane
      match info.Horizon with
      | Some pl ->
        let n = Plane.normal pl |> vUnit
        let d = Plane.distance pl
        yield! planePatchShapes cam r (vScale d n) n 3.0 "#94a3b8" "#475569" 0.09 4
      | None -> ()
      // Expanding wavefront spheres and their emitter centres
      for i, (name, sp, ctr, _) in List.indexed info.Spheres do
        let fill, stroke = emitterPalette.[i % emitterPalette.Length]
        yield! cgaSphereShapes cam r sp fill stroke 0.09 0.52
        yield! pointShapes cam r ctr 1.1 stroke None (Some(name.ToUpperInvariant()))

        if showHorizonRings then
          match info.Horizon with
          | Some pl ->
            let ring = Sphere.meetPlane sp pl
            yield! cgaCircleShapes cam r ring 36 stroke 0.32 0.55 0.25
          | None -> ()
      // S1 ∩ S2 intersection circle (glowing purple ring)
      match info.Circle12 with
      | Some c12 -> yield! cgaCircleShapes cam r c12 48 "#9333ea" 0.72 0.95 0.35
      | None -> ()
      // S1 ∩ S2 ∩ S3 point pair (Real / Tangent / Imaginary)
      match info.Fix with
      | FixClass.Real(a, b) ->
        yield segmentShape cam r a b "#dc2626" 0.42 0.75
        let aUpper = info.UpperFix = Some a
        let bUpper = info.UpperFix = Some b

        yield!
          pointShapes
            cam
            r
            a
            (if aUpper then 1.6 else 1.25)
            "#dc2626"
            (if aUpper then Some "#f59e0b" else None)
            (Some(if aUpper then "Fix (above)" else "Ghost (below)"))

        yield!
          pointShapes
            cam
            r
            b
            (if bUpper then 1.6 else 1.25)
            "#dc2626"
            (if bUpper then Some "#f59e0b" else None)
            (Some(if bUpper then "Fix (above)" else "Ghost (below)"))
      | FixClass.Tangent p -> yield! pointShapes cam r p 1.7 "#d97706" (Some "#fbbf24") (Some "Tangent lock")
      | FixClass.Imaginary(ctr, r2) ->
        // Draw the dual imaginary radius as a faint dashed-feel ring around the closest approach centre.
        let imagR = sqrt (abs r2)

        if imagR > 0.04 then
          yield! circleRingShapes cam r ctr imagR (0.0, 1.0, 0.0) 24 "#64748b" 0.42 0.65 0.3

        yield! pointShapes cam r ctr 1.15 "#64748b" (Some "#94a3b8") (Some "Imaginary (r² < 0)")
      | FixClass.Degenerate _ -> () ]
    |> sortShapes

  Fuaran.drawingSpec
    "wavefront-trilateration-figure"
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
              "3D expanding spherical wavefronts, sphere-sphere intersection circle, and three-way point-pair fix"
          )
        Description =
          Some(
            TextSource.Literal(
              sprintf
                "Three spherical wavefronts, S1 meet S2 is %s, %d ops in stream."
                info.Circle12Kind
                session.Records.Length
            )
          ) }

// ─── React page ──────────────────────────────────────────────────────────────

[<ReactComponent>]
let private WavefrontTrilaterationView () : ReactElement =
  let cam, setCam = React.useState defaultCamera
  let session, setSession = React.useState initialSession
  let showHorizonRings, setShowHorizonRings = React.useState true

  let info = analyze session.State
  let node = figure cam showHorizonRings session

  let scaleAll (factor: float) =
    let ops =
      info.Spheres
      |> List.map (fun (name, _, ctr, _) -> GeometricOp.Scale(name, ctr, factor))

    setSession (appendOps ops session)

  let nudgeE3 (dy: float) =
    setSession (appendOp (GeometricOp.Translate("e3", (0.0, dy, 0.0))) session)

  let testInvalidScale () =
    setSession (appendOp (GeometricOp.Scale("e1", e1Centre, 0.0)) session)

  let loadPreset (radius: float) =
    setSession (initSession (seedOpsAt radius))

  let controls =
    Html.div
      [ prop.className "geo3d-controls"
        prop.children
          [ Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> scaleAll 1.10)
                        prop.text "Expand wavefronts ×1.10 (Dilator Scale)" ]
                    Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> scaleAll (1.0 / 1.10))
                        prop.text "Contract wavefronts ÷1.10 (Scale)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> nudgeE3 0.25)
                        prop.text "Nudge E₃ +y (Translate)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> nudgeE3 -0.25)
                        prop.text "Nudge E₃ −y (Translate)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setSession (invertLastOp session))
                        prop.text "Rewind last op (invert)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> testInvalidScale ())
                        prop.text "Test Scale ×0 (refusal)" ] ] ]
            Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> loadPreset 1.85)
                        prop.text "Preset: Real pair (R = 1.85)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> loadPreset 1.23)
                        prop.text "Preset: Tangent lock (R = 1.23)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> loadPreset 1.21)
                        prop.text "Preset: Imaginary fix (R = 1.21)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> loadPreset 0.95)
                        prop.text "Preset: Too early (R = 0.95)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setShowHorizonRings (not showHorizonRings))
                        prop.text (
                          if showHorizonRings then
                            "Hide horizon meet rings"
                          else
                            "Show horizon meet rings"
                        ) ] ] ] ] ]

  let dotCol, headline, detail =
    match info.Fix with
    | FixClass.Real(a, b) ->
      "#2f9e5b",
      "Real fix: PairPoints.Real — two exact 3D solutions.",
      sprintf
        " Points %s and %s (r² = %.4f); horizon plane selects %s."
        (fmt3 a)
        (fmt3 b)
        (info.PointPairSqRadius |> Option.defaultValue 0.0)
        (info.UpperFix |> Option.map fmt3 |> Option.defaultValue "—")
    | FixClass.Tangent p ->
      "#d97706",
      "Tangent lock: PairPoints.Tangent — all three wavefronts kiss at one point.",
      sprintf " Grazing point %s (r² = %.2e)." (fmt3 p) (info.PointPairSqRadius |> Option.defaultValue 0.0)
    | FixClass.Imaginary(ctr, r2) ->
      "#64748b",
      "Imaginary fix: PairPoints.Imaginary — wavefronts miss (no crash, no NaN).",
      sprintf " PointPair.squaredRadius = %.4f (< 0); closest approach centre = %s." r2 (fmt3 ctr)
    | FixClass.Degenerate reason -> "#dc2626", "Degenerate meet.", " " + reason

  let verdict =
    Html.p
      [ prop.className "geo-verdict"
        prop.role "status"
        prop.children
          [ Html.span [ prop.className "geo-dot"; prop.style [ style.backgroundColor dotCol ] ]
            Html.strong [ prop.text headline ]
            Html.span detail ] ]

  let stagePanel =
    Exhibit.panel
      "Expanding spherical wavefronts and 3D blade meets"
      "Blue, green and amber spheres: expanding wavefronts from E1, E2, E3. Purple ring: S1 ∩ S2 (Sphere.meet). Red/amber/grey markers: S1 ∩ S2 ∩ S3 (Blade.meet -> PointPair). Horizon rings: Sphere.meetPlane."
      [ OrbitStage
          cam
          setCam
          defaultCamera
          "3D expanding spherical wavefronts, circle intersection and three-way trilateration point pair. Drag or press arrow keys to orbit."
          node
        controls
        verdict ]

  let meetTable =
    Exhibit.panel
      "The meet chain — grade 4 → grade 3 → grade 2"
      "In Cl(4,1), every intersection is the same dual contraction B* ⌋ A (Sphere.meet, Blade.meet, Sphere.meetPlane), and Reality classifies Real, Tangent and Imaginary outcomes cleanly."
      [ Html.table
          [ prop.className "geo-bits"
            prop.children
              [ Html.thead [ Html.tr [ Html.th "Stage"; Html.th "Algebraic call"; Html.th "Result" ] ]
                Html.tbody
                  [ for (name, _, ctr, rad) in info.Spheres do
                      yield
                        Html.tr
                          [ Html.td (sprintf "Emitter %s (grade 4)" (name.ToUpperInvariant()))
                            Html.td [ Html.code "Sphere" ]
                            Html.td (sprintf "centre %s · radius %.3f" (fmt3 ctr) rad) ]
                    yield
                      Html.tr
                        [ Html.td "Pairwise arrival ring (grade 3)"
                          Html.td [ Html.code "Sphere.meet s1 s2" ]
                          Html.td (
                            match info.Circle12Radius with
                            | Some rad -> sprintf "%s · radius %.3f" info.Circle12Kind rad
                            | None -> info.Circle12Kind
                          ) ]
                    yield
                      Html.tr
                        [ Html.td "Three-way fix (grade 2)"
                          Html.td [ Html.code "Blade.meet c12 s3 |> PointPair.points" ]
                          Html.td (
                            match info.Fix with
                            | FixClass.Real(a, b) -> sprintf "Real: %s & %s" (fmt3 a) (fmt3 b)
                            | FixClass.Tangent p -> sprintf "Tangent: %s" (fmt3 p)
                            | FixClass.Imaginary(ctr, r2) -> sprintf "Imaginary: r² = %.4f, centre %s" r2 (fmt3 ctr)
                            | FixClass.Degenerate msg -> msg
                          ) ]
                    yield
                      Html.tr
                        [ Html.td "Horizon disambiguation"
                          Html.td [ Html.code "Plane.signedDistance" ]
                          Html.td (
                            match info.UpperFix with
                            | Some p -> sprintf "Selected receiver fix: %s" (fmt3 p)
                            | None -> "No real receiver fix"
                          ) ] ] ] ] ]

  let opsPanel =
    streamPanel
      "Wavefront history on the hash-chained op stream"
      "Click 'Nudge E₃ +y' several times and watch GeometricOps.compact merge those adjacent Translate ops into one. Click 'Expand wavefronts' (Scale) or 'Test Scale ×0' to see Dilator scaling, exact inverse rewind, and typed GeometricOpRefusal handling."
      session

  Exhibit.shell
    "wavefront-trilateration"
    "Wavefront Trilateration"
    "Three 3D emitters send expanding spherical wavefronts. In conformal geometric algebra, intersecting two spheres is one meet (a Circle), meeting that circle with a third sphere is one more meet (a PointPair), and when measurements fall out of range the algebra classifies the PointPair as Imaginary with a negative squared radius instead of producing NaN — while wavefront expansion and emitter moves ride a hash-chained GeometricAlgebraOps stream."
    [ stagePanel
      meetTable
      opsPanel
      Exhibit.wireDrawer "The 3D figure, as the Drawing node the renderer drew" (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "Every wavefront Sphere, the pairwise Circle (Sphere.meet), the three-way PointPair (Blade.meet), the horizon rings (Sphere.meetPlane), and the Real / Tangent / Imaginary classification (PointPair.points) run in your browser from Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Wavefront expansion uses GeometricOp.Scale (Dilator.ofCentreFactor), emitter moves use GeometricOp.Translate, Rewind calls GeometricOps.invert, Compact calls GeometricOps.compact, and Scale ×0 surfaces Geometry(NonPositiveFactor) without altering state or breaking the SHA-256 chain."
      Exhibit.Claim.Verified "The 3D scene is a typed Fuaran Drawing node whose canonical wire JSON sits in the drawer."
      Exhibit.Claim.Limit
        "Perspective screen projection and depth ordering are ordinary page arithmetic for placing SVG shapes; all intersections and classifications come from the published packages."
      Exhibit.Claim.Limit
        "The Tangent preset uses threshold 1e-5 in PointPair.points to classify the R = 1.23 grazing state cleanly across IEEE 754 rounding." ]

let page: ReactElement = WavefrontTrilaterationView()
