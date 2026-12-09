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
open Feliz
open Fuaran.UI
open Fuaran.UI.Types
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

/// Build the 3D `Drawing` node for the magnetic bivector scene at `session.Cursor`.
let figure (cam: Camera) (cfg: SceneConfig) (session: OpSession) : Node<obj> =
  let r = cameraRotor cam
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
  let originProj = project cam r (0.0, 0.0, 0.0)

  let shapes =
    [ yield! axesShapes cam r 2.6
      if cfg.ShowReflection then
        yield! planePatchShapes cam r (0.0, 0.0, 0.0) mNorm 2.7 "#7f8fa6" "#4a6583" 0.13 4
      match readLine "axis" st with
      | Some l -> yield! cgaLineShapes cam r l 2.8 "#3c6fb8" 0.35 0.55
      | None -> ()
      match readCircle "orbit" st with
      | Some c -> yield! cgaCircleShapes cam r c 40 "#2b5fa8" 0.48 0.85 0.3
      | None -> ()
      yield! curveShapes cam r helixPts "#2f9e5b" 0.52 0.88 0.35 originProj.Depth
      yield! bivectorDiskShapes cam r bivCentre axisDir 1.15 -1.0 "#3b82f6" "#1d4ed8"
      if cfg.ShowReflection then
        let refAxis = bivectorNormal bRef |> vUnit
        yield! bivectorDiskShapes cam r refBivCentre refAxis 1.15 -1.0 "#a855f7" "#7e22ce"
      yield! pointShapes cam r pos 1.45 "#e11d48" (Some "#f59e0b") (Some "q")
      yield! arrowShapes cam r pos (vScale 0.72 vel) "#0d9488" 0.65 0.95 (Some "v")
      yield! arrowShapes cam r pos (vScale 0.72 forceVec) "#dc2626" 0.75 0.98 (Some "F = q(v⌋B)")
      if cfg.ShowReflection then
        yield! pointShapes cam r refPos 1.15 "#9333ea" None (Some "q′")
        yield! arrowShapes cam r refPos (vScale 0.65 vRef) "#0f766e" 0.48 0.72 (Some "v′")
        yield! arrowShapes cam r refPos (vScale 0.65 fRef) "#b91c1c" 0.52 0.75 (Some "F′") ]
    |> sortShapes

  Fuaran.drawingSpec
    "magnetic-bivector-figure"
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
              "3D magnetic field bivector, Lorentz force contraction, helical motor path and mirror reflection"
          )
        Description =
          Some(
            TextSource.Literal(
              sprintf
                "Magnetic bivector B, charge %+.0f, mirror %s, viewing step %d of %d."
                cfg.ChargeSign
                (mirrorLabel cfg.Mirror)
                session.Cursor
                session.Records.Length
            )
          ) }

// ─── pure Fuaran.UI page ─────────────────────────────────────────────────────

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

