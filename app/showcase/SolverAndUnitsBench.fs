module Fuaran.Showcase.SolverAndUnitsBench

// ============================================================================
//  The Solver & Units Bench — bracketed root finding, golden-section
//  minimisation, dimensional unit checking, and exact Decimal arithmetic,
//  running live in the browser against published `Fuaran.Compute.*` packages.
//
//  Every solver run calls `Fuaran.Compute.Solvers` (`Root.bisect`,
//  `Root.bracketedNewton`, `Minimise.goldenSection`) with an explicit
//  `StoppingRule`, recording the real evaluation trace so each narrowing
//  bracket renders on a pure `Fuaran.UI` `Drawing` node.
//
//  Every unit check, unit conversion, dimensional refusal, and exact Decimal
//  calculation runs live through `Fuaran.Compute.DataFrame.evalPipeline`,
//  `SchemaWalk.ofPipeline`, and `Fuaran.Core.Unit`.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.Compute
open Fuaran.Compute.Solvers
open Fuaran.UI
open Fuaran.UI.Types

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── pure Fuaran.UI helpers ──────────────────────────────────────────────────

let private uiButton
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

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCallout (id: string) (tone: ToneVariant) (heading: string option) (body: string) : Node<'msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = heading |> Option.map TextSource.Literal
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private uiBadge (id: string) (tone: ToneVariant) (label: string) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiFact (id: string) (label: string) (value: string) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  let esc (s: string) = s.Replace("|", "\\|")
  let hdrLine = "| " + String.concat " | " (headers |> List.map esc) + " |"

  let sepLine =
    "| " + String.concat " | " (headers |> List.map (fun _ -> "---")) + " |"

  let bodyLines =
    rows
    |> List.map (fun r -> "| " + String.concat " | " (r |> List.map esc) + " |")

  Fuaran.markdown id (String.concat "\n" (hdrLine :: sepLine :: bodyLines))

let private selectOpt (value: string) (label: string) : SelectOption =
  { Value = value
    Label = TextSource.Literal label }

// ─── solver bench model (Fuaran.Compute.Solvers) ─────────────────────────────

[<RequireQualifiedAccess>]
type SolverMethod =
  | Bisect
  | BracketedNewton
  | GoldenSection

[<RequireQualifiedAccess>]
type StoppingChoice =
  | AbsoluteStep
  | RelativeChange
  | BracketUlps

type PolySpec =
  { C4: float
    C3: float
    C2: float
    C1: float
    C0: float }

type PolyPreset =
  { Id: string
    Label: string
    Note: string
    Poly: PolySpec
    Lo: float
    Hi: float }

type SolverConfig =
  { Method: SolverMethod
    Poly: PolySpec
    Lo: float
    Hi: float
    TolExp: int
    Cap: int
    Stopping: StoppingChoice }

type BracketStep =
  { Iteration: int
    Lo: float
    Hi: float
    Probe: float
    ProbeValue: float
    Width: float
    Kind: string }

type SolverRun =
  { Config: SolverConfig
    Rule: StoppingRule
    Outcome: Result<Stopped<float>, SolverError<float, unit>>
    Steps: BracketStep list }

/// Pure Horner polynomial evaluation using only `+` and `×` so every evaluation
/// stays bit-pinned across hosts: `f(x) = c₄x⁴ + c₃x³ + c₂x² + c₁x + c₀`.
let evalPoly (p: PolySpec) (x: float) : float =
  (((p.C4 * x + p.C3) * x + p.C2) * x + p.C1) * x + p.C0

/// Exact analytic value and derivative `(f(x), f′(x))` for `Root.bracketedNewton`.
let evalPolyDeriv (p: PolySpec) (x: float) : float * float =
  let fx = evalPoly p x
  let dfx = ((4.0 * p.C4 * x + 3.0 * p.C3) * x + 2.0 * p.C2) * x + p.C1
  fx, dfx

/// Non-negative squared residual `g(x) = (f(x))²` minimised by `Minimise.goldenSection`.
/// Minimising `f(x)²` over the same bracket converges to the exact same root `x*` as
/// `Root.bisect` and `Root.bracketedNewton` (and still finds the closest point when
/// `f(x) = 0` has no real root in the bracket).
let evalSquaredResidual (p: PolySpec) (x: float) : float =
  let fx = evalPoly p x
  fx * fx

let polyCubicDefault: PolySpec =
  { C4 = 0.0
    C3 = 1.0
    C2 = 0.0
    C1 = -1.0
    C0 = -2.0 }

let polySqrtTwo: PolySpec =
  { C4 = 0.0
    C3 = 0.0
    C2 = 1.0
    C1 = 0.0
    C0 = -2.0 }

let polyGoldenRatio: PolySpec =
  { C4 = 0.0
    C3 = 0.0
    C2 = 1.0
    C1 = -1.0
    C0 = -1.0 }

let polySteepQuartic: PolySpec =
  { C4 = 1.0
    C3 = 0.0
    C2 = -3.0
    C1 = -1.0
    C0 = 1.0 }

let polyFlatInflection: PolySpec =
  { C4 = 0.0
    C3 = 1.0
    C2 = -3.0
    C1 = 3.0
    C0 = -1.125 }

let polyNoRealRoot: PolySpec =
  { C4 = 0.0
    C3 = 0.0
    C2 = 1.0
    C1 = 0.0
    C0 = 1.0 }

let polyPresets: PolyPreset list =
  [ { Id = "cubic"
      Label = "x³ − x − 2"
      Note = "Classic cubic with unique real root x* ≈ 1.5213797"
      Poly = polyCubicDefault
      Lo = 1.0
      Hi = 2.0 }
    { Id = "sqrt2"
      Label = "x² − 2 (√2)"
      Note = "Quadratic root at √2 ≈ 1.4142136"
      Poly = polySqrtTwo
      Lo = 1.0
      Hi = 2.0 }
    { Id = "phi"
      Label = "x² − x − 1 (φ)"
      Note = "Golden ratio root φ ≈ 1.6180340"
      Poly = polyGoldenRatio
      Lo = 1.0
      Hi = 2.0 }
    { Id = "quartic"
      Label = "x⁴ − 3x² − x + 1"
      Note = "Steep quartic with root x* ≈ 1.8019377"
      Poly = polySteepQuartic
      Lo = 1.0
      Hi = 2.5 }
    { Id = "flat"
      Label = "(x−1)³ − 0.125"
      Note = "Flat derivative near x = 1; exact root at x* = 1.5"
      Poly = polyFlatInflection
      Lo = 1.0
      Hi = 2.0 }
    { Id = "noroot"
      Label = "x² + 1 (no real root)"
      Note = "Strictly positive: root finders refuse BracketInvalid; Golden-section finds min residual at x* = 0"
      Poly = polyNoRealRoot
      Lo = -2.0
      Hi = 2.0 } ]

let private formatCoeff (v: float) : string =
  let av = abs v
  let rounded = Math.Round av

  if abs (av - rounded) < 1e-9 then
    sprintf "%.0f" rounded
  else
    sprintf "%.4g" av

let private formatTerms (terms: (float * string) list) : string =
  let nonZero = terms |> List.filter (fun (c, _) -> abs c > 1e-12)

  match nonZero with
  | [] -> "0"
  | _ ->
    nonZero
    |> List.mapi (fun i (c, varStr) ->
      let neg = c < 0.0
      let av = abs c

      let mag =
        if varStr = "" then formatCoeff av
        elif abs (av - 1.0) < 1e-9 then varStr
        else formatCoeff av + varStr

      if i = 0 then
        (if neg then "−" + mag else mag)
      else
        (if neg then " − " + mag else " + " + mag))
    |> String.concat ""

let formatPoly (p: PolySpec) : string =
  formatTerms [ p.C4, "x⁴"; p.C3, "x³"; p.C2, "x²"; p.C1, "x"; p.C0, "" ]

let formatPolyDeriv (p: PolySpec) : string =
  formatTerms [ 4.0 * p.C4, "x³"; 3.0 * p.C3, "x²"; 2.0 * p.C2, "x"; p.C1, "" ]

let formatObjective (m: SolverMethod) (p: PolySpec) : string =
  match m with
  | SolverMethod.GoldenSection -> sprintf "g(x) = (%s)²" (formatPoly p)
  | SolverMethod.Bisect
  | SolverMethod.BracketedNewton -> sprintf "f(x) = %s" (formatPoly p)

let objectiveFn (m: SolverMethod) (p: PolySpec) (x: float) : float =
  match m with
  | SolverMethod.GoldenSection -> evalSquaredResidual p x
  | SolverMethod.Bisect
  | SolverMethod.BracketedNewton -> evalPoly p x

let defaultConfig: SolverConfig =
  { Method = SolverMethod.Bisect
    Poly = polyCubicDefault
    Lo = 1.0
    Hi = 2.0
    TolExp = 6
    Cap = 50
    Stopping = StoppingChoice.AbsoluteStep }

