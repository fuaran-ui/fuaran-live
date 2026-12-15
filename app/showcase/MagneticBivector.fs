module Fuaran.Showcase.MagneticBivector

// ============================================================================
//  The Magnetic Bivector — a magnetic field is an oriented plane, not an
//  arrow: Lorentz contraction, helical `Motor` motion, mirror parity, and a
//  hash-chained `GeometricAlgebraOps` stream in the browser.
//
//  Claims the reader can check directly on screen:
//
//   * THE FIELD IS A BIVECTOR. `B` is a grade-2 blade of Cl(4,1) rather than
//     a cross-product axial vector. The Lorentz force on velocity `v` is one
//     left contraction `F = q (v ⌋ B)` (`Multivector.leftContraction`), which
//     stays in the plane of `B` (`F ∧ B = 0`) and perpendicular to `v`
//     (`v · F = 0`).
//   * MIRROR PARITY FALLS OUT WITHOUT PSEUDOVECTORS. Reflecting in a plane of
//     unit normal `n` maps polar vectors by `-n v n` and bivectors by `+n B n`.
//     A mirror parallel to `B` leaves its circulation unchanged (whereas an
//     arrow normal to the mirror would flip); a mirror perpendicular to `B`
//     reverses its circulation — and `q (v' ⌋ B')` equals `F'` bit for bit.
//   * HELICAL MOTION RIDES THE OP STREAM. Every helical step is a parametric
//     `GeometricOp.Screw` chained through `GeometricOps.streamWitness` onto a
//     SHA-256 `OpStream`, interpolated smoothly by `Motor.ofScrew` and
//     `Motor.interpolate`, undone by `GeometricOps.invert`, and collapsed by
//     `GeometricOps.compact` (12 consecutive same-axis screws become 1).
// ============================================================================

open System
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Drawing3D
open Fuaran.Compute.GeometricAlgebra
open Fuaran.Compute.GeometricAlgebraOps
open Fuaran.Showcase.Geo3D

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── physics & algebra (100% Fuaran.Compute.GeometricAlgebra) ────────────────

/// Mirror orientation presets for demonstrating parity on vectors vs bivectors.
[<RequireQualifiedAccess>]
type MirrorKind =
  /// Wall mirror `x = 0` (normal `e1`, perpendicular to the default `xy` field plane).
  | WallYZ
  /// Floor mirror `z = 0` (normal `e3`, parallel to the default `xy` field plane).
  | FloorXY

let mirrorNormal (m: MirrorKind) : V3 =
  match m with
  | MirrorKind.WallYZ -> 1.0, 0.0, 0.0
  | MirrorKind.FloorXY -> 0.0, 0.0, 1.0

let mirrorLabel (m: MirrorKind) : string =
  match m with
  | MirrorKind.WallYZ -> "Wall mirror (x = 0, normal e₁)"
  | MirrorKind.FloorXY -> "Floor mirror (z = 0, normal e₃)"

/// Build the magnetic bivector `B` by rotating the base circulation plane
/// `e2 ∧ e1 = -e1 ∧ e2` (corresponding to classical +e3 field) through a CGA
/// `Rotor` of tilt `tiltRad` about `e1`.
let fieldBivector (tiltRad: float) : Multivector =
  let b0 = bivMv (-1.0, 0.0, 0.0)

  match Rotor.ofAxisAngle (1.0, 0.0, 0.0) tiltRad with
  | Ok r ->
    let rm = Rotor.toMultivector r
    let rr = Multivector.reverse rm

    Multivector.geometricProduct (Multivector.geometricProduct rm b0) rr
    |> Multivector.grade 2
  | Error _ -> b0

/// Exact Lorentz force `F = q (v ⌋ B)` via `Multivector.leftContraction`.
let lorentzForce (q: float) (v: Multivector) (b: Multivector) : Multivector =
  Multivector.leftContraction v b |> Multivector.scale q |> Multivector.grade 1

/// Reflect a polar 1-vector `v` in a mirror of unit normal `n`: `-n v n`.
let reflectVector (n: Multivector) (v: Multivector) : Multivector =
  Multivector.geometricProduct (Multivector.geometricProduct n v) n
  |> Multivector.negate
  |> Multivector.grade 1

/// Reflect a 2-blade bivector `B` in a mirror of unit normal `n`: `+n B n`.
let reflectBivector (n: Multivector) (b: Multivector) : Multivector =
  Multivector.geometricProduct (Multivector.geometricProduct n b) n
  |> Multivector.grade 2