[<ReactComponent>]
let private MagneticBivectorView () : ReactElement =
  let cam, setCam = React.useState defaultCamera
  let cfg, setCfg = React.useState initialConfig
  let session, setSession = React.useState initialSession

  let rebuild (nextCfg: SceneConfig) =
    setCfg nextCfg
    setSession (initSession (seedOps nextCfg.TiltRad nextCfg.Mirror))

  let st = viewedState session

  let axisDir =
    match readLine "axis" st with
    | Some l -> Line.direction l |> vUnit
    | None -> fieldBivector cfg.TiltRad |> bivectorNormal |> vUnit

  let tipAxisDir =
    match readLine "axis" session.State with
    | Some l -> Line.direction l |> vUnit
    | None -> axisDir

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

  let stepAngle = -Math.PI / 6.0 * cfg.ChargeSign
  let stepPitch = cfg.Drift * 0.22

  let dispatch (msg: Msg) =
    match msg with
    | Msg.StepHelix count ->
      let ops =
        [ for _ in 1..count -> GeometricOp.Screw("particle", (0.0, 0.0, 0.0), tipAxisDir, stepAngle, stepPitch) ]

      setSession (appendOps ops session)
    | Msg.ReflectApparatus ->
      let mn = mirrorNormal cfg.Mirror

      setSession (
        appendOps
          [ GeometricOp.Reflect("particle", mn, 0.0)
            GeometricOp.Reflect("orbit", mn, 0.0) ]
          session
      )
    | Msg.TiltApparatus ->
      let delta = 0.40

      setCfg
        { cfg with
            TiltRad = cfg.TiltRad + delta }

      setSession (
        appendOps
          [ GeometricOp.Rotate("particle", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
            GeometricOp.Rotate("orbit", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
            GeometricOp.Rotate("axis", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta) ]
          session
      )
    | Msg.InvertLast -> setSession (invertLastOp session)
    | Msg.Reset -> rebuild initialConfig
    | Msg.SetMirror m -> rebuild { cfg with Mirror = m }
    | Msg.FlipCharge ->
      setCfg
        { cfg with
            ChargeSign = -cfg.ChargeSign }
    | Msg.ToggleReflection ->
      setCfg
        { cfg with
            ShowReflection = not cfg.ShowReflection }

  let node = figure cam cfg session
  let sameSign = vDot (bivectorNormal b) (bivectorNormal bRef) > 0.0

  let controlsAndVerdictTree: Node<Msg> =
    uiStack
      "mb-controls-root"
      10
      [ uiRow
          "mb-actions-row"
          8
          [ uiButton "mb-step-1" "Step helix (+30° Screw)" ButtonVariant.Primary false (Msg.StepHelix 1)
            uiButton "mb-step-12" "Run 12 helical steps (→ compact to 1)" ButtonVariant.Primary false (Msg.StepHelix 12)
            uiButton "mb-reflect" "Reflect apparatus (Reflect)" ButtonVariant.Secondary false Msg.ReflectApparatus
            uiButton "mb-tilt" "Tilt field +23° (Rotate)" ButtonVariant.Secondary false Msg.TiltApparatus
            uiButton "mb-invert" "Append algebraic inverse (invert)" ButtonVariant.Secondary false Msg.InvertLast
            uiButton "mb-reset" "Reset" ButtonVariant.Tertiary false Msg.Reset ]
        uiRow
          "mb-options-row"
          8
          [ uiButton
              "mb-mirror-wall"
              "Wall mirror (x = 0, flips B)"
              (if cfg.Mirror = MirrorKind.WallYZ then
                 ButtonVariant.Primary
               else
                 ButtonVariant.Secondary)
              false
              (Msg.SetMirror MirrorKind.WallYZ)
            uiButton
              "mb-mirror-floor"
              "Floor mirror (z = 0, keeps B)"
              (if cfg.Mirror = MirrorKind.FloorXY then
                 ButtonVariant.Primary
               else
                 ButtonVariant.Secondary)
              false
              (Msg.SetMirror MirrorKind.FloorXY)
            uiButton
              "mb-charge"
              (if cfg.ChargeSign > 0.0 then
                 "Charge: +q (flip to −q)"
               else
                 "Charge: −q (flip to +q)")
              ButtonVariant.Secondary
              false
              Msg.FlipCharge
            uiButton
              "mb-toggle-ref"
              (if cfg.ShowReflection then
                 "Hide mirror image"
               else
                 "Show mirror image")
              ButtonVariant.Tertiary
              false
              Msg.ToggleReflection ]
        uiCallout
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
            parityErr) ]

  let stagePanel =
    Exhibit.panel
      "A magnetic field is a plane, not an arrow"
      "Blue disk: the magnetic bivector B (circulation arrows show its orientation). Red arrow: the Lorentz force F = q(v ⌋ B) computed by one left contraction. Green helix: the exact Motor trajectory. Purple disk: the mirror image B′ = +n B n."
      [ OrbitStage
          cam
          setCam
          defaultCamera
          "3D magnetic bivector, Lorentz force, helical motor trajectory and mirror image. Drag or press arrow keys to orbit."
          node
        renderTree dispatch controlsAndVerdictTree ]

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

  let bladeTableTree: Node<obj> =
    uiTable "mb-blades-table" [ "Quantity"; "Blade"; "Value"; "IEEE 754 bits" ] bladeRows

  let bladeTable =
    Exhibit.panel
      "The multivector blades and their bits"
      "Every vector and bivector above lives in Cl(4,1) with pinned IEEE 754 arithmetic. Compare B against its mirror image B′ = +n B n and F against F′ = q(v′ ⌋ B′)."
      [ renderTree ignore bladeTableTree ]

  let opsPanel =
    streamPanel
      "mb"
      "Helical motion on the hash-chained op stream"
      "Walk forwards and backwards through the recorded SHA-256 OpStream to replay any frame of the helix, or click 'Run 12 helical steps' and watch GeometricOps.compact collapse all twelve into one Screw."
      session
      (fun sm -> setSession (applyStreamMsg sm session))

  Exhibit.shell
    "magnetic-bivector"
    "The Magnetic Bivector"
    "In 3D geometric algebra, a magnetic field B is not an axial arrow with a right-hand-rule exception — it is a grade-2 bivector, an oriented plane of circulation. The Lorentz force is one left contraction (v ⌋ B), the particle's helical path is a conformal Motor, mirror parity needs no 'pseudovector' special case, and every motion rides a hash-chained GeometricAlgebraOps stream you can walk forwards and backwards."
    [ stagePanel
      bladeTable
      opsPanel
      Exhibit.wireDrawer "The 3D figure, as the Drawing node the renderer drew" (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "The magnetic field B, velocity v, Lorentz force F = q(v ⌋ B), mirror reflections (-n v n and +n B n), helical Motor interpolation, and Rotor camera all run in your browser from Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Every control button, verdict callout, readout table, op-stream scrubber, and the 3D Drawing itself is rendered as a typed Fuaran.UI tree through Fuaran.UI.Renderer."
      Exhibit.Claim.Verified
        "Every Screw, Rotate and Reflect action appends a parametric op to a SHA-256 OpStream via GeometricOps.streamWitness; stepping backwards/forwards replays any prefix via OpStream.replay, Invert calls GeometricOps.invert, and Compact runs GeometricOps.compact live."
      Exhibit.Claim.Limit
        "Perspective screen projection, depth sorting, and arrowhead placement are ordinary page arithmetic that place SVG pixels; no algebraic claim rests on them."
      Exhibit.Claim.Limit
        "Pointer-drag orbit is host-side event handling around the Drawing node because Fuaran.UI carries no drag gesture." ]

let page: ReactElement = MagneticBivectorView()