let newtonConfig: SolverConfig =
  { Method = SolverMethod.BracketedNewton
    Poly = polyCubicDefault
    Lo = 1.0
    Hi = 2.0
    TolExp = 10
    Cap = 30
    Stopping = StoppingChoice.AbsoluteStep }

let goldenConfig: SolverConfig =
  { Method = SolverMethod.GoldenSection
    Poly = polyCubicDefault
    Lo = 1.0
    Hi = 2.0
    TolExp = 6
    Cap = 60
    Stopping = StoppingChoice.AbsoluteStep }

let ulpBracketConfig: SolverConfig =
  { Method = SolverMethod.Bisect
    Poly = polyCubicDefault
    Lo = 1.0
    Hi = 2.0
    TolExp = 4
    Cap = 60
    Stopping = StoppingChoice.BracketUlps }

let notConvergedConfig: SolverConfig =
  { Method = SolverMethod.Bisect
    Poly = polyCubicDefault
    Lo = 1.0
    Hi = 2.0
    TolExp = 10
    Cap = 4
    Stopping = StoppingChoice.AbsoluteStep }

let bracketInvalidConfig: SolverConfig =
  { Method = SolverMethod.Bisect
    Poly = polyCubicDefault
    Lo = 0.0
    Hi = 1.0
    TolExp = 6
    Cap = 40
    Stopping = StoppingChoice.AbsoluteStep }

let private pow10Neg (n: int) : float =
  let clamped = max 0 (min 15 n)

  let rec go acc k =
    if k <= 0 then acc else go (acc * 0.1) (k - 1)

  go 1.0 clamped

let buildRule (cfg: SolverConfig) : StoppingRule =
  let test =
    match cfg.Stopping with
    | StoppingChoice.AbsoluteStep -> StoppingTest.AbsoluteStep(pow10Neg cfg.TolExp)
    | StoppingChoice.RelativeChange -> StoppingTest.RelativeChange(pow10Neg cfg.TolExp, 0.1)
    | StoppingChoice.BracketUlps -> StoppingTest.BracketUlps(float (max 1 cfg.TolExp))

  StoppingRule.create cfg.Cap test

let private foldBisectTrace (lo0: float) (hi0: float) (evals: (float * float) list) : BracketStep list =
  match evals with
  | (_, flo0) :: _ :: probes ->
    let lowNeg = flo0 < 0.0

    let _, _, revSteps =
      probes
      |> List.mapi (fun i p -> i + 1, p)
      |> List.fold
        (fun (curLo, curHi, acc) (k, (mid, fm)) ->
          let nextLo, nextHi = if (fm < 0.0) = lowNeg then mid, curHi else curLo, mid

          let step =
            { Iteration = k
              Lo = nextLo
              Hi = nextHi
              Probe = mid
              ProbeValue = fm
              Width = nextHi - nextLo
              Kind = "Bisect" }

          nextLo, nextHi, step :: acc)
        (lo0, hi0, [])

    List.rev revSteps
  | _ -> []

let private foldNewtonTrace (lo0: float) (hi0: float) (evals: (float * float * float) list) : BracketStep list =
  match evals with
  | (_, flo0, _) :: _ :: (x0, f0, df0) :: probes ->
    let lowNeg = flo0 < 0.0
    let initLo, initHi = if (f0 < 0.0) = lowNeg then x0, hi0 else lo0, x0

    let _, _, _, _, _, revSteps =
      probes
      |> List.mapi (fun i p -> i + 1, p)
      |> List.fold
        (fun (curLo, curHi, px, pfx, pdfx, acc) (k, (xn, fn, dfn)) ->
          let mid = curLo + 0.5 * (curHi - curLo)
          let newtonProposal = px - pfx / pdfx

          let kind =
            if abs (xn - mid) <= 1e-14 && abs (xn - newtonProposal) > 1e-12 then
              "Bisect safeguard"
            else
              "Newton"

          let nextLo, nextHi = if (fn < 0.0) = lowNeg then xn, curHi else curLo, xn

          let step =
            { Iteration = k
              Lo = nextLo
              Hi = nextHi
              Probe = xn
              ProbeValue = fn
              Width = nextHi - nextLo
              Kind = kind }

          nextLo, nextHi, xn, fn, dfn, step :: acc)
        (initLo, initHi, x0, f0, df0, [])

    List.rev revSteps
  | _ -> []