/// Verify parity covariance: `|q(v' ⌋ B') - F'|`, orthogonality `|v · F|`, and
/// coplanarity `|F ∧ B|`. All three vanish algebraically.
let checkInvariants (q: float) (v: Multivector) (b: Multivector) (n: Multivector) : float * float * float =
  let f = lorentzForce q v b
  let vRef = reflectVector n v
  let bRef = reflectBivector n b
  let fRefExpected = reflectVector n f
  let fRefDirect = lorentzForce q vRef bRef

  let parityResidual =
    Multivector.subtract fRefDirect fRefExpected
    |> Multivector.squaredNorm
    |> abs
    |> sqrt

  let orthoResidual = Multivector.scalarProduct v f |> abs

  let planarResidual =
    Multivector.outerProduct f b |> Multivector.squaredNorm |> abs |> sqrt

  parityResidual, orthoResidual, planarResidual

/// Build the initial `GeometricState` ops for the apparatus at a given tilt and mirror.
let cyclotronRadius = 1.65

let seedOps (tiltRad: float) (mirror: MirrorKind) : GeometricOp<string> list =
  let b = fieldBivector tiltRad
  let axisDir = bivectorNormal b |> vUnit
  let u, _ = tangentFrame axisDir
  let startPt = vScale cyclotronRadius u
  let mn = mirrorNormal mirror

  [ GeometricOp.Add("axis", Form.Line((0.0, 0.0, 0.0), axisDir))
    GeometricOp.Add("orbit", Form.Circle((0.0, 0.0, 0.0), cyclotronRadius, axisDir))
    GeometricOp.Add("particle", Form.Point startPt)
    GeometricOp.Add("mirror", Form.Plane(mn, 0.0)) ]

/// Compute the instantaneous velocity vector tangent to the cyclotron orbit plus
/// axial drift `drift` along the field axis.
let particleVelocity (pos: V3) (axisDir: V3) (chargeSign: float) (drift: float) : V3 =
  let a = vUnit axisDir
  let proj = vDot pos a
  let radial = vSub pos (vScale proj a)
  // For positive charge (+1) and B = e2∧e1 (+e3 axis), clockwise circulation is `radial × a`.
  let tangent = vCross radial a |> vUnit |> vScale (1.45 * chargeSign)
  vAdd tangent (vScale drift a)

/// Sample a continuous helical trajectory from the current particle position using
/// `Motor.ofScrew` and `Motor.interpolate` over `samples` segments.
let helicalPreview
  (startPos: V3)
  (axisDir: V3)
  (chargeSign: float)
  (drift: float)
  (turns: float)
  (samples: int)
  : V3 list =
  let totalAngle = -2.0 * Math.PI * turns * chargeSign
  let totalDist = drift * turns * 1.6
  let identityMotor = Motor.ofMultivector (Multivector.ofScalar 1.0)

  match Point.up startPos, Motor.ofScrew (0.0, 0.0, 0.0) axisDir totalAngle totalDist with
  | Ok p0, Ok mEnd ->
    [ for i in 0..samples do
        let t = float i / float samples

        match Motor.interpolate t identityMotor mEnd with
        | Ok mt ->
          match Motor.applyToPoint mt p0 |> Point.coordinates with
          | Ok coords -> yield coords
          | Error _ -> ()
        | Error _ -> () ]
  | _ -> [ startPos ]

// ─── state & figure rendering ────────────────────────────────────────────────

type SceneConfig =
  { TiltRad: float
    ChargeSign: float
    Drift: float
    Mirror: MirrorKind
    ShowReflection: bool }

let initialConfig: SceneConfig =
  { TiltRad = 0.0
    ChargeSign = 1.0
    Drift = 0.45
    Mirror = MirrorKind.WallYZ
    ShowReflection = true }

let initialSession () : OpSession =
  initSession (seedOps initialConfig.TiltRad initialConfig.Mirror)

let private readPoint (name: string) (st: GeometricState<string>) (fallback: V3) : V3 =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Point p) ->
    match Point.coordinates p with
    | Ok c -> c
    | Error _ -> fallback
  | _ -> fallback

let private readCircle (name: string) (st: GeometricState<string>) : Circle option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Circle c) -> Some c
  | _ -> None

let private readLine (name: string) (st: GeometricState<string>) : Line option =
  match GeometricState.tryFind name st with
  | Some(GeometricObject.Line l) -> Some l
  | _ -> None

