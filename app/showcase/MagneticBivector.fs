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

/// Build the 3D `Drawing` node for the magnetic bivector scene.
let figure (cam: Camera) (cfg: SceneConfig) (session: OpSession) : Node<obj> =
  let r = cameraRotor cam
  let b = fieldBivector cfg.TiltRad
  let axisDir = bivectorNormal b |> vUnit
  let pos = readPoint "particle" session.State (cyclotronRadius, 0.0, 0.0)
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

  // Circulation sign of B and B' relative to their normal vectors.
  let bDotRef = vDot (bivectorNormal b) (bivectorNormal bRef)

  let helixPts = helicalPreview pos axisDir cfg.ChargeSign cfg.Drift 1.0 42
  let originProj = project cam r (0.0, 0.0, 0.0)

  let shapes =
    [ yield! axesShapes cam r 2.6
      // Mirror plane
      if cfg.ShowReflection then
        yield! planePatchShapes cam r (0.0, 0.0, 0.0) mNorm 2.7 "#7f8fa6" "#4a6583" 0.13 4
      // Guiding-centre axis line (from GeometricState)
      match readLine "axis" session.State with
      | Some l -> yield! cgaLineShapes cam r l 2.8 "#3c6fb8" 0.35 0.55
      | None -> ()
      // Cyclotron circle (from GeometricState)
      match readCircle "orbit" session.State with
      | Some c -> yield! cgaCircleShapes cam r c 40 "#2b5fa8" 0.48 0.85 0.3
      | None -> ()
      // Helical trajectory from Motor.ofScrew + Motor.interpolate
      yield! curveShapes cam r helixPts "#2f9e5b" 0.52 0.88 0.35 originProj.Depth
      // Primary magnetic bivector disk B (circulation arrows = sense of B)
      yield! bivectorDiskShapes cam r bivCentre axisDir 1.15 -1.0 "#3b82f6" "#1d4ed8"
      // Reflected bivector disk B' = +n B n
      if cfg.ShowReflection then
        let refAxis = bivectorNormal bRef |> vUnit
        let refSign = if bDotRef >= 0.0 then -1.0 else -1.0
        // `bivectorDiskShapes` aligns +u×+v with `refAxis`, so passing `-1.0` around `refAxis`
        // automatically matches `B'`'s exact reflected circulation sense!
        yield! bivectorDiskShapes cam r refBivCentre refAxis 1.15 refSign "#a855f7" "#7e22ce"
      // Particle position, velocity arrow v, and Lorentz force arrow F = q(v ⌋ B)
      yield! pointShapes cam r pos 1.45 "#e11d48" (Some "#f59e0b") (Some "q")
      yield! arrowShapes cam r pos (vScale 0.72 vel) "#0d9488" 0.65 0.95 (Some "v")
      yield! arrowShapes cam r pos (vScale 0.72 forceVec) "#dc2626" 0.75 0.98 (Some "F = q(v⌋B)")
      // Reflected particle, velocity v' = -n v n, and force F' = q(v' ⌋ B')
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
                "Magnetic bivector B at tilt %.0f degrees, charge %+.0f, mirror %s, %d ops in stream."
                (cfg.TiltRad * 180.0 / Math.PI)
                cfg.ChargeSign
                (mirrorLabel cfg.Mirror)
                session.Records.Length
            )
          ) }

// ─── React page ──────────────────────────────────────────────────────────────