let private foldGoldenTrace (lo0: float) (hi0: float) (evals: (float * float) list) : BracketStep list =
  match evals with
  | (c0, fc0) :: (d0, fd0) :: probes ->
    let _, _, _, _, _, _, revSteps =
      probes
      |> List.mapi (fun i p -> i + 1, p)
      |> List.fold
        (fun (a, b, c, fc, d, fd, acc) (k, (pt, fpt)) ->
          if fc < fd then
            let b' = d
            let d' = c
            let fd' = fc
            let c' = pt
            let fc' = fpt
            let bestX, bestF = if fd' < fc' then d', fd' else c', fc'

            let step =
              { Iteration = k
                Lo = a
                Hi = b'
                Probe = bestX
                ProbeValue = bestF
                Width = b' - a
                Kind = "Golden (left)" }

            a, b', c', fc', d', fd', step :: acc
          else
            let a' = c
            let c' = d
            let fc' = fd
            let d' = pt
            let fd' = fpt
            let bestX, bestF = if fd' < fc' then d', fd' else c', fc'

            let step =
              { Iteration = k
                Lo = a'
                Hi = b
                Probe = bestX
                ProbeValue = bestF
                Width = b - a'
                Kind = "Golden (right)" }

            a', b, c', fc', d', fd', step :: acc)
        (lo0, hi0, c0, fc0, d0, fd0, [])

    List.rev revSteps
  | _ -> []

/// Execute the configured solver directly against `Fuaran.Compute.Solvers` and
/// fold its actual evaluation points into narrowing bracket steps.
let runSolver (cfg: SolverConfig) : SolverRun =
  let rule = buildRule cfg

  let outcome, steps =
    match cfg.Method with
    | SolverMethod.Bisect ->
      let mutable trace: (float * float) list = []

      let f x =
        let fx = evalPoly cfg.Poly x
        trace <- (x, fx) :: trace
        fx

      let res: Result<Stopped<float>, SolverError<float, unit>> =
        Root.bisect rule f cfg.Lo cfg.Hi

      res, foldBisectTrace cfg.Lo cfg.Hi (List.rev trace)
    | SolverMethod.BracketedNewton ->
      let mutable trace: (float * float * float) list = []

      let fdf x =
        let fx, dfx = evalPolyDeriv cfg.Poly x
        trace <- (x, fx, dfx) :: trace
        fx, dfx

      let x0 = cfg.Lo + 0.5 * (cfg.Hi - cfg.Lo)

      let res: Result<Stopped<float>, SolverError<float, unit>> =
        Root.bracketedNewton rule 1.0 fdf cfg.Lo cfg.Hi x0

      res, foldNewtonTrace cfg.Lo cfg.Hi (List.rev trace)
    | SolverMethod.GoldenSection ->
      let mutable trace: (float * float) list = []

      let f x =
        let fx = evalSquaredResidual cfg.Poly x
        trace <- (x, fx) :: trace
        fx

      let res: Result<Stopped<float>, SolverError<float, unit>> =
        Minimise.goldenSection rule f cfg.Lo cfg.Hi

      res, foldGoldenTrace cfg.Lo cfg.Hi (List.rev trace)

  { Config = cfg
    Rule = rule
    Outcome = outcome
    Steps = steps }

let formatArm (arm: StoppingArm) : string =
  match arm with
  | StoppingArm.AbsoluteStep -> "AbsoluteStep"
  | StoppingArm.RelativeChange -> "RelativeChange"
  | StoppingArm.Bracket -> "Bracket"
  | StoppingArm.ExactZero -> "ExactZero"
  | StoppingArm.Cap -> "Cap"

let formatMethod (m: SolverMethod) : string =
  match m with
  | SolverMethod.Bisect -> "Root.bisect"
  | SolverMethod.BracketedNewton -> "Root.bracketedNewton"
  | SolverMethod.GoldenSection -> "Minimise.goldenSection"

let formatStoppingTest (t: StoppingTest) : string =
  match t with
  | StoppingTest.AbsoluteStep tol -> sprintf "AbsoluteStep(%.0e)" tol
  | StoppingTest.RelativeChange(tol, fl) -> sprintf "RelativeChange(%.0e, floor=%.1f)" tol fl
  | StoppingTest.BracketUlps ulps -> sprintf "BracketUlps(%.0f)" ulps
  | StoppingTest.ExactZero -> "ExactZero"

let formatSolverError (e: SolverError<float, unit>) : string * string =
  match e with
  | SolverError.RuleInvalid -> "RuleInvalid", "Cap must be at least 1 and tolerance finite and non-negative."
  | SolverError.BracketInvalid ->
    "BracketInvalid",
    "Bracket ends must be ordered (lo < hi), finite, and (for root finding) carry opposite signs at lo and hi."
  | SolverError.NotFinite x -> "NotFinite", sprintf "Objective returned a non-finite value at x = %.6f." x
  | SolverError.NotConverged last ->
    "NotConverged",
    sprintf
      "Iteration cap reached (%d steps, Arm = %s). Last estimate x = %.8f with f(x) = %.4e."
      last.Iterations
      (formatArm last.Arm)
      last.State
      last.Value
  | SolverError.StepRefused() -> "StepRefused", "Caller step refused."
  | SolverError.HalvingExhausted(k, _) -> "HalvingExhausted", sprintf "Damping halving exhausted at iteration %d." k

// ─── pure Fuaran.UI 2D Drawing plot of curve + narrowing brackets ────────────

let private round2 (x: float) : float = Math.Round(x * 100.0) / 100.0

let private drawStyle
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

let private drawLabel (x: float) (y: float) (text: string) (colour: string) (size: float) (anchor: TextAnchor) : Shape =
  Shape.Label(
    round2 x,
    round2 y,
    TextSource.Literal text,
    { drawStyle (Some colour) None None None with
        FontSize = Some size
        TextAnchor = Some anchor }
  )

/// Build a pure `Fuaran.UI` `Drawing` node visualising the objective curve and
/// every narrowing bracket iteration up to `focusStep` (or all steps when `None`).
let solverFigure (run: SolverRun) (focusStep: int option) : Node<obj> =
  let vbW, vbH = 100.0, 56.0
  let padL, padR, padT, padB = 11.0, 5.0, 6.0, 10.0
  let plotW = vbW - padL - padR
  let plotH = vbH - padT - padB

  let rawMinX = min run.Config.Lo run.Config.Hi
  let rawMaxX = max run.Config.Lo run.Config.Hi
  let span = max 0.8 (rawMaxX - rawMinX)
  let xMin = rawMinX - 0.18 * span
  let xMax = rawMaxX + 0.18 * span

  let fn = objectiveFn run.Config.Method run.Config.Poly
  let sampleCount = 72

  let samples =
    [ for i in 0..sampleCount ->
        let x = xMin + (xMax - xMin) * float i / float sampleCount
        x, fn x ]

  let ys = samples |> List.map snd

  let rawMinY =
    min
      (List.min ys)
      (if run.Config.Method = SolverMethod.GoldenSection then
         0.0
       else
         -0.5)

  let rawMaxY = max (List.max ys) 0.5
  let ySpan = max 0.5 (rawMaxY - rawMinY)
  let yMin = rawMinY - 0.1 * ySpan
  let yMax = rawMaxY + 0.1 * ySpan

  let toSvgX x =
    padL + (x - xMin) / (xMax - xMin) * plotW

  let toSvgY y =
    padT + (yMax - y) / (yMax - yMin) * plotH

  let clampX sx = max padL (min (padL + plotW) sx)
  let clampY sy = max padT (min (padT + plotH) sy)

  let visibleSteps =
    match focusStep with
    | Some k -> run.Steps |> List.filter (fun s -> s.Iteration <= k)
    | None -> run.Steps

  let activeStep = visibleSteps |> List.tryLast

  // Plot frame & zero reference line
  let frameShapes: Shape list =
    [ yield
        Shape.Rectangle(
          padL,
          padT,
          plotW,
          plotH,
          Some 1.0,
          drawStyle (Some "var(--fuaran-tone-subdued-bg)") (Some "var(--fuaran-surface-rule)") (Some 0.3) None
        )
      if yMin <= 0.0 && yMax >= 0.0 then
        let y0 = toSvgY 0.0

        yield
          Shape.Line(
            padL,
            round2 y0,
            padL + plotW,
            round2 y0,
            drawStyle None (Some "var(--fuaran-chart-neutral)") (Some 0.35) (Some 0.85)
          )

        yield drawLabel (padL - 1.2) (y0 + 0.9) "0" "var(--fuaran-surface-muted-ink)" 2.5 TextAnchor.End
      yield
        drawLabel (padL - 1.2) (padT + 2.2) (sprintf "%.1f" yMax) "var(--fuaran-surface-muted-ink)" 2.3 TextAnchor.End
      yield
        drawLabel (padL - 1.2) (padT + plotH) (sprintf "%.1f" yMin) "var(--fuaran-surface-muted-ink)" 2.3 TextAnchor.End
      yield drawLabel padL (vbH - 3.2) (sprintf "%.2f" xMin) "var(--fuaran-surface-muted-ink)" 2.4 TextAnchor.Start
      yield
        drawLabel (padL + plotW) (vbH - 3.2) (sprintf "%.2f" xMax) "var(--fuaran-surface-muted-ink)" 2.4 TextAnchor.End
      yield
        drawLabel
          (padL + plotW * 0.5)
          (vbH - 3.2)
          ("x · " + formatObjective run.Config.Method run.Config.Poly)
          "var(--fuaran-surface-secondary-ink)"
          2.5
          TextAnchor.Middle ]

  // Initial bracket band
  let initialBracketShapes: Shape list =
    if run.Config.Lo < run.Config.Hi then
      let sxLo = clampX (toSvgX run.Config.Lo)
      let sxHi = clampX (toSvgX run.Config.Hi)
      let bandW = max 0.4 (sxHi - sxLo)

      let fill, stroke =
        match run.Outcome with
        | Error SolverError.BracketInvalid -> "var(--fuaran-tone-critical-bg)", "var(--fuaran-tone-critical-border)"
        | _ -> "var(--fuaran-tone-info-bg)", "var(--fuaran-tone-info-border)"

      [ Shape.Rectangle(
          round2 sxLo,
          padT + 0.4,
          round2 bandW,
          plotH - 0.8,
          None,
          drawStyle (Some fill) (Some stroke) (Some 0.28) (Some 0.32)
        ) ]
    else
      []

  // Narrowing bracket bands for each recorded iteration (drawn oldest -> newest)
  let bracketBands: Shape list =
    let shownCount = max 1 visibleSteps.Length

    visibleSteps
    |> List.mapi (fun idx step ->
      let sxLo = clampX (toSvgX step.Lo)
      let sxHi = clampX (toSvgX step.Hi)
      let bandW = max 0.35 (sxHi - sxLo)
      let isLast = idx = visibleSteps.Length - 1
      let frac = float (idx + 1) / float shownCount
      let fill = "var(--fuaran-chart-series-1)"
      let opacity = if isLast then 0.28 else 0.08 + 0.10 * frac
      let stroke = if isLast then Some "var(--fuaran-chart-series-1)" else None

      Shape.Rectangle(
        round2 sxLo,
        padT + 0.5,
        round2 bandW,
        plotH - 1.0,
        None,
        drawStyle (Some fill) stroke (if isLast then Some 0.4 else None) (Some(round2 opacity))
      ))

  // Active bracket vertical boundaries & probe marker
  let activeMarkers: Shape list =
    match activeStep with
    | Some step ->
      let sxLo = clampX (toSvgX step.Lo)
      let sxHi = clampX (toSvgX step.Hi)
      let sxP = clampX (toSvgX step.Probe)
      let syP = clampY (toSvgY step.ProbeValue)

      [ Shape.Line(
          round2 sxLo,
          padT,
          round2 sxLo,
          padT + plotH,
          drawStyle None (Some "var(--fuaran-chart-series-1)") (Some 0.4) (Some 0.85)
        )
        Shape.Line(
          round2 sxHi,
          padT,
          round2 sxHi,
          padT + plotH,
          drawStyle None (Some "var(--fuaran-chart-series-1)") (Some 0.4) (Some 0.85)
        )
        Shape.Line(
          round2 sxP,
          padT,
          round2 sxP,
          padT + plotH,
          drawStyle None (Some "var(--fuaran-chart-series-7)") (Some 0.35) (Some 0.7)
        )
        Shape.Circle(
          round2 sxP,
          round2 syP,
          1.25,
          drawStyle (Some "var(--fuaran-chart-series-7)") (Some "var(--fuaran-surface-bg)") (Some 0.35) None
        ) ]
    | None -> []

  // Curve polyline
  let curveShape: Shape =
    let pts: DrawPoint list =
      samples
      |> List.map (fun (x, y) ->
        { X = round2 (clampX (toSvgX x))
          Y = round2 (clampY (toSvgY y)) })

    Shape.Polyline(pts, drawStyle (Some "none") (Some "var(--fuaran-surface-ink)") (Some 0.65) None)

  // Outcome marker (converged root/min, cap stop, or bracket endpoints)
  let outcomeMarkers: Shape list =
    match run.Outcome with
    | Ok stopped ->
      let sx = clampX (toSvgX stopped.State)
      let sy = clampY (toSvgY stopped.Value)

      [ Shape.Circle(
          round2 sx,
          round2 sy,
          1.85,
          drawStyle (Some "var(--fuaran-chart-positive)") (Some "var(--fuaran-surface-bg)") (Some 0.45) None
        )
        drawLabel
          (min (padL + plotW - 1.0) (sx + 2.4))
          (max (padT + 3.6) (sy - 2.0))
          (sprintf "x* = %.5f (%s)" stopped.State (formatArm stopped.Arm))
          "var(--fuaran-tone-success-fg)"
          2.6
          (if sx > padL + plotW * 0.62 then
             TextAnchor.End
           else
             TextAnchor.Start) ]
    | Error(SolverError.NotConverged last) ->
      let sx = clampX (toSvgX last.State)
      let sy = clampY (toSvgY last.Value)

      [ Shape.Circle(
          round2 sx,
          round2 sy,
          1.85,
          drawStyle (Some "var(--fuaran-tone-warning-solid-bg)") (Some "var(--fuaran-surface-bg)") (Some 0.45) None
        )
        drawLabel
          (min (padL + plotW - 1.0) (sx + 2.4))
          (max (padT + 3.6) (sy - 2.0))
          (sprintf "Cap (%d): x = %.5f" last.Iterations last.State)
          "var(--fuaran-tone-warning-fg)"
          2.6
          (if sx > padL + plotW * 0.62 then
             TextAnchor.End
           else
             TextAnchor.Start) ]
    | Error SolverError.BracketInvalid ->
      let loPt = clampX (toSvgX run.Config.Lo), clampY (toSvgY (fn run.Config.Lo))
      let hiPt = clampX (toSvgX run.Config.Hi), clampY (toSvgY (fn run.Config.Hi))

      [ Shape.Circle(
          round2 (fst loPt),
          round2 (snd loPt),
          1.6,
          drawStyle (Some "var(--fuaran-chart-negative)") (Some "var(--fuaran-surface-bg)") (Some 0.4) None
        )
        Shape.Circle(
          round2 (fst hiPt),
          round2 (snd hiPt),
          1.6,
          drawStyle (Some "var(--fuaran-chart-negative)") (Some "var(--fuaran-surface-bg)") (Some 0.4) None
        )
        drawLabel
          (padL + plotW * 0.5)
          (padT + 4.5)
          "BracketInvalid — refusal before iteration 1"
          "var(--fuaran-tone-critical-fg)"
          2.8
          TextAnchor.Middle ]
    | Error err ->
      let name, _ = formatSolverError err
      [ drawLabel (padL + plotW * 0.5) (padT + 4.5) name "var(--fuaran-tone-critical-fg)" 2.8 TextAnchor.Middle ]

  let desc =
    match run.Outcome with
    | Ok s ->
      sprintf
        "%s converged to x = %.6f in %d iterations via %s."
        (formatMethod run.Config.Method)
        s.State
        s.Iterations
        (formatArm s.Arm)
    | Error err ->
      let name, _ = formatSolverError err
      sprintf "%s refused with %s." (formatMethod run.Config.Method) name

  Fuaran.drawingSpec
    "solver-bench-figure"
    { Defaults.drawing with
        ViewBox =
          { MinX = 0.0
            MinY = 0.0
            Width = vbW
            Height = vbH }
        Shapes =
          frameShapes
          @ initialBracketShapes
          @ bracketBands
          @ [ curveShape ]
          @ activeMarkers
          @ outcomeMarkers
        Title = Some(TextSource.Literal(sprintf "%s narrowing brackets" (formatMethod run.Config.Method)))
        Description = Some(TextSource.Literal desc) }

// ─── dimensional unit checking (Fuaran.Core.Unit + Fuaran.Compute.DataFrame) ─

let private mustUnit (text: string) : UnitOfMeasure =
  match Unit.parse text with
  | Ok u -> u
  | Error _ -> Unit.dimensionless

let unitM: UnitOfMeasure = mustUnit "m"
let unitKm: UnitOfMeasure = mustUnit "km"
let unitS: UnitOfMeasure = mustUnit "s"
let unitMs: UnitOfMeasure = mustUnit "m/s"
let unitKmh: UnitOfMeasure = mustUnit "km/h"
let unitKg: UnitOfMeasure = mustUnit "kg"
let unitK: UnitOfMeasure = mustUnit "K"
let unitFt: UnitOfMeasure = mustUnit "[ft_i]"

/// Typed telemetry table with SI `UnitOfMeasure` metadata on every physical field.
let telemetryTable: Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "leg" StringType
        Field.create "distance" FloatType |> Field.withUnit unitM
        Field.create "duration" FloatType |> Field.withUnit unitS
        Field.create "cruise_speed" FloatType |> Field.withUnit unitKmh
        Field.create "payload" FloatType |> Field.withUnit unitKg
        Field.create "temp_k" FloatType |> Field.withUnit unitK ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "leg" [ "Launch"; "Cruise"; "Approach" ]
        col Fuaran.Core.Column.ofFloats "distance" [ 1250.0; 18400.0; 3600.0 ]
        col Fuaran.Core.Column.ofFloats "duration" [ 25.0; 230.0; 90.0 ]
        col Fuaran.Core.Column.ofFloats "cruise_speed" [ 180.0; 288.0; 144.0 ]
        col Fuaran.Core.Column.ofFloats "payload" [ 420.0; 420.0; 420.0 ]
        col Fuaran.Core.Column.ofFloats "temp_k" [ 293.15; 255.0; 288.15 ] ] }