/// Recover the unit magnetic bivector `B = -a * I3` directly from the viewed
/// guiding-axis direction `a`, so walking the op stream across `Rotate` ops
/// updates `B`, `F` and `B′` in lockstep with `GeometricState`.
let bivectorFromAxis (axisDir: V3) : Multivector =
  let negI3 = Multivector.negate pseudoscalar3

  Multivector.geometricProduct (vecMv (vUnit axisDir)) negI3
  |> Multivector.grade 2

let cameraPrefix = "mb-cam"

/// The `count` helical `Screw` steps the step buttons append, about the field
/// axis at the stream's tip.
let stepHelixOps (cfg: SceneConfig) (tipAxisDir: V3) (count: int) : GeometricOp<string> list =
  let stepAngle = -Math.PI / 6.0 * cfg.ChargeSign
  let stepPitch = cfg.Drift * 0.22
  [ for _ in 1..count -> GeometricOp.Screw("particle", (0.0, 0.0, 0.0), tipAxisDir, stepAngle, stepPitch) ]

/// Build the 3D `Drawing` node for the magnetic bivector scene at `session.Cursor`,
/// projected by `Fuaran.UI.Drawing3D` with declarative `DrawingSpec.Manipulation`.
let figure (cam: CameraState) (cfg: SceneConfig) (session: OpSession) : Node<obj> =
  let st = viewedState session

  let axisDir =
    match readLine "axis" st with
    | Some l -> Line.direction l |> vUnit
    | None -> fieldBivector cfg.TiltRad |> bivectorNormal |> vUnit

  let b = bivectorFromAxis axisDir
  let pos = readPoint "particle" st (cyclotronRadius, 0.0, 0.0)
  let vel = particleVelocity pos axisDir cfg.ChargeSign cfg.Drift
  let vMv = vecMv vel
  let fMv = lorentzForce cfg.ChargeSign vMv b
  let forceVec = mvToVec fMv

  let mNorm = mirrorNormal cfg.Mirror |> vUnit
  let nMv = vecMv mNorm
  let bRef = reflectBivector nMv b
  let vRef = reflectVector nMv vMv |> mvToVec
  let fRef = lorentzForce cfg.ChargeSign (vecMv vRef) bRef |> mvToVec
  let refPos = reflectVector nMv (vecMv pos) |> mvToVec

  // Original bivector disk centred at the guiding-axis origin (shifted slightly off-mirror when showing reflection).
  let bivCentre =
    if cfg.ShowReflection then
      match cfg.Mirror with
      | MirrorKind.WallYZ -> 1.85, 0.0, 0.0
      | MirrorKind.FloorXY -> 0.0, 0.0, 1.45
    else
      0.0, 0.0, 0.0

  let refBivCentre = reflectVector nMv (vecMv bivCentre) |> mvToVec
  let helixPts = helicalPreview pos axisDir cfg.ChargeSign cfg.Drift 1.0 42

  let primitives: Primitive3D list =
    [ yield! axesPrimitives 2.6
      if cfg.ShowReflection then
        yield planePatchPrimitive (0.0, 0.0, 0.0) mNorm 2.7 "#7f8fa6" "var(--fuaran-surface-muted-ink)" 0.13 4
      match readLine "axis" st with
      | Some l -> yield! cgaLinePrimitives l 2.8 "var(--fuaran-chart-series-1)" 0.35 0.55
      | None -> ()
      match readCircle "orbit" st with
      | Some c -> yield! cgaCirclePrimitives c 40 "var(--fuaran-chart-series-1)" 0.48 0.85
      | None -> ()
      yield curvePrimitive helixPts "var(--fuaran-chart-series-4)" 0.52 0.88
      yield! bivectorDiskPrimitives bivCentre axisDir 1.15 -1.0 "#3b82f6" "var(--fuaran-chart-series-1)"
      if cfg.ShowReflection then
        let refAxis = bivectorNormal bRef |> vUnit
        yield! bivectorDiskPrimitives refBivCentre refAxis 1.15 -1.0 "#a855f7" "var(--fuaran-chart-series-5)"
      yield! pointPrimitives pos 1.45 "var(--fuaran-chart-series-6)" (Some "var(--fuaran-chart-series-2)") (Some "q")
      yield! arrowPrimitives pos (vScale 0.72 vel) "var(--fuaran-chart-series-7)" 0.65 0.95 (Some "v")
      yield! arrowPrimitives pos (vScale 0.72 forceVec) "var(--fuaran-chart-series-8)" 0.75 0.98 (Some "F = q(v⌋B)")
      if cfg.ShowReflection then
        yield! pointPrimitives refPos 1.15 "var(--fuaran-chart-series-5)" None None
        yield! arrowPrimitives refPos (vScale 0.65 vRef) "var(--fuaran-chart-series-7)" 0.48 0.72 None
        yield! arrowPrimitives refPos (vScale 0.65 fRef) "var(--fuaran-chart-series-8)" 0.52 0.75 None ]

  // The mirror images' labels. Where the mirror maps a point onto, or beside, its
  // original (at the opening state the particle lies in the wall mirror, so `q′`
  // is drawn at `q` and `F′` along `F`), a primed label at its own place would be
  // drawn over another label: it moves one line down or up, or is withheld, and
  // it is back at its own place as soon as nothing crowds it there.
  let primedLabels: Primitive3D list =
    if cfg.ShowReflection then
      [ yield! pointPrimitives refPos 1.15 "var(--fuaran-chart-series-5)" None (Some "q′")
        yield! arrowPrimitives refPos (vScale 0.65 vRef) "var(--fuaran-chart-series-7)" 0.48 0.72 (Some "v′")
        yield! arrowPrimitives refPos (vScale 0.65 fRef) "var(--fuaran-chart-series-8)" 0.52 0.75 (Some "F′") ]
      |> List.filter isLabelPrimitive
      |> clearOfDrawnLabels cam primitives
    else
      []

  let desc =
    sprintf
      "Magnetic bivector B, charge %+.0f, mirror %s, viewing step %d of %d."
      cfg.ChargeSign
      (mirrorLabel cfg.Mirror)
      session.Cursor
      session.Records.Length

  projectScene
    "magnetic-bivector-figure"
    cameraPrefix
    cam
    "3D magnetic field bivector, Lorentz force contraction, helical motor path and mirror reflection"
    desc
    (primitives @ primedLabels)

