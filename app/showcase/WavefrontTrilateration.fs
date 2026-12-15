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
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Drawing3D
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

/// Each emitter's sphere fill and its stroke. The fills stay literal: a shaded
/// sphere's fill is modulated by the light only when it is a literal colour.
let private emitterPalette =
  [| "#3b82f6", "var(--fuaran-chart-series-1)"
     "#10b981", "var(--fuaran-chart-series-4)"
     "#f59e0b", "var(--fuaran-chart-series-2)" |]

let cameraPrefix = "wt-cam"

let figure (cam: CameraState) (showHorizonRings: bool) (session: OpSession) : Node<obj> =
  let info = analyze (viewedState session)

  let primitives: Primitive3D list =
    [ yield! axesPrimitives 2.8
      // Receiver-horizon plane
      match info.Horizon with
      | Some pl ->
        let n = Plane.normal pl |> vUnit
        let d = Plane.distance pl
        yield planePatchPrimitive (vScale d n) n 3.0 "#94a3b8" "var(--fuaran-surface-muted-ink)" 0.11 4
      | None -> ()
      // Expanding wavefront spheres and their emitter centres
      for i, (name, sp, ctr, _) in List.indexed info.Spheres do
        let fill, stroke = emitterPalette.[i % emitterPalette.Length]
        yield! cgaSpherePrimitives sp fill stroke 0.22
        yield! pointPrimitives ctr 1.1 stroke None (Some(name.ToUpperInvariant()))

        if showHorizonRings then
          match info.Horizon with
          | Some pl ->
            let ring = Sphere.meetPlane sp pl
            yield! cgaCirclePrimitives ring 36 stroke 0.32 0.55
          | None -> ()
      // S1 ∩ S2 intersection circle (glowing purple ring)
      match info.Circle12 with
      | Some c12 -> yield! cgaCirclePrimitives c12 48 "var(--fuaran-chart-series-5)" 0.72 0.95
      | None -> ()
      // S1 ∩ S2 ∩ S3 point pair (Real / Tangent / Imaginary)
      match info.Fix with
      | FixClass.Real(a, b) ->
        yield segmentPrimitive a b "var(--fuaran-chart-series-8)" 0.42 0.75
        let aUpper = info.UpperFix = Some a
        let bUpper = info.UpperFix = Some b

        yield!
          pointPrimitives
            a
            (if aUpper then 1.6 else 1.25)
            "var(--fuaran-chart-series-8)"
            (if aUpper then Some "var(--fuaran-chart-series-2)" else None)
            (Some(if aUpper then "Fix (above)" else "Ghost (below)"))

        yield!
          pointPrimitives
            b
            (if bUpper then 1.6 else 1.25)
            "var(--fuaran-chart-series-8)"
            (if bUpper then Some "var(--fuaran-chart-series-2)" else None)
            (Some(if bUpper then "Fix (above)" else "Ghost (below)"))
      | FixClass.Tangent p ->
        yield!
          pointPrimitives
            p
            1.7
            "var(--fuaran-tone-warning-fg)"
            (Some "var(--fuaran-chart-series-2)")
            (Some "Tangent lock")
      | FixClass.Imaginary(ctr, r2) ->
        // Draw the dual imaginary radius as a dashed 3D ring around the closest approach centre.
        let imagR = sqrt (abs r2)

        if imagR > 0.04 then
          yield circleRingPrimitive ctr imagR (0.0, 1.0, 0.0) 24 "var(--fuaran-surface-muted-ink)" 0.42 0.65 true

        yield!
          pointPrimitives
            ctr
            1.15
            "var(--fuaran-surface-muted-ink)"
            (Some "var(--fuaran-surface-rule)")
            (Some "Imaginary (r² < 0)")
      | FixClass.Degenerate _ -> () ]

  let desc =
    sprintf "Three spherical wavefronts, S1 meet S2 is %s, %d ops in stream." info.Circle12Kind session.Records.Length

  projectScene
    "wavefront-trilateration-figure"
    cameraPrefix
    cam
    "3D expanding spherical wavefronts, sphere-sphere intersection circle, and three-way point-pair fix"
    desc
    primitives

// ─── the page: a pure Fuaran MVU component ───────────────────────────────────

type private Model =
  { ScopeId: string
    Cam: CameraState
    ShowHorizonRings: bool
    Session: OpSession }

[<RequireQualifiedAccess>]
type private Msg =
  | ScaleAll of float
  | NudgeE3 of float
  | InvertLast
  | TestInvalidScale
  | LoadPreset of float
  | ToggleHorizonRings
  | Stream of StreamMsg
  | CameraMoved of CameraState
  | NoOp