[<RequireQualifiedAccess>]
type UnitScenarioId =
  | ValidConversionAndRate
  | SameDimensionUnconverted
  | IncompatibleAdd
  | IncompatibleConvert

type UnitRun =
  { Scenario: UnitScenarioId
    Title: string
    Pipeline: Transform list
    StaticSchema: SchemaKnowledge
    Outcome: Result<Table, EvalError>
    WireJson: string }

let unitPipeline (scenario: UnitScenarioId) : string * Transform list =
  match scenario with
  | UnitScenarioId.ValidConversionAndRate ->
    "Valid conversion (m → km, km/h → m/s) & derived rate (m/s)",
    [ Derive("distance_km", ColExpr.Convert(Col "distance", unitKm))
      Derive("speed_ms", Binary(BinOp.Div, Col "distance", Col "duration"))
      Derive("cruise_ms", ColExpr.Convert(Col "cruise_speed", unitMs))
      Derive("delta_speed", Binary(BinOp.Sub, Col "cruise_ms", Col "speed_ms"))
      Project
        [ "leg", "leg"
          "distance_km", "distance_km"
          "speed_ms", "speed_ms"
          "cruise_ms", "cruise_ms"
          "delta_speed", "delta_speed" ] ]
  | UnitScenarioId.SameDimensionUnconverted ->
    "Refused: adding m + km without explicit Convert",
    [ Derive("distance_km", ColExpr.Convert(Col "distance", unitKm))
      Derive("unconverted_sum", Binary(BinOp.Add, Col "distance", Col "distance_km")) ]
  | UnitScenarioId.IncompatibleAdd ->
    "Refused: adding incompatible dimensions (m + s)",
    [ Derive("impossible_sum", Binary(BinOp.Add, Col "distance", Col "duration")) ]
  | UnitScenarioId.IncompatibleConvert ->
    "Refused: converting incompatible dimensions (kg → m)",
    [ Derive("impossible_convert", ColExpr.Convert(Col "payload", unitM)) ]

let runUnitScenario (scenario: UnitScenarioId) : UnitRun =
  let title, pipeline = unitPipeline scenario
  let staticSchema = SchemaWalk.ofPipeline telemetryTable.Schema pipeline
  let outcome = DataFrame.evalPipeline pipeline telemetryTable
  let wireJson = DataFrameCodec.encodePipeline pipeline

  { Scenario = scenario
    Title = title
    Pipeline = pipeline
    StaticSchema = staticSchema
    Outcome = outcome
    WireJson = wireJson }

let formatEvalError (err: EvalError) : string =
  match err with
  | EvalError.UnitMismatch(step, _, left, right) ->
    sprintf "UnitMismatch at %s: cannot combine or convert `%s` with `%s`." step left right
  | EvalError.TypeError detail -> sprintf "TypeError: %s" detail
  | other -> sprintf "%s: %A" (EvalError.kind other) other

/// Exact rational conversion factors from `Unit.conversionFactor` plus the affine
/// temperature parse refusal (`Unit.parse "Cel"` -> `NonRatioUnit`).
let unitAlgebraProbes () : (string * string * string * string) list =
  let checkPair (srcTxt: string) (dstTxt: string) =
    match Unit.parse srcTxt, Unit.parse dstTxt with
    | Ok s, Ok t ->
      match Unit.conversionFactor s t with
      | Ok ratio -> Unit.render s, Unit.render t, ratio.ToString(), "Compatible (exact rational)"
      | Error(UnitConversionRefusal.Incompatible(a, b)) ->
        Unit.render a, Unit.render b, "Refused", sprintf "Incompatible(%s, %s)" (Unit.render a) (Unit.render b)
    | Error r, _ -> srcTxt, dstTxt, "Parse refused", sprintf "%A" r
    | _, Error r -> srcTxt, dstTxt, "Parse refused", sprintf "%A" r

  [ checkPair "m" "km"
    checkPair "km/h" "m/s"
    checkPair "m" "[ft_i]"
    checkPair "m" "s"
    checkPair "Cel" "K" ]

// ─── exact Decimal vs IEEE-754 float (Fuaran.Compute.DataFrame) ──────────────