// ─── the page: a pure Fuaran MVU component ───────────────────────────────────

type private Model =
  { ScopeId: string
    Cam: CameraState
    Cfg: SceneConfig
    Session: OpSession }

[<RequireQualifiedAccess>]
type private Msg =
  | StepHelix of int
  | ReflectApparatus
  | TiltApparatus
  | InvertLast
  | Reset
  | SetMirror of MirrorKind
  | FlipCharge
  | ToggleReflection
  | Stream of StreamMsg
  | CameraMoved of CameraState
  | NoOp

/// The field axis at the viewed cursor, and at the stream's tip.
let private axesOf (cfg: SceneConfig) (session: OpSession) : V3 * V3 =
  let axisDir =
    match readLine "axis" (viewedState session) with
    | Some l -> Line.direction l |> vUnit
    | None -> fieldBivector cfg.TiltRad |> bivectorNormal |> vUnit

  let tipAxisDir =
    match readLine "axis" session.State with
    | Some l -> Line.direction l |> vUnit
    | None -> axisDir

  axisDir, tipAxisDir

let private rebuild (cfg: SceneConfig) (model: Model) : Model =
  { model with
      Cfg = cfg
      Session = initSession (seedOps cfg.TiltRad cfg.Mirror) }

let private updateModel (msg: Msg) (model: Model) : Model =
  let cfg = model.Cfg
  let session = model.Session

  match msg with
  | Msg.StepHelix count ->
    let _, tipAxisDir = axesOf cfg session

    { model with
        Session = appendOps (stepHelixOps cfg tipAxisDir count) session }
  | Msg.ReflectApparatus ->
    let mn = mirrorNormal cfg.Mirror

    { model with
        Session =
          appendOps
            [ GeometricOp.Reflect("particle", mn, 0.0)
              GeometricOp.Reflect("orbit", mn, 0.0) ]
            session }
  | Msg.TiltApparatus ->
    let delta = 0.40

    { model with
        Cfg =
          { cfg with
              TiltRad = cfg.TiltRad + delta }
        Session =
          appendOps
            [ GeometricOp.Rotate("particle", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
              GeometricOp.Rotate("orbit", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
              GeometricOp.Rotate("axis", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta) ]
            session }
  | Msg.InvertLast ->
    { model with
        Session = invertLastOp session }
  | Msg.Reset -> rebuild initialConfig model
  | Msg.SetMirror m -> rebuild { cfg with Mirror = m } model
  | Msg.FlipCharge ->
    { model with
        Cfg =
          { cfg with
              ChargeSign = -cfg.ChargeSign } }
  | Msg.ToggleReflection ->
    { model with
        Cfg =
          { cfg with
              ShowReflection = not cfg.ShowReflection } }
  | Msg.Stream sm ->
    { model with
        Session = applyStreamMsg sm session }
  | Msg.CameraMoved cam -> { model with Cam = cam }
  | Msg.NoOp -> model

let private view (model: Model) : Node<Msg> =
  let cfg = model.Cfg
  let session = model.Session
  let axisDir, _ = axesOf cfg session
  let st = viewedState session
  let b = bivectorFromAxis axisDir
  let pos = readPoint "particle" st (cyclotronRadius, 0.0, 0.0)
  let vel = particleVelocity pos axisDir cfg.ChargeSign cfg.Drift
  let vMv = vecMv vel
  let fMv = lorentzForce cfg.ChargeSign vMv b
  let nMv = vecMv (mirrorNormal cfg.Mirror |> vUnit)
  let bRef = reflectBivector nMv b
  let vRef = reflectVector nMv vMv
  let fRef = lorentzForce cfg.ChargeSign vRef bRef
  let parityErr, orthoErr, planarErr = checkInvariants cfg.ChargeSign vMv b nMv

  let node = figure model.Cam cfg session
  let sameSign = vDot (bivectorNormal b) (bivectorNormal bRef) > 0.0

  let controlsAndVerdictTree: Node<Msg> =
    uiStack
      "mb-controls-root"
      8
      ([ uiTraverseRow "mb" session Msg.Stream Msg.InvertLast Msg.Reset
         uiRow
           "mb-actions-row"
           6
           [ uiButton "mb-step-1" "Step helix (+30°)" Fuaran.primaryButton false (Msg.StepHelix 1)
             uiButton "mb-step-12" "Run 12 steps (→ compact to 1)" Fuaran.primaryButton false (Msg.StepHelix 12)
             uiButton "mb-reflect" "Reflect apparatus" Fuaran.secondaryButton false Msg.ReflectApparatus
             uiButton "mb-tilt" "Tilt +23°" Fuaran.secondaryButton false Msg.TiltApparatus
             uiButton
               "mb-mirror-wall"
               "Wall mirror (x=0)"
               (if cfg.Mirror = MirrorKind.WallYZ then
                  Fuaran.primaryButton
                else
                  Fuaran.secondaryButton)
               false
               (Msg.SetMirror MirrorKind.WallYZ)
             uiButton
               "mb-mirror-floor"
               "Floor mirror (z=0)"
               (if cfg.Mirror = MirrorKind.FloorXY then
                  Fuaran.primaryButton
                else
                  Fuaran.secondaryButton)
               false
               (Msg.SetMirror MirrorKind.FloorXY)
             uiButton
               "mb-charge"
               (if cfg.ChargeSign > 0.0 then "Charge: +q" else "Charge: −q")
               Fuaran.tertiaryButton
               false
               Msg.FlipCharge
             uiButton
               "mb-toggle-ref"
               (if cfg.ShowReflection then "Hide mirror" else "Show mirror")
               Fuaran.tertiaryButton
               false
               Msg.ToggleReflection ] ]
       @ uiRefusalNodes "mb" session
       @ [ uiCallout
             "mb-verdict"
             (if sameSign then ToneVariant.Success else ToneVariant.Info)
             (Some(
               if sameSign then
                 "Floor mirror (parallel to B): +n B n = +B"
               else
                 "Wall mirror (perpendicular to B): +n B n = −B"
             ))
             (sprintf
               "%s Invariants: |v·F| = %.1e · |F∧B| = %.1e · |q(v′⌋B′) − F′| = %.1e."
               (if sameSign then
                  "The bivector keeps its circulation where a naive arrow normal to the floor would flip."
                else
                  "The bivector reverses its circulation where a naive arrow parallel to the wall would not.")
               orthoErr
               planarErr
               parityErr) ])

  let stagePanel =
    Exhibit.panelTree
      "mb-stage-panel"
      "A magnetic field is a plane, not an arrow"
      "Blue disk: the magnetic bivector B (circulation arrows show its orientation). Red arrow: the Lorentz force F = q(v ⌋ B) computed by one left contraction. Green helix: the exact Motor trajectory. Purple disk: the mirror image B′ = +n B n."
      [ stageTree "mb-orbit-hint" (Node.mapMsg (fun _ -> Msg.NoOp) node)
        controlsAndVerdictTree ]

  let b12, b13, b23 = mvToBiv b
  let br12, br13, br23 = mvToBiv bRef
  let fx, fy, fz = mvToVec fMv
  let frx, fry, frz = mvToVec fRef

  let bladeRows =
    [ "B", "e₁∧e₂", b12
      "B", "e₁∧e₃", b13
      "B", "e₂∧e₃", b23
      "B′ = nBn", "e₁∧e₂", br12
      "B′ = nBn", "e₁∧e₃", br13
      "B′ = nBn", "e₂∧e₃", br23
      "F = q(v⌋B)", "e₁", fx
      "F = q(v⌋B)", "e₂", fy
      "F = q(v⌋B)", "e₃", fz
      "F′ = q(v′⌋B′)", "e₁", frx
      "F′ = q(v′⌋B′)", "e₂", fry
      "F′ = q(v′⌋B′)", "e₃", frz ]
    |> List.map (fun (qName, blade, v) -> [ qName; sprintf "`%s`" blade; v.ToString("G5"); sprintf "`%s`" (bitsOf v) ])

  let bladeTable =
    Exhibit.panelTree
      "mb-blades-panel"
      "The multivector blades and their bits"
      "Every vector and bivector above lives in Cl(4,1) with pinned IEEE 754 arithmetic. Compare B against its mirror image B′ = +n B n and F against F′ = q(v′ ⌋ B′)."
      [ uiTable "mb-blades-table" [ "Quantity"; "Blade"; "Value"; "IEEE 754 bits" ] bladeRows ]

  let opsPanel =
    streamPanelTree
      "mb"
      "Helical motion on the hash-chained op stream"
      "Use the traverse controls under the diagram to walk backwards and forwards through the SHA-256 OpStream; inspect the recorded ops and GeometricOps.compact collapse below."
      session

  Exhibit.shellTree
    "magnetic-bivector"
    "The Magnetic Bivector"
    "In 3D geometric algebra, a magnetic field B is not an axial arrow with a right-hand-rule exception — it is a grade-2 bivector, an oriented plane of circulation. The Lorentz force is one left contraction (v ⌋ B), the particle's helical path is a conformal Motor, mirror parity needs no 'pseudovector' special case, and every motion rides a hash-chained GeometricAlgebraOps stream you can walk forwards and backwards."
    [ stagePanel
      bladeTable
      opsPanel
      Exhibit.wireDrawerTree
        "mb-figure-wire"
        "The 3D figure, as the Drawing node the renderer drew"
        (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "The magnetic field B, velocity v, Lorentz force F = q(v ⌋ B), mirror reflections (-n v n and +n B n), helical Motor interpolation, and Rotor camera all run in your browser from Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Every control button, verdict callout, readout table, op-stream scrubber, and the 3D Drawing itself is rendered as a typed Fuaran.UI tree through Fuaran.UI.Renderer."
      Exhibit.Claim.Verified
        "Every Screw, Rotate and Reflect action appends a parametric op to a SHA-256 OpStream via GeometricOps.streamWitness; stepping backwards/forwards replays any prefix via OpStream.replay, Invert calls GeometricOps.invert, and Compact runs GeometricOps.compact live."
      Exhibit.Claim.Verified
        "3D perspective projection, near-plane clipping, directional shading, painter's depth sorting, and interactive orbit/pan/zoom/reset all run declaratively through Fuaran.UI.Drawing3D and DrawingSpec.Manipulation (Action.SetState) with the CGA Rotor supplied as Camera3D.Orient." ]

open Fuaran.MVU
open Fuaran.UI.MVU

[<RequireQualifiedAccess>]
type private Resource = Camera of scopeId: string

let private pageId = "magnetic-bivector"

let private componentSpec: Component<string, Model, Msg, NoEffect, Resource, TreeView<Msg>> =
  { Init =
      fun scopeId ->
        { ScopeId = scopeId
          Cam = defaultCamera
          Cfg = initialConfig
          Session = initialSession () },
        []
    Update = fun _ msg model -> updateModel msg model, []
    Resources = fun model -> Map [ ResourceKey [ "camera"; model.ScopeId ], Resource.Camera model.ScopeId ]
    View = view >> TreeView.ofTree }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase
    (fun _ -> invalidOp "magnetic-bivector declares no commands")
    (fun _ (Resource.Camera scopeId) -> startCamera pageId scopeId cameraPrefix Msg.CameraMoved)
    componentSpec
  |> ChildBody.mapView (TreeView.map box)