let private updateModel (msg: Msg) (model: Model) : Model =
  let session = model.Session
  let withSession s = { model with Session = s }

  match msg with
  | Msg.ScaleAll factor ->
    let ops =
      (analyze session.State).Spheres
      |> List.map (fun (name, _, ctr, _) -> GeometricOp.Scale(name, ctr, factor))

    withSession (appendOps ops session)
  | Msg.NudgeE3 dy -> withSession (appendOp (GeometricOp.Translate("e3", (0.0, dy, 0.0))) session)
  | Msg.InvertLast -> withSession (invertLastOp session)
  | Msg.TestInvalidScale -> withSession (appendOp (GeometricOp.Scale("e1", e1Centre, 0.0)) session)
  | Msg.LoadPreset radius -> withSession (initSession (seedOpsAt radius))
  | Msg.ToggleHorizonRings ->
    { model with
        ShowHorizonRings = not model.ShowHorizonRings }
  | Msg.Stream sm -> withSession (applyStreamMsg sm session)
  | Msg.CameraMoved cam -> { model with Cam = cam }
  | Msg.NoOp -> model

let private view (model: Model) : Node<Msg> =
  let session = model.Session
  let showHorizonRings = model.ShowHorizonRings
  let info = analyze (viewedState session)
  let node = figure model.Cam showHorizonRings session

  let verdictTone, headline, detail =
    match info.Fix with
    | FixClass.Real(a, b) ->
      ToneVariant.Success,
      "Real fix: PairPoints.Real — two exact 3D solutions",
      sprintf
        "Points %s and %s (r² = %.4f); horizon plane selects %s."
        (fmt3 a)
        (fmt3 b)
        (info.PointPairSqRadius |> Option.defaultValue 0.0)
        (info.UpperFix |> Option.map fmt3 |> Option.defaultValue "—")
    | FixClass.Tangent p ->
      ToneVariant.Warning,
      "Tangent lock: PairPoints.Tangent — all three wavefronts kiss at one point",
      sprintf "Grazing point %s (r² = %.2e)." (fmt3 p) (info.PointPairSqRadius |> Option.defaultValue 0.0)
    | FixClass.Imaginary(ctr, r2) ->
      ToneVariant.Info,
      "Imaginary fix: PairPoints.Imaginary — wavefronts miss (no crash, no NaN)",
      sprintf "PointPair.squaredRadius = %.4f (< 0); closest approach centre = %s." r2 (fmt3 ctr)
    | FixClass.Degenerate reason -> ToneVariant.Critical, "Degenerate meet", reason

  let controlsAndVerdictTree: Node<Msg> =
    uiStack
      "wt-controls-root"
      8
      ([ uiTraverseRow "wt" session Msg.Stream Msg.InvertLast (Msg.LoadPreset initialRadius)
         uiRow
           "wt-actions-row"
           6
           [ uiButton "wt-expand" "Expand ×1.10" Fuaran.primaryButton false (Msg.ScaleAll 1.10)
             uiButton "wt-contract" "Contract ÷1.10" Fuaran.primaryButton false (Msg.ScaleAll(1.0 / 1.10))
             uiButton "wt-nudge-up" "Nudge E₃ +y" Fuaran.secondaryButton false (Msg.NudgeE3 0.25)
             uiButton "wt-nudge-dn" "Nudge E₃ −y" Fuaran.secondaryButton false (Msg.NudgeE3 -0.25)
             uiButton "wt-bad-scale" "Scale ×0 (refusal)" Fuaran.destructiveButton false Msg.TestInvalidScale
             uiButton "wt-preset-real" "Real (1.85)" Fuaran.secondaryButton false (Msg.LoadPreset 1.85)
             uiButton "wt-preset-tan" "Tangent (1.23)" Fuaran.secondaryButton false (Msg.LoadPreset 1.23)
             uiButton "wt-preset-imag" "Imaginary (1.21)" Fuaran.secondaryButton false (Msg.LoadPreset 1.21)
             uiButton "wt-preset-early" "Early (0.95)" Fuaran.secondaryButton false (Msg.LoadPreset 0.95)
             uiButton
               "wt-toggle-rings"
               (if showHorizonRings then
                  "Hide horizon rings"
                else
                  "Show horizon rings")
               Fuaran.tertiaryButton
               false
               Msg.ToggleHorizonRings ] ]
       @ uiRefusalNodes "wt" session
       @ [ uiCallout "wt-verdict" verdictTone (Some headline) detail ])

  let stagePanel =
    Exhibit.panelTree
      "wt-stage-panel"
      "Expanding spherical wavefronts and 3D blade meets"
      "Blue, green and amber spheres: expanding wavefronts from E1, E2, E3. Purple ring: S1 ∩ S2 (Sphere.meet). Red/amber/grey markers: S1 ∩ S2 ∩ S3 (Blade.meet -> PointPair). Horizon rings: Sphere.meetPlane."
      [ stageTree "wt-orbit-hint" (Node.mapMsg (fun _ -> Msg.NoOp) node)
        controlsAndVerdictTree ]

  let meetRows =
    [ for (name, _, ctr, rad) in info.Spheres do
        yield
          [ sprintf "Emitter %s (grade 4)" (name.ToUpperInvariant())
            "`Sphere`"
            sprintf "centre `%s` · radius %.3f" (fmt3 ctr) rad ]
      yield
        [ "Pairwise arrival ring (grade 3)"
          "`Sphere.meet s1 s2`"
          match info.Circle12Radius with
          | Some rad -> sprintf "%s · radius %.3f" info.Circle12Kind rad
          | None -> info.Circle12Kind ]
      yield
        [ "Three-way fix (grade 2)"
          "`Blade.meet c12 s3 \\|> PointPair.points`"
          match info.Fix with
          | FixClass.Real(a, b) -> sprintf "Real: `%s` & `%s`" (fmt3 a) (fmt3 b)
          | FixClass.Tangent p -> sprintf "Tangent: `%s`" (fmt3 p)
          | FixClass.Imaginary(ctr, r2) -> sprintf "Imaginary: r² = %.4f, centre `%s`" r2 (fmt3 ctr)
          | FixClass.Degenerate msg -> msg ]
      yield
        [ "Horizon disambiguation"
          "`Plane.signedDistance`"
          match info.UpperFix with
          | Some p -> sprintf "Selected receiver fix: `%s`" (fmt3 p)
          | None -> "No real receiver fix" ] ]

  let meetTable =
    Exhibit.panelTree
      "wt-meet-panel"
      "The meet chain — grade 4 → grade 3 → grade 2"
      "In Cl(4,1), every intersection is the same dual contraction B* ⌋ A (Sphere.meet, Blade.meet, Sphere.meetPlane), and Reality classifies Real, Tangent and Imaginary outcomes cleanly."
      [ uiTable "wt-meet-table" [ "Stage"; "Algebraic call"; "Result" ] meetRows ]

  let opsPanel =
    streamPanelTree
      "wt"
      "Wavefront history on the hash-chained op stream"
      "Use the traverse controls under the diagram to walk backwards and forwards across wavefront expansions and emitter moves; inspect the recorded stream and GeometricOps.compact below."
      session

  Exhibit.shellTree
    "wavefront-trilateration"
    "Wavefront Trilateration"
    "Three 3D emitters send expanding spherical wavefronts. In conformal geometric algebra, intersecting two spheres is one meet (a Circle), meeting that circle with a third sphere is one more meet (a PointPair), and when measurements fall out of range the algebra classifies the PointPair as Imaginary with a negative squared radius instead of producing NaN — while wavefront expansion and emitter moves ride a hash-chained GeometricAlgebraOps stream you can walk forwards and backwards."
    [ stagePanel
      meetTable
      opsPanel
      Exhibit.wireDrawerTree
        "wt-figure-wire"
        "The 3D figure, as the Drawing node the renderer drew"
        (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "Every wavefront Sphere, the pairwise Circle (Sphere.meet), the three-way PointPair (Blade.meet), the horizon rings (Sphere.meetPlane), and the Real / Tangent / Imaginary classification (PointPair.points) run in your browser from Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Every control button, verdict callout, meet-chain table, op-stream scrubber, and the 3D Drawing itself is rendered as a typed Fuaran.UI tree through Fuaran.UI.Renderer."
      Exhibit.Claim.Verified
        "Wavefront expansion uses GeometricOp.Scale (Dilator.ofCentreFactor), emitter moves use GeometricOp.Translate, stepping backwards/forwards replays any prefix via OpStream.replay, Invert calls GeometricOps.invert, Compact calls GeometricOps.compact, and Scale ×0 surfaces Geometry(NonPositiveFactor)."
      Exhibit.Claim.Verified
        "3D perspective projection, near-plane clipping, directional shading, painter's depth sorting, and interactive orbit/pan/zoom/reset all run declaratively through Fuaran.UI.Drawing3D and DrawingSpec.Manipulation (Action.SetState) with the CGA Rotor supplied as Camera3D.Orient." ]

open Fuaran.MVU
open Fuaran.UI.MVU

[<RequireQualifiedAccess>]
type private Resource = Camera of scopeId: string

let private pageId = "wavefront-trilateration"

let private componentSpec: Component<string, Model, Msg, NoEffect, Resource, TreeView<Msg>> =
  { Init =
      fun scopeId ->
        { ScopeId = scopeId
          Cam = defaultCamera
          ShowHorizonRings = true
          Session = initialSession () },
        []
    Update = fun _ msg model -> updateModel msg model, []
    Resources = fun model -> Map [ ResourceKey [ "camera"; model.ScopeId ], Resource.Camera model.ScopeId ]
    View = view >> TreeView.ofTree }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase
    (fun _ -> invalidOp "wavefront-trilateration declares no commands")
    (fun _ (Resource.Camera scopeId) -> startCamera pageId scopeId cameraPrefix Msg.CameraMoved)
    componentSpec
  |> ChildBody.mapView (TreeView.map box)