type DecimalReport =
  { RoundingMode: RoundingMode
    Scale: int
    ExactSum: string
    FloatSum: string
    FloatDrift: string
    ExactTenTimes: string
    FloatTenTimes: string
    ExactQuotient: string
    FloatQuotient: string
    Tie25: string
    Tie35: string
    RawDivRefusal: string
    MixedTypeRefusal: string
    PipelineWire: string }

let private cellStringAt (table: Table) (colName: string) (rowIdx: int) : string =
  match Fuaran.Core.Table.tryColumn colName table with
  | Some col -> DataFrame.cellString (Fuaran.Core.Column.cell rowIdx col)
  | None -> "—"

let private decimalInputTable: Table =
  let decCol name vals =
    Fuaran.Core.Column.ofDecimals name (Vector.ofList vals) AllValid

  { Schema =
      [ Field.create "a" DecimalType
        Field.create "b" DecimalType
        Field.create "num" DecimalType
        Field.create "den" DecimalType
        Field.create "tie25" DecimalType
        Field.create "tie35" DecimalType ]
    Columns =
      [ decCol "a" [ "0.1" ]
        decCol "b" [ "0.2" ]
        decCol "num" [ "10" ]
        decCol "den" [ "3" ]
        decCol "tie25" [ "2.5" ]
        decCol "tie35" [ "3.5" ] ] }

let private floatInputTable: Table =
  let fltCol name vals =
    Fuaran.Core.Column.ofFloats name (Vector.ofList vals) AllValid

  { Schema =
      [ Field.create "a" FloatType
        Field.create "b" FloatType
        Field.create "num" FloatType
        Field.create "den" FloatType ]
    Columns =
      [ fltCol "a" [ 0.1 ]
        fltCol "b" [ 0.2 ]
        fltCol "num" [ 10.0 ]
        fltCol "den" [ 3.0 ] ] }

let runDecimalBench (mode: RoundingMode) (scale: int) : DecimalReport =
  let clampedScale = max 0 (min 8 scale)

  let rounding: Rounding =
    { Scale = Slot.Lit clampedScale
      Mode = mode }

  let tieRounding: Rounding = { Scale = Slot.Lit 0; Mode = mode }

  let decPipeline: Transform list =
    [ Derive("sum_ab", Binary(BinOp.Add, Col "a", Col "b"))
      Derive("ten_times", Binary(BinOp.Mul, Col "sum_ab", Lit(Cell.Int 10)))
      Derive("quotient", ColExpr.Quotient(Col "num", Col "den", rounding))
      Derive("tie25_r", ColExpr.Rounded(Col "tie25", tieRounding))
      Derive("tie35_r", ColExpr.Rounded(Col "tie35", tieRounding)) ]

  let fltPipeline: Transform list =
    [ Derive("sum_ab", Binary(BinOp.Add, Col "a", Col "b"))
      Derive("ten_times", Binary(BinOp.Mul, Col "sum_ab", Lit(Cell.Float 10.0)))
      Derive("quotient", Binary(BinOp.Div, Col "num", Col "den"))
      Derive("drift", Binary(BinOp.Sub, Col "sum_ab", Lit(Cell.Float 0.3))) ]

  let exactSum, exactTen, exactQuot, tie25, tie35 =
    match DataFrame.evalPipeline decPipeline decimalInputTable with
    | Ok tbl ->
      cellStringAt tbl "sum_ab" 0,
      cellStringAt tbl "ten_times" 0,
      cellStringAt tbl "quotient" 0,
      cellStringAt tbl "tie25_r" 0,
      cellStringAt tbl "tie35_r" 0
    | Error e ->
      let msg = formatEvalError e
      msg, msg, msg, msg, msg

  let floatSum, floatTen, floatQuot, floatDrift =
    match DataFrame.evalPipeline fltPipeline floatInputTable with
    | Ok tbl ->
      cellStringAt tbl "sum_ab" 0,
      cellStringAt tbl "ten_times" 0,
      cellStringAt tbl "quotient" 0,
      cellStringAt tbl "drift" 0
    | Error e ->
      let msg = formatEvalError e
      msg, msg, msg, msg

  let rawDivRefusal =
    match DataFrame.evalPipeline [ Derive("bad_div", Binary(BinOp.Div, Col "num", Col "den")) ] decimalInputTable with
    | Error e -> formatEvalError e
    | Ok _ -> "unexpectedly succeeded"

  let mixedTypeRefusal =
    match
      DataFrame.evalPipeline [ Derive("bad_mix", Binary(BinOp.Add, Col "a", Lit(Cell.Float 0.2))) ] decimalInputTable
    with
    | Error e -> formatEvalError e
    | Ok _ -> "unexpectedly succeeded"

  { RoundingMode = mode
    Scale = clampedScale
    ExactSum = exactSum
    FloatSum = floatSum
    FloatDrift = floatDrift
    ExactTenTimes = exactTen
    FloatTenTimes = floatTen
    ExactQuotient = exactQuot
    FloatQuotient = floatQuot
    Tie25 = tie25
    Tie35 = tie35
    RawDivRefusal = rawDivRefusal
    MixedTypeRefusal = mixedTypeRefusal
    PipelineWire = DataFrameCodec.encodePipeline decPipeline }

let formatRoundingMode (m: RoundingMode) : string =
  match m with
  | RoundingMode.HalfEven -> "HalfEven"
  | RoundingMode.HalfUp -> "HalfUp"
  | RoundingMode.HalfDown -> "HalfDown"
  | RoundingMode.Up -> "Up"
  | RoundingMode.Down -> "Down"
  | RoundingMode.Ceiling -> "Ceiling"
  | RoundingMode.Floor -> "Floor"

// ─── pure Fuaran.UI interactive bench ────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | ApplyPreset of SolverConfig
  | SelectPolyPreset of PolyPreset
  | SetCoeff of int * float
  | SetMethod of SolverMethod
  | SetStopping of StoppingChoice
  | SetLo of float
  | SetHi of float
  | SetTolExp of int
  | SetCap of int
  | StepPrev
  | StepNext
  | StepAll
  | SelectUnitScenario of UnitScenarioId
  | SelectRoundingMode of RoundingMode
  | SelectDecimalScale of int

let private methodKey (m: SolverMethod) : string =
  match m with
  | SolverMethod.Bisect -> "bisect"
  | SolverMethod.BracketedNewton -> "newton"
  | SolverMethod.GoldenSection -> "golden"

let private methodOfKey (s: string) : SolverMethod =
  match s with
  | "newton" -> SolverMethod.BracketedNewton
  | "golden" -> SolverMethod.GoldenSection
  | _ -> SolverMethod.Bisect

let private stoppingKey (s: StoppingChoice) : string =
  match s with
  | StoppingChoice.AbsoluteStep -> "abs"
  | StoppingChoice.RelativeChange -> "rel"
  | StoppingChoice.BracketUlps -> "ulps"

let private stoppingOfKey (s: string) : StoppingChoice =
  match s with
  | "rel" -> StoppingChoice.RelativeChange
  | "ulps" -> StoppingChoice.BracketUlps
  | _ -> StoppingChoice.AbsoluteStep

let private renderTableRows (tbl: Table) : string list * string list list =
  let headers =
    tbl.Schema
    |> List.map (fun f ->
      match f.Unit with
      | Some u -> sprintf "%s [%s]" f.Name (Unit.render u)
      | None -> f.Name)

  let n = Fuaran.Core.Table.rowCount tbl

  let rows =
    [ for i in 0 .. n - 1 -> tbl.Schema |> List.map (fun f -> cellStringAt tbl f.Name i) ]

  headers, rows

/// The bench's settings, with every run they determine: the active solver
/// run, the same bracket under each of the three methods, the unit-checking
/// pipeline and the Decimal bench.
type private Model =
  { Cfg: SolverConfig
    FocusStep: int option
    UnitScenario: UnitScenarioId
    RoundingMode: RoundingMode
    DecScale: int
    Run: SolverRun
    MethodRuns: (SolverMethod * SolverRun) list
    UnitRun: UnitRun
    DecReport: DecimalReport }

let private allMethods =
  [ SolverMethod.Bisect
    SolverMethod.BracketedNewton
    SolverMethod.GoldenSection ]

let private withCfg (cfg: SolverConfig) (model: Model) : Model =
  let run = runSolver cfg

  { model with
      Cfg = cfg
      Run = run
      MethodRuns =
        allMethods
        |> List.map (fun m ->
          m,
          (if m = cfg.Method then
             run
           else
             runSolver { cfg with Method = m })) }

let private initModel () : Model =
  let run = runSolver defaultConfig

  { Cfg = defaultConfig
    FocusStep = None
    UnitScenario = UnitScenarioId.ValidConversionAndRate
    RoundingMode = RoundingMode.HalfEven
    DecScale = 2
    Run = run
    MethodRuns = []
    UnitRun = runUnitScenario UnitScenarioId.ValidConversionAndRate
    DecReport = runDecimalBench RoundingMode.HalfEven 2 }
  |> withCfg defaultConfig