[<ReactComponent>]
let private MagneticBivectorView () : ReactElement =
  let cam, setCam = React.useState defaultCamera
  let cfg, setCfg = React.useState initialConfig
  let session, setSession = React.useState initialSession

  let rebuild (nextCfg: SceneConfig) =
    setCfg nextCfg
    setSession (initSession (seedOps nextCfg.TiltRad nextCfg.Mirror))

  let b = fieldBivector cfg.TiltRad
  let axisDir = bivectorNormal b |> vUnit
  let pos = readPoint "particle" session.State (cyclotronRadius, 0.0, 0.0)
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

  let stepHelix (count: int) =
    let ops =
      [ for _ in 1..count -> GeometricOp.Screw("particle", (0.0, 0.0, 0.0), axisDir, stepAngle, stepPitch) ]

    setSession (appendOps ops session)

  let reflectApparatus () =
    let mn = mirrorNormal cfg.Mirror

    let ops =
      [ GeometricOp.Reflect("particle", mn, 0.0)
        GeometricOp.Reflect("orbit", mn, 0.0) ]

    setSession (appendOps ops session)

  let tiltApparatus () =
    let delta = 0.40

    let nextCfg =
      { cfg with
          TiltRad = cfg.TiltRad + delta }

    setCfg nextCfg

    let ops =
      [ GeometricOp.Rotate("particle", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
        GeometricOp.Rotate("orbit", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta)
        GeometricOp.Rotate("axis", (0.0, 0.0, 0.0), (1.0, 0.0, 0.0), delta) ]

    setSession (appendOps ops session)

  let node = figure cam cfg session

  let controls =
    Html.div
      [ prop.className "geo3d-controls"
        prop.children
          [ Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> stepHelix 1)
                        prop.text "Step helix (+30° Screw)" ]
                    Html.button
                      [ prop.className "geo3d-btn geo3d-btn-primary"
                        prop.onClick (fun _ -> stepHelix 12)
                        prop.text "Run 12 helical steps (→ compact to 1)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> reflectApparatus ())
                        prop.text "Reflect apparatus (Reflect)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> tiltApparatus ())
                        prop.text "Tilt field +23° (Rotate)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> setSession (invertLastOp session))
                        prop.text "Undo last op (invert)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ -> rebuild initialConfig)
                        prop.text "Reset" ] ] ]
            Html.div
              [ prop.className "geo3d-btn-row"
                prop.children
                  [ Html.button
                      [ prop.className (
                          if cfg.Mirror = MirrorKind.WallYZ then
                            "geo3d-btn geo3d-btn-active"
                          else
                            "geo3d-btn"
                        )
                        prop.onClick (fun _ -> rebuild { cfg with Mirror = MirrorKind.WallYZ })
                        prop.text "Wall mirror (x = 0, flips B)" ]
                    Html.button
                      [ prop.className (
                          if cfg.Mirror = MirrorKind.FloorXY then
                            "geo3d-btn geo3d-btn-active"
                          else
                            "geo3d-btn"
                        )
                        prop.onClick (fun _ -> rebuild { cfg with Mirror = MirrorKind.FloorXY })
                        prop.text "Floor mirror (z = 0, keeps B)" ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ ->
                          setCfg
                            { cfg with
                                ChargeSign = -cfg.ChargeSign })
                        prop.text (
                          if cfg.ChargeSign > 0.0 then
                            "Charge: +q (flip to −q)"
                          else
                            "Charge: −q (flip to +q)"
                        ) ]
                    Html.button
                      [ prop.className "geo3d-btn"
                        prop.onClick (fun _ ->
                          setCfg
                            { cfg with
                                ShowReflection = not cfg.ShowReflection })
                        prop.text (
                          if cfg.ShowReflection then
                            "Hide mirror image"
                          else
                            "Show mirror image"
                        ) ] ] ] ] ]

  let paritySummary =
    let sameSign = vDot (bivectorNormal b) (bivectorNormal bRef) > 0.0

    Html.p
      [ prop.className "geo-verdict"
        prop.role "status"
        prop.children
          [ Html.span
              [ prop.className "geo-dot"
                prop.style [ style.backgroundColor (if sameSign then "#2f9e5b" else "#9333ea") ] ]
            Html.strong
              [ prop.text (
                  if sameSign then
                    "In the floor mirror (parallel to B), the bivector keeps its circulation (+n B n = +B) — where a naive arrow normal to the floor would flip."
                  else
                    "In the wall mirror (perpendicular to B), the bivector reverses its circulation (+n B n = −B) — where a naive arrow parallel to the wall would not."
                ) ]
            Html.span (
              sprintf " Invariants: |v·F| = %.1e · |F∧B| = %.1e · |q(v′⌋B′) − F′| = %.1e." orthoErr planarErr parityErr
            ) ] ]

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
        controls
        paritySummary ]

  let b12, b13, b23 = mvToBiv b
  let br12, br13, br23 = mvToBiv bRef
  let fx, fy, fz = mvToVec fMv
  let frx, fry, frz = mvToVec fRef

  let bladeTable =
    Exhibit.panel
      "The multivector blades and their bits"
      "Every vector and bivector above lives in Cl(4,1) with pinned IEEE 754 arithmetic. Compare B against its mirror image B′ = +n B n and F against F′ = q(v′ ⌋ B′)."
      [ Html.table
          [ prop.className "geo-bits"
            prop.children
              [ Html.thead
                  [ Html.tr
                      [ Html.th "Quantity"
                        Html.th "Blade"
                        Html.th "Value"
                        Html.th "IEEE 754 bits" ] ]
                Html.tbody
                  [ for (qName, blade, v) in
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
                        "F′ = q(v′⌋B′)", "e₃", frz ] ->
                      Html.tr
                        [ Html.td qName
                          Html.td [ Html.code blade ]
                          Html.td (v.ToString("G5"))
                          Html.td [ Html.code (bitsOf v) ] ] ] ] ] ]

  let opsPanel =
    streamPanel
      "Helical motion on the hash-chained op stream"
      "Click 'Run 12 helical steps' to append twelve consecutive same-axis GeometricOp.Screw operations onto the SHA-256 OpStream, then watch GeometricOps.compact collapse all twelve into one Screw — and stop cleanly if you Reflect or Tilt."
      session

  Exhibit.shell
    "magnetic-bivector"
    "The Magnetic Bivector"
    "In 3D geometric algebra, a magnetic field B is not an axial arrow with a right-hand-rule exception — it is a grade-2 bivector, an oriented plane of circulation. The Lorentz force is one left contraction (v ⌋ B), the particle's helical path is a conformal Motor, mirror parity needs no 'pseudovector' special case, and every motion rides a hash-chained GeometricAlgebraOps stream."
    [ stagePanel
      bladeTable
      opsPanel
      Exhibit.wireDrawer "The 3D figure, as the Drawing node the renderer drew" (CJson.encodeNode node) ]
    [ Exhibit.Claim.Verified
        "The magnetic field B, velocity v, Lorentz force F = q(v ⌋ B), mirror reflections (-n v n and +n B n), helical Motor interpolation, and Rotor camera all run in your browser from Fuaran.Compute.GeometricAlgebra."
      Exhibit.Claim.Verified
        "Every Screw, Rotate and Reflect action appends a parametric op to a SHA-256 OpStream via GeometricOps.streamWitness; Undo derives the exact inverse via GeometricOps.invert; Compact runs GeometricOps.compact live."
      Exhibit.Claim.Verified
        "The figure is a typed Fuaran Drawing node rendered with no WebGL and no external 3D library; its canonical bytes are in the wire drawer."
      Exhibit.Claim.Limit
        "Perspective screen projection, depth sorting, and arrowhead placement are ordinary page arithmetic that place SVG pixels; no algebraic claim rests on them."
      Exhibit.Claim.Limit
        "Uniform magnetic field and constant axial drift are shown analytically via Motor.ofScrew rather than by numerical ODE integration of spatially varying fields." ]

let page: ReactElement = MagneticBivectorView()