/// The focused bracket, clamped to the run's steps.
let private effectiveFocusOf (model: Model) : int option =
  model.FocusStep |> Option.map (fun k -> max 1 (min model.Run.Steps.Length k))

let private update (msg: Msg) (model: Model) : Model =
  let cfg = model.Cfg
  let totalSteps = model.Run.Steps.Length
  let effectiveFocus = effectiveFocusOf model

  let finite v =
    not (Double.IsNaN v || Double.IsInfinity v)

  let reconfigure c =
    { withCfg c model with
        FocusStep = None }

  match msg with
  | Msg.ApplyPreset preset -> reconfigure preset
  | Msg.SelectPolyPreset preset ->
    reconfigure
      { cfg with
          Poly = preset.Poly
          Lo = preset.Lo
          Hi = preset.Hi }
  | Msg.SetCoeff(deg, v) when finite v ->
    let clamped = max (-10.0) (min 10.0 v)

    let nextPoly =
      match deg with
      | 4 -> { cfg.Poly with C4 = clamped }
      | 3 -> { cfg.Poly with C3 = clamped }
      | 2 -> { cfg.Poly with C2 = clamped }
      | 1 -> { cfg.Poly with C1 = clamped }
      | _ -> { cfg.Poly with C0 = clamped }

    reconfigure { cfg with Poly = nextPoly }
  | Msg.SetMethod m -> reconfigure { cfg with Method = m }
  | Msg.SetStopping st -> reconfigure { cfg with Stopping = st }
  | Msg.SetLo v when finite v -> reconfigure { cfg with Lo = v }
  | Msg.SetHi v when finite v -> reconfigure { cfg with Hi = v }
  | Msg.SetTolExp n -> reconfigure { cfg with TolExp = max 1 (min 14 n) }
  | Msg.SetCap n -> reconfigure { cfg with Cap = max 1 (min 80 n) }
  | Msg.StepPrev when totalSteps > 0 ->
    let cur = effectiveFocus |> Option.defaultValue totalSteps

    { model with
        FocusStep = Some(max 1 (cur - 1)) }
  | Msg.StepNext when totalSteps > 0 ->
    let cur = effectiveFocus |> Option.defaultValue 0
    let next = min totalSteps (cur + 1)

    { model with
        FocusStep = (if next >= totalSteps then None else Some next) }
  | Msg.StepAll -> { model with FocusStep = None }
  | Msg.SelectUnitScenario s ->
    { model with
        UnitScenario = s
        UnitRun = runUnitScenario s }
  | Msg.SelectRoundingMode m ->
    { model with
        RoundingMode = m
        DecReport = runDecimalBench m model.DecScale }
  | Msg.SelectDecimalScale sc ->
    { model with
        DecScale = sc
        DecReport = runDecimalBench model.RoundingMode sc }
  | _ -> model

let private view (model: Model) : Node<Msg> =
  let cfg = model.Cfg
  let run = model.Run
  let totalSteps = run.Steps.Length
  let effectiveFocus = effectiveFocusOf model
  let unitScenario = model.UnitScenario
  let roundingMode = model.RoundingMode
  let decScale = model.DecScale
  let drawingNode = solverFigure run effectiveFocus
  let unitRun = model.UnitRun
  let decReport = model.DecReport

  // ── 1. Solver bench pure Fuaran.UI tree ──

  let solverVerdictTone, solverVerdictHeading, solverVerdictBody =
    match run.Outcome with
    | Ok s ->
      ToneVariant.Success,
      sprintf "Converged via StoppingArm.%s in %d iteration(s)" (formatArm s.Arm) s.Iterations,
      sprintf
        "%s settled at x* = %.10f with objective value %.3e under %s (cap %d)."
        (formatMethod cfg.Method)
        s.State
        s.Value
        (formatStoppingTest run.Rule.Test)
        run.Rule.Cap
    | Error(SolverError.NotConverged last) ->
      ToneVariant.Warning,
      sprintf "Typed refusal: SolverError.NotConverged (Arm = %s)" (formatArm last.Arm),
      sprintf
        "%s reached cap %d before %s was satisfied. Last estimate x = %.8f, value = %.4e."
        (formatMethod cfg.Method)
        run.Rule.Cap
        (formatStoppingTest run.Rule.Test)
        last.State
        last.Value
    | Error err ->
      let name, detail = formatSolverError err
      ToneVariant.Critical, sprintf "Typed refusal: SolverError.%s" name, detail

  let methodOptions =
    [ selectOpt "bisect" "Root.bisect"
      selectOpt "newton" "Root.bracketedNewton"
      selectOpt "golden" "Minimise.goldenSection" ]

  let stoppingOptions =
    [ selectOpt "abs" "AbsoluteStep"
      selectOpt "rel" "RelativeChange"
      selectOpt "ulps" "BracketUlps" ]

  let solverControlsTree: Node<Msg> =
    let stepBadgeLabel =
      if totalSteps = 0 then
        "0 iterations"
      else
        match effectiveFocus with
        | Some k -> sprintf "Viewing bracket %d of %d" k totalSteps
        | None -> sprintf "All %d narrowing brackets" totalSteps

    let tolLabel =
      match cfg.Stopping with
      | StoppingChoice.BracketUlps -> "Bracket width (ULPs)"
      | _ -> "Tolerance exponent (10⁻ⁿ)"

    let stateText, valText, iterText, armText =
      match run.Outcome with
      | Ok s -> sprintf "%.8f" s.State, sprintf "%.3e" s.Value, string s.Iterations, formatArm s.Arm
      | Error(SolverError.NotConverged last) ->
        sprintf "%.8f" last.State, sprintf "%.3e" last.Value, sprintf "%d (cap)" last.Iterations, formatArm last.Arm
      | Error err ->
        let name, _ = formatSolverError err
        "—", "—", "0", name

    let matchedPreset = polyPresets |> List.tryFind (fun p -> p.Poly = cfg.Poly)

    let activePresetNote =
      match matchedPreset with
      | Some p -> p.Note
      | None -> "Custom polynomial built from your coefficients — all three solvers evaluate the exact same formula."

    let flo = evalPoly cfg.Poly cfg.Lo
    let fhi = evalPoly cfg.Poly cfg.Hi

    let bracketSignBadge =
      if cfg.Lo >= cfg.Hi then
        ToneVariant.Critical, sprintf "Invalid order: lo (%.2f) >= hi (%.2f)" cfg.Lo cfg.Hi
      elif flo = 0.0 || fhi = 0.0 then
        ToneVariant.Success, sprintf "Exact endpoint root: f(lo)=%.3g, f(hi)=%.3g" flo fhi
      elif (flo < 0.0) <> (fhi < 0.0) then
        ToneVariant.Success, sprintf "Sign change bracketed: f(lo)=%.3g, f(hi)=%.3g" flo fhi
      else
        ToneVariant.Warning, sprintf "Same sign: f(lo)=%.3g, f(hi)=%.3g (root finders refuse)" flo fhi

    let comparisonRows =
      [ SolverMethod.Bisect, "Solve f(x) = 0"
        SolverMethod.BracketedNewton, "Solve f(x) = 0 with f′(x)"
        SolverMethod.GoldenSection, "Minimise g(x) = f(x)²" ]
      |> List.map (fun (m, problem) ->
        let r =
          model.MethodRuns
          |> List.tryFind (fun (rm, _) -> rm = m)
          |> Option.map snd
          |> Option.defaultValue run

        let label =
          if m = cfg.Method then
            "**" + formatMethod m + "**"
          else
            formatMethod m

        match r.Outcome with
        | Ok s ->
          let fxAt = evalPoly cfg.Poly s.State

          [ label
            problem
            "Ok · " + formatArm s.Arm
            sprintf "%.8f" s.State
            sprintf "%.3e" fxAt
            string s.Iterations ]
        | Error(SolverError.NotConverged last) ->
          let fxAt = evalPoly cfg.Poly last.State

          [ label
            problem
            "NotConverged · " + formatArm last.Arm
            sprintf "%.8f" last.State
            sprintf "%.3e" fxAt
            sprintf "%d (cap)" last.Iterations ]
        | Error err ->
          let name, _ = formatSolverError err
          [ label; problem; "Refused · " + name; "—"; "—"; "0" ])

    uiStack
      "sb-solver-controls"
      10
      [ uiRow
          "sb-poly-presets"
          6
          (polyPresets
           |> List.map (fun p ->
             let variant =
               if matchedPreset |> Option.exists (fun m -> m.Id = p.Id) then
                 Fuaran.primaryButton
               else
                 Fuaran.secondaryButton

             uiButton ("sb-poly-" + p.Id) p.Label variant false (Msg.SelectPolyPreset p)))
        Fuaran.filters
          "sb-poly-builder"
          [ { Name = "coeff4"
              Label = TextSource.Literal "c₄ (x⁴)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Poly.C4))
                  (fun v -> Action.dispatch (Msg.SetCoeff(4, v)))
                  (Some(-10.0))
                  (Some 10.0)
                  (Some 0.25) }
            { Name = "coeff3"
              Label = TextSource.Literal "c₃ (x³)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Poly.C3))
                  (fun v -> Action.dispatch (Msg.SetCoeff(3, v)))
                  (Some(-10.0))
                  (Some 10.0)
                  (Some 0.25) }
            { Name = "coeff2"
              Label = TextSource.Literal "c₂ (x²)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Poly.C2))
                  (fun v -> Action.dispatch (Msg.SetCoeff(2, v)))
                  (Some(-10.0))
                  (Some 10.0)
                  (Some 0.25) }
            { Name = "coeff1"
              Label = TextSource.Literal "c₁ (x)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Poly.C1))
                  (fun v -> Action.dispatch (Msg.SetCoeff(1, v)))
                  (Some(-10.0))
                  (Some 10.0)
                  (Some 0.25) }
            { Name = "coeff0"
              Label = TextSource.Literal "c₀ (const)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Poly.C0))
                  (fun v -> Action.dispatch (Msg.SetCoeff(0, v)))
                  (Some(-10.0))
                  (Some 10.0)
                  (Some 0.25) } ]
        uiRow
          "sb-formula-facts"
          12
          [ uiFact "sb-f-poly" "f(x)" (formatPoly cfg.Poly) true
            uiFact "sb-f-deriv" "f′(x)" (formatPolyDeriv cfg.Poly) false
            uiFact "sb-f-obj" "Active objective" (formatObjective cfg.Method cfg.Poly) false
            uiBadge "sb-sign-badge" (fst bracketSignBadge) (snd bracketSignBadge) ]
        uiCallout "sb-poly-note" ToneVariant.Info None activePresetNote
        uiRow
          "sb-presets"
          6
          [ uiButton "sb-pre-bisect" "Bisect converges" Fuaran.secondaryButton false (Msg.ApplyPreset defaultConfig)
            uiButton "sb-pre-newton" "Newton converges" Fuaran.secondaryButton false (Msg.ApplyPreset newtonConfig)
            uiButton
              "sb-pre-golden"
              "Golden-section on f(x)²"
              Fuaran.secondaryButton
              false
              (Msg.ApplyPreset goldenConfig)
            uiButton "sb-pre-ulps" "ULP bracket" Fuaran.secondaryButton false (Msg.ApplyPreset ulpBracketConfig)
            uiButton
              "sb-pre-notconv"
              "Trigger NotConverged"
              Fuaran.destructiveButton
              false
              (Msg.ApplyPreset notConvergedConfig)
            uiButton
              "sb-pre-invalid"
              "Trigger BracketInvalid"
              Fuaran.destructiveButton
              false
              (Msg.ApplyPreset bracketInvalidConfig) ]
        Fuaran.filters
          "sb-solver-selectors"
          [ { Name = "solverMethod"
              Label = TextSource.Literal "Method"
              Kind =
                FormFieldKind.segmentedChoice
                  (Binding.Static(Some methodOptions))
                  (Binding.Static(Some(methodKey cfg.Method)))
                  (fun chosen ->
                    match chosen with
                    | Some k -> Action.dispatch (Msg.SetMethod(methodOfKey k))
                    | None -> Action.Chain [])
                  Orientation.Horizontal }
            { Name = "stoppingRule"
              Label = TextSource.Literal "StoppingRule.Test"
              Kind =
                FormFieldKind.segmentedChoice
                  (Binding.Static(Some stoppingOptions))
                  (Binding.Static(Some(stoppingKey cfg.Stopping)))
                  (fun chosen ->
                    match chosen with
                    | Some k -> Action.dispatch (Msg.SetStopping(stoppingOfKey k))
                    | None -> Action.Chain [])
                  Orientation.Horizontal } ]
        // A row of pills that wraps, never a bar wider than a phone.
        |> Exhibit.part "pills"
        Fuaran.filters
          "sb-solver-params"
          [ { Name = "bracketLo"
              Label = TextSource.Literal "Bracket lo"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Lo))
                  (Msg.SetLo >> Action.dispatch)
                  (Some(-4.0))
                  (Some 4.0)
                  (Some 0.1) }
            { Name = "bracketHi"
              Label = TextSource.Literal "Bracket hi"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some cfg.Hi))
                  (Msg.SetHi >> Action.dispatch)
                  (Some(-4.0))
                  (Some 4.0)
                  (Some 0.1) }
            { Name = "tolExp"
              Label = TextSource.Literal tolLabel
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some(float cfg.TolExp)))
                  (fun v ->
                    if Double.IsNaN v || Double.IsInfinity v then
                      Action.Chain []
                    else
                      Action.dispatch (Msg.SetTolExp(int (Math.Round v))))
                  (Some 1.0)
                  (Some 14.0)
                  (Some 1.0) }
            { Name = "iterCap"
              Label = TextSource.Literal "Max iterations (Cap)"
              Kind =
                FormFieldKind.rangedNumber
                  (Binding.Static(Some(float cfg.Cap)))
                  (fun v ->
                    if Double.IsNaN v || Double.IsInfinity v then
                      Action.Chain []
                    else
                      Action.dispatch (Msg.SetCap(int (Math.Round v))))
                  (Some 1.0)
                  (Some 80.0)
                  (Some 1.0) } ]
        uiRow
          "sb-step-nav"
          6
          [ uiButton
              "sb-step-prev"
              "< Prev bracket"
              Fuaran.secondaryButton
              (totalSteps = 0 || effectiveFocus = Some 1)
              Msg.StepPrev
            uiButton
              "sb-step-next"
              "Next bracket >"
              Fuaran.secondaryButton
              (totalSteps = 0 || effectiveFocus.IsNone)
              Msg.StepNext
            uiButton "sb-step-all" "Show all" Fuaran.tertiaryButton (effectiveFocus.IsNone) Msg.StepAll
            uiBadge "sb-step-badge" ToneVariant.Info stepBadgeLabel ]
        uiCallout "sb-solver-verdict" solverVerdictTone (Some solverVerdictHeading) solverVerdictBody
        uiRow
          "sb-solver-facts"
          12
          [ uiFact "sb-f-method" "Method" (formatMethod cfg.Method) false
            uiFact "sb-f-rule" "Rule" (formatStoppingTest run.Rule.Test) false
            uiFact "sb-f-arm" "StoppingArm / Error" armText true
            uiFact "sb-f-state" "Estimate x" stateText true
            uiFact "sb-f-val" "Objective" valText false
            uiFact "sb-f-iters" "Iterations" iterText false ]
        uiTable
          "sb-method-compare"
          [ "Method (same polynomial & bracket)"
            "Problem"
            "Outcome / Arm"
            "Estimate x*"
            "f(x*)"
            "Iters" ]
          comparisonRows ]

  let traceRows =
    let shown =
      match effectiveFocus with
      | Some k -> run.Steps |> List.filter (fun s -> s.Iteration <= k)
      | None -> run.Steps

    let sample =
      if shown.Length <= 12 then
        shown
      else
        (shown |> List.take 6) @ (shown |> List.skip (shown.Length - 6))

    sample
    |> List.map (fun s ->
      [ string s.Iteration
        s.Kind
        sprintf "%.6f" s.Lo
        sprintf "%.6f" s.Hi
        sprintf "%.3e" s.Width
        sprintf "%.6f" s.Probe
        sprintf "%.3e" s.ProbeValue ])

  let traceTableNode: Node<Msg> =
    if List.isEmpty traceRows then
      uiCallout
        "sb-trace-empty"
        ToneVariant.Subdued
        (Some "No narrowing iterations ran")
        "The solver settled or refused before entering its iteration loop."
    else
      uiTable "sb-trace-table" [ "Iter"; "Step"; "lo"; "hi"; "Width"; "Probe x"; "f(x)" ] traceRows

  let solverPanel =
    Exhibit.panelTree
      "sb-solver-panel"
      "Interactive solver bench — polynomial builder & narrowing brackets on a pure Drawing"
      "Choose a preset function or adjust the polynomial coefficients c₄…c₀ live. Root.bisect and Root.bracketedNewton solve f(x) = 0 while Minimise.goldenSection minimises g(x) = f(x)² on the exact same bracket — converging to the same x* whenever a root lies inside, and illustrating typed BracketInvalid refusals when it does not."
      [ Node.mapMsg (fun _ -> Msg.StepAll) drawingNode
        solverControlsTree
        traceTableNode ]

  // ── 2. Dimensional unit-checking pure Fuaran.UI tree ──

  let unitBtnVariant s =
    if unitScenario = s then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  let unitOutcomeNode: Node<Msg> =
    match unitRun.Outcome with
    | Ok tbl ->
      let headers, rows = renderTableRows tbl

      let derivedSummary =
        SchemaWalk.columns unitRun.StaticSchema
        |> List.choose (fun c -> c.Unit |> Option.map (fun u -> sprintf "`%s` [%s]" c.Name (Unit.render u)))
        |> String.concat " · "

      uiStack
        "sb-unit-ok"
        8
        [ uiCallout
            "sb-unit-verdict"
            ToneVariant.Success
            (Some "Pipeline verified — every column carries its derived UnitOfMeasure")
            ("Static schema walk units: " + derivedSummary)
          uiTable "sb-unit-result-table" headers rows ]
    | Error err ->
      uiCallout
        "sb-unit-verdict"
        ToneVariant.Critical
        (Some(sprintf "Typed refusal: EvalError.%s" (EvalError.kind err)))
        (formatEvalError err)

  let unitAlgebraRows =
    unitAlgebraProbes () |> List.map (fun (s, t, r, status) -> [ s; t; r; status ])

  let unitTree: Node<Msg> =
    uiStack
      "sb-units-root"
      10
      [ uiRow
          "sb-unit-scenarios"
          6
          [ uiButton
              "sb-u-valid"
              "Valid m → km & m/s"
              (unitBtnVariant UnitScenarioId.ValidConversionAndRate)
              false
              (Msg.SelectUnitScenario UnitScenarioId.ValidConversionAndRate)
            uiButton
              "sb-u-unconv"
              "Refuse m + km (unconverted)"
              (unitBtnVariant UnitScenarioId.SameDimensionUnconverted)
              false
              (Msg.SelectUnitScenario UnitScenarioId.SameDimensionUnconverted)
            uiButton
              "sb-u-incompat"
              "Refuse m + s (incompatible)"
              (unitBtnVariant UnitScenarioId.IncompatibleAdd)
              false
              (Msg.SelectUnitScenario UnitScenarioId.IncompatibleAdd)
            uiButton
              "sb-u-badconv"
              "Refuse kg → m (Convert)"
              (unitBtnVariant UnitScenarioId.IncompatibleConvert)
              false
              (Msg.SelectUnitScenario UnitScenarioId.IncompatibleConvert) ]
        unitOutcomeNode
        uiTable
          "sb-unit-factors"
          [ "Source unit"
            "Target unit"
            "Exact Ratio"
            "Unit.conversionFactor / Unit.parse verdict" ]
          unitAlgebraRows ]

  let unitsPanel =
    Exhibit.panelTree
      "sb-units-panel"
      "Dimensional unit checking & exact rational conversions"
      "Runs live DataFrame pipelines over physical columns carrying Field.withUnit metadata: ColExpr.Convert scales by exact rationals, division derives compound units (m/s), and incompatible or unconverted sums refuse statically as EvalError.UnitMismatch."
      [ unitTree ]

  // ── 3. Exact Decimal vs IEEE-754 float pure Fuaran.UI tree ──

  let modeBtnVariant m =
    if roundingMode = m then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  let scaleBtnVariant s =
    if decScale = s then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  let decimalRows =
    [ [ "`0.1 + 0.2`"
        sprintf "`%s` (exact)" decReport.ExactSum
        sprintf "`%s` (drift `%s`)" decReport.FloatSum decReport.FloatDrift ]
      [ "`(0.1 + 0.2) × 10`"
        sprintf "`%s`" decReport.ExactTenTimes
        sprintf "`%s`" decReport.FloatTenTimes ]
      [ sprintf "`10 ÷ 3` (`scale=%d, %s`)" decReport.Scale (formatRoundingMode decReport.RoundingMode)
        sprintf "`%s` via `ColExpr.Quotient`" decReport.ExactQuotient
        sprintf "`%s` (binary64)" decReport.FloatQuotient ]
      [ sprintf "`Rounded(2.5, scale=0, %s)`" (formatRoundingMode decReport.RoundingMode)
        sprintf "`%s`" decReport.Tie25
        "binary rounding depends on host call" ]
      [ sprintf "`Rounded(3.5, scale=0, %s)`" (formatRoundingMode decReport.RoundingMode)
        sprintf "`%s`" decReport.Tie35
        "binary rounding depends on host call" ] ]

  let decimalTree: Node<Msg> =
    uiStack
      "sb-dec-root"
      10
      [ uiRow
          "sb-dec-modes"
          6
          [ uiButton
              "sb-m-he"
              "RoundingMode.HalfEven"
              (modeBtnVariant RoundingMode.HalfEven)
              false
              (Msg.SelectRoundingMode RoundingMode.HalfEven)
            uiButton
              "sb-m-hu"
              "RoundingMode.HalfUp"
              (modeBtnVariant RoundingMode.HalfUp)
              false
              (Msg.SelectRoundingMode RoundingMode.HalfUp)
            uiButton
              "sb-m-dn"
              "RoundingMode.Down"
              (modeBtnVariant RoundingMode.Down)
              false
              (Msg.SelectRoundingMode RoundingMode.Down)
            uiButton
              "sb-m-cl"
              "RoundingMode.Ceiling"
              (modeBtnVariant RoundingMode.Ceiling)
              false
              (Msg.SelectRoundingMode RoundingMode.Ceiling) ]
        uiRow
          "sb-dec-scales"
          6
          [ uiButton "sb-sc-0" "Scale 0" (scaleBtnVariant 0) false (Msg.SelectDecimalScale 0)
            uiButton "sb-sc-2" "Scale 2" (scaleBtnVariant 2) false (Msg.SelectDecimalScale 2)
            uiButton "sb-sc-4" "Scale 4" (scaleBtnVariant 4) false (Msg.SelectDecimalScale 4)
            uiButton "sb-sc-6" "Scale 6" (scaleBtnVariant 6) false (Msg.SelectDecimalScale 6) ]
        uiCallout
          "sb-dec-verdict"
          ToneVariant.Info
          (Some(sprintf "Exact Decimal: 0.1 + 0.2 = %s (IEEE-754 Float gives %s)" decReport.ExactSum decReport.FloatSum))
          "DataFrame DecimalType computes in exact base-10 text digits. Non-terminating division requires an explicit Quotient rounding policy, and mixing Decimal with Float is refused by name."
        uiTable
          "sb-dec-table"
          [ "Expression"
            "DataFrame DecimalType (exact)"
            "DataFrame FloatType (IEEE-754)" ]
          decimalRows
        uiCallout
          "sb-dec-div-refusal"
          ToneVariant.Warning
          (Some "Refused: Binary(Div, Decimal, Decimal)")
          decReport.RawDivRefusal
        uiCallout
          "sb-dec-mix-refusal"
          ToneVariant.Warning
          (Some "Refused: Binary(Add, Decimal, Float)")
          decReport.MixedTypeRefusal ]

  let decimalPanel =
    Exhibit.panelTree
      "sb-decimal-panel"
      "Exact Decimal arithmetic vs IEEE-754 binary float drift"
      "Runs parallel DataFrame pipelines over DecimalType and FloatType tables: base-10 addition without binary drift, explicit Quotient long division, deterministic RoundingMode tie-breaking, and typed refusals on unrounded decimal division or mixed decimal/float arithmetic."
      [ decimalTree ]

  Exhibit.shellTree
    "solver-and-units-bench"
    "The Solver & Units Bench"
    "Pinned iterative solvers with explicit stopping rules and typed refusals, visualised as narrowing brackets on a pure Drawing node — paired with DataFrame dimensional unit checking and exact base-10 Decimal arithmetic running live in your browser."
    [ solverPanel
      unitsPanel
      decimalPanel
      Exhibit.wireDrawerTree
        "sb-figure-wire"
        "The solver plot, as the canonical Drawing node the renderer drew"
        (CJson.encodeNode drawingNode)
      Exhibit.wireDrawerTree
        "sb-unit-wire"
        "The active unit-checking DataFrame pipeline, as canonical wire JSON"
        unitRun.WireJson
      Exhibit.wireDrawerTree
        "sb-decimal-wire"
        "The exact Decimal DataFrame pipeline, as canonical wire JSON"
        decReport.PipelineWire ]
    [ Exhibit.Claim.Verified
        "Root.bisect, Root.bracketedNewton, and Minimise.goldenSection execute live from the published Fuaran.Compute.Solvers package; every StoppingArm attribution and every NotConverged or BracketInvalid refusal comes directly from the solver."
      Exhibit.Claim.Verified
        "Each narrowing bracket on the 2D Drawing plot is folded from the real points evaluated by the solver; every control, table, callout, and drawing renders through Fuaran.UI.Renderer."
      Exhibit.Claim.Verified
        "Unit conversions (ColExpr.Convert), derived physical rates (m/s), exact rational factors (Unit.conversionFactor), EvalError.UnitMismatch refusals, and exact Decimal pipelines (Binary, Quotient, Rounded) all evaluate live through Fuaran.Compute.DataFrame and Fuaran.Core."
      Exhibit.Claim.Limit
        "The interactive formula builder supports polynomials up to degree 4 evaluated via Horner's method (+ and × only) so every evaluation stays bit-pinned across hosts; transcendental functions (sin, exp, log) are intentionally outside the polynomial builder."
      Exhibit.Claim.Limit
        "Fuaran.Core.Unit models ratio-scaled dimensions only, so affine temperatures such as degrees Celsius (Cel) are refused at Unit.parse as NonRatioUnit while Kelvin (K) is admitted." ]

open Fuaran.MVU
open Fuaran.UI.MVU

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain
    (fun _ -> initModel (), [])
    (fun msg model -> update msg model, [])
    (fun _ -> Map.empty)
    (view >> TreeView.ofTree)

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
