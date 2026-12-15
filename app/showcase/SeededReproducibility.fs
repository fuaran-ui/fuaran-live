module Fuaran.Showcase.SeededReproducibility

// ============================================================================
//  Seeded Reproducibility Lab — deterministic K-Means++ clustering, bootstrap
//  percentile confidence intervals, SplitMix64 sampling, and bit-exact
//  statistical distributions driven from one declared integer seed.
//
//  Every computation runs in the browser from the published compute packages:
//   * `Fuaran.Compute.DataFrame`     — `KMeans` (Assignments, Centres, Summary)
//                                      and `Bootstrap` (Summary percentile CI)
//   * `Fuaran.Compute.Elementary`    — `Rng` (SplitMix64 indexed streams)
//   * `Fuaran.Compute.Distributions` — `Normal`, `ChiSquare`, `FisherF`
//   * `Fuaran.Core`                  — `ColumnCodec`, `Canonical`, `Hash.sha256Hex`
//
//  Every control, readout, table, callout and SVG figure is authored strictly
//  as typed `Fuaran.UI` nodes rendered through `Fuaran.UI.Renderer`.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.Compute
open Fuaran.Compute.Elementary
open Fuaran.Compute.Distributions
open Fuaran.UI
open Fuaran.UI.Types

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── hex & numeric helpers ───────────────────────────────────────────────────

let private hexDigits = "0123456789abcdef"

/// Format a 64-bit unsigned integer as sixteen lowercase hex digits.
let hex64 (u: uint64) : string =
  String.init 16 (fun i ->
    let nibble = int ((u >>> (60 - 4 * i)) &&& 15UL)
    string hexDigits.[nibble])

/// IEEE 754 bit pattern of a double as sixteen lowercase hex digits.
let bitsOf (x: float) : string =
  hex64 (uint64 (BitConverter.DoubleToInt64Bits x))

let private round2 (x: float) : float = Math.Round(x * 100.0) / 100.0

// ─── inline deterministic dataset (18 observations) ──────────────────────────

type Observation =
  { Id: string
    X: float
    Y: float
    Score: float }

let observations: Observation list =
  [ { Id = "S-01"
      X = 1.4
      Y = 2.1
      Score = 42.0 }
    { Id = "S-02"
      X = 1.9
      Y = 1.6
      Score = 45.5 }
    { Id = "S-03"
      X = 2.3
      Y = 2.5
      Score = 48.0 }
    { Id = "S-04"
      X = 2.6
      Y = 1.8
      Score = 44.0 }
    { Id = "S-05"
      X = 1.7
      Y = 2.9
      Score = 49.5 }
    { Id = "S-06"
      X = 2.9
      Y = 2.4
      Score = 51.0 }
    { Id = "S-07"
      X = 4.5
      Y = 7.2
      Score = 74.0 }
    { Id = "S-08"
      X = 5.0
      Y = 7.8
      Score = 78.5 }
    { Id = "S-09"
      X = 5.4
      Y = 6.9
      Score = 72.0 }
    { Id = "S-10"
      X = 4.8
      Y = 6.4
      Score = 69.5 }
    { Id = "S-11"
      X = 5.7
      Y = 7.5
      Score = 76.0 }
    { Id = "S-12"
      X = 5.1
      Y = 8.2
      Score = 81.0 }
    { Id = "S-13"
      X = 7.4
      Y = 3.1
      Score = 61.0 }
    { Id = "S-14"
      X = 7.9
      Y = 2.6
      Score = 58.5 }
    { Id = "S-15"
      X = 8.3
      Y = 3.6
      Score = 64.0 }
    { Id = "S-16"
      X = 7.7
      Y = 4.0
      Score = 66.5 }
    { Id = "S-17"
      X = 8.6
      Y = 2.9
      Score = 60.0 }
    { Id = "S-18"
      X = 7.2
      Y = 3.8
      Score = 63.5 } ]

let datasetRowCount: int = List.length observations

let dataset: Table =
  { Schema =
      [ Field.create "id" StringType
        Field.create "x" FloatType
        Field.create "y" FloatType
        Field.create "score" FloatType ]
    Columns =
      [ Fuaran.Core.Column.ofStrs "id" (Vector.ofList (observations |> List.map _.Id)) AllValid
        Fuaran.Core.Column.ofFloats "x" (Vector.ofList (observations |> List.map _.X)) AllValid
        Fuaran.Core.Column.ofFloats "y" (Vector.ofList (observations |> List.map _.Y)) AllValid
        Fuaran.Core.Column.ofFloats "score" (Vector.ofList (observations |> List.map _.Score)) AllValid ] }

// ─── lab parameters & result types ───────────────────────────────────────────

[<RequireQualifiedAccess>]
type DistFamily =
  | Normal
  | ChiSquare
  | FisherF

let distFamilyName (d: DistFamily) : string =
  match d with
  | DistFamily.Normal -> "Normal"
  | DistFamily.ChiSquare -> "ChiSquare"
  | DistFamily.FisherF -> "FisherF"

type LabParams =
  { Seed: int64
    K: int
    Replicates: int
    Alpha: float
    Dist: DistFamily
    Df1: int
    Df2: int }

let defaultParams: LabParams =
  { Seed = 42L
    K = 3
    Replicates = 200
    Alpha = 0.05
    Dist = DistFamily.Normal
    Df1 = 6
    Df2 = 12 }

let seedPresets: int64 list = [ 7L; 42L; 1337L; 2026L ]
let kOptions: int list = [ 2; 3; 4; 5 ]
let refusalK: int = 20
let replicateOptions: int list = [ 50; 100; 200; 400 ]
let alphaOptions: float list = [ 0.10; 0.05; 0.01 ]

type AssignedPoint =
  { Id: string
    X: float
    Y: float
    Score: float
    Cluster: int }

type ClusterCentre =
  { Cluster: int
    X: float
    Y: float
    Size: int
    WithinSS: float }

type KMeansSummaryRow =
  { K: int
    Restarts: int
    Iterations: int
    WithinSS: float
    Converged: bool
    SeedText: string
    Silhouette: float }

type KMeansBundle =
  { Assignments: AssignedPoint list
    Centres: ClusterCentre list
    Summary: KMeansSummaryRow
    AssignmentsTable: Table
    CentresTable: Table
    SummaryTable: Table }

type BootstrapRow =
  { Aggregate: string
    Estimate: float
    StdError: float
    Lower: float
    Upper: float }

type RngDrawRow =
  { Step: int
    WordHex: string
    Uniform53: float
    Below18: int }

type DistRow =
  { Probability: float
    Quantile: float
    RoundTripCdf: float
    Residual: float
    QuantileBits: string }

type LabResult =
  { Params: LabParams
    KMeansPipelineWire: string
    BootstrapPipelineWire: string
    KMeans: Result<KMeansBundle, string>
    Bootstrap: Result<BootstrapRow list * Table, string>
    RngDraws: RngDrawRow list
    DistRows: DistRow list
    CriticalQuantile: float
    CanonicalBytes: string
    Fingerprint: string }

// ─── table cell extraction helpers ───────────────────────────────────────────

let private intAt (col: Fuaran.Core.Column option) (row: int) : int =
  match col |> Option.map (Fuaran.Core.Column.cell row) with
  | Some(Cell.Int v) -> v
  | _ -> 0

let private floatAt (col: Fuaran.Core.Column option) (row: int) : float =
  match col |> Option.map (Fuaran.Core.Column.cell row) with
  | Some(Cell.Float v) -> v
  | Some(Cell.Int v) -> float v
  | _ -> Double.NaN

let private strAt (col: Fuaran.Core.Column option) (row: int) : string =
  match col |> Option.map (Fuaran.Core.Column.cell row) with
  | Some(Cell.Str v) -> v
  | Some(Cell.Decimal v) -> v
  | _ -> ""

let private boolAt (col: Fuaran.Core.Column option) (row: int) : bool =
  match col |> Option.map (Fuaran.Core.Column.cell row) with
  | Some(Cell.Bool v) -> v
  | _ -> false

// ─── pinned compute pipelines & evaluations ──────────────────────────────────

let kmeansSpec (output: KMeansOutput) (p: LabParams) : KMeansSpec =
  { GroupBy = []
    Features = [ "x", ColExpr.Col "x"; "y", ColExpr.Col "y" ]
    Standardise = false
    K = Slot.Lit p.K
    Restarts = 1
    MaxIterations = 100
    Seed = Slot.Lit p.Seed
    Silhouette = true
    Output = output }

let bootstrapSpec (p: LabParams) : BootstrapSpec =
  { GroupBy = []
    Cluster = None
    Replicates = Slot.Lit p.Replicates
    Seed = Slot.Lit p.Seed
    Aggregates =
      [ { Name = "mean_x"
          Fn = AggFn.Mean
          Of = "x"
          Weight = None }
        { Name = "mean_y"
          Fn = AggFn.Mean
          Of = "y"
          Weight = None }
        { Name = "mean_score"
          Fn = AggFn.Mean
          Of = "score"
          Weight = None } ]
    Level = Some(1.0 - p.Alpha)
    Output = BootstrapOutput.Summary }

let private readAssignments (tbl: Table) : AssignedPoint list =
  let cId = Table.tryColumn "id" tbl
  let cX = Table.tryColumn "x" tbl
  let cY = Table.tryColumn "y" tbl
  let cScore = Table.tryColumn "score" tbl
  let cCluster = Table.tryColumn "cluster" tbl

  [ for i in 0 .. Table.rowCount tbl - 1 ->
      { Id = strAt cId i
        X = floatAt cX i
        Y = floatAt cY i
        Score = floatAt cScore i
        Cluster = intAt cCluster i } ]

let private readCentres (tbl: Table) : ClusterCentre list =
  let cCluster = Table.tryColumn "cluster" tbl
  let cX = Table.tryColumn "x" tbl
  let cY = Table.tryColumn "y" tbl
  let cSize = Table.tryColumn "size" tbl
  let cWss = Table.tryColumn "withinSS" tbl

  [ for i in 0 .. Table.rowCount tbl - 1 ->
      { Cluster = intAt cCluster i
        X = floatAt cX i
        Y = floatAt cY i
        Size = intAt cSize i
        WithinSS = floatAt cWss i } ]

let private readSummary (tbl: Table) : KMeansSummaryRow =
  { K = intAt (Table.tryColumn "k" tbl) 0
    Restarts = intAt (Table.tryColumn "restarts" tbl) 0
    Iterations = intAt (Table.tryColumn "iterations" tbl) 0
    WithinSS = floatAt (Table.tryColumn "withinSS" tbl) 0
    Converged = boolAt (Table.tryColumn "converged" tbl) 0
    SeedText = strAt (Table.tryColumn "seed" tbl) 0
    Silhouette = floatAt (Table.tryColumn "silhouette" tbl) 0 }

let private readBootstrap (tbl: Table) : BootstrapRow list =
  let cAgg = Table.tryColumn "aggregate" tbl
  let cEst = Table.tryColumn "estimate" tbl
  let cSe = Table.tryColumn "std_error" tbl
  let cLo = Table.tryColumn "lower" tbl
  let cHi = Table.tryColumn "upper" tbl

  [ for i in 0 .. Table.rowCount tbl - 1 ->
      { Aggregate = strAt cAgg i
        Estimate = floatAt cEst i
        StdError = floatAt cSe i
        Lower = floatAt cLo i
        Upper = floatAt cHi i } ]

let distCdf (p: LabParams) (x: float) : float =
  match p.Dist with
  | DistFamily.Normal -> Normal.cdf x
  | DistFamily.ChiSquare -> ChiSquare.cdf (float p.Df1) x
  | DistFamily.FisherF -> FisherF.cdf (float p.Df1) (float p.Df2) x

let distQuantile (p: LabParams) (q: float) : float =
  match p.Dist with
  | DistFamily.Normal -> Normal.quantile q
  | DistFamily.ChiSquare -> ChiSquare.quantile (float p.Df1) q
  | DistFamily.FisherF -> FisherF.quantile (float p.Df1) (float p.Df2) q

let private distProbabilities: float list =
  [ 0.01; 0.025; 0.05; 0.25; 0.50; 0.75; 0.95; 0.975; 0.99 ]

/// Draw six steps from SplitMix64 streams 0, 1 and 2 of `seed`.
let sampleRng (seed: int64) : RngDrawRow list =
  let sWord = Rng.ofSeed seed 0
  let sUni = Rng.ofSeed seed 1
  let sIdx = Rng.ofSeed seed 2

  [ for step in 1..6 ->
      { Step = step
        WordHex = hex64 (Rng.next sWord)
        Uniform53 = Rng.uniform53 sUni
        Below18 = Rng.below sIdx datasetRowCount } ]

/// Evaluate all four pinned compute surfaces from `p` and compute the
/// deterministic SHA-256 fingerprint over the canonical output JSON bytes.
let evaluate (p: LabParams) : LabResult =
  let assignPipe = [ Transform.KMeans(kmeansSpec KMeansOutput.Assignments p) ]
  let centresPipe = [ Transform.KMeans(kmeansSpec KMeansOutput.Centres p) ]
  let summaryPipe = [ Transform.KMeans(kmeansSpec KMeansOutput.Summary p) ]
  let bootPipe = [ Transform.Bootstrap(bootstrapSpec p) ]

  let kmeansPipelineWire = DataFrameCodec.encodePipeline assignPipe
  let bootstrapPipelineWire = DataFrameCodec.encodePipeline bootPipe

  let kmeansRes =
    match
      DataFrame.evalPipeline assignPipe dataset,
      DataFrame.evalPipeline centresPipe dataset,
      DataFrame.evalPipeline summaryPipe dataset
    with
    | Ok aTbl, Ok cTbl, Ok sTbl ->
      Ok
        { Assignments = readAssignments aTbl
          Centres = readCentres cTbl
          Summary = readSummary sTbl
          AssignmentsTable = aTbl
          CentresTable = cTbl
          SummaryTable = sTbl }
    | Error e, _, _
    | _, Error e, _
    | _, _, Error e -> Error(DataFrame.errorString e)

  let bootRes =
    match DataFrame.evalPipeline bootPipe dataset with
    | Ok bTbl -> Ok(readBootstrap bTbl, bTbl)
    | Error e -> Error(DataFrame.errorString e)

  let rngDraws = sampleRng p.Seed

  let distRows =
    distProbabilities
    |> List.map (fun prob ->
      let q = distQuantile p prob
      let cdfVal = distCdf p q

      { Probability = prob
        Quantile = q
        RoundTripCdf = cdfVal
        Residual = abs (cdfVal - prob)
        QuantileBits = bitsOf q })

  let criticalQ = distQuantile p (1.0 - p.Alpha * 0.5)

  let kmeansJson =
    match kmeansRes with
    | Ok km ->
      JObj
        [ "assignments", ColumnCodec.encodeJson (Fuaran.Core.DataSource.Embedded km.AssignmentsTable)
          "centres", ColumnCodec.encodeJson (Fuaran.Core.DataSource.Embedded km.CentresTable)
          "summary", ColumnCodec.encodeJson (Fuaran.Core.DataSource.Embedded km.SummaryTable) ]
    | Error msg -> JObj [ "refusal", JStr msg ]

  let bootstrapJson =
    match bootRes with
    | Ok(_, bTbl) -> ColumnCodec.encodeJson (Fuaran.Core.DataSource.Embedded bTbl)
    | Error msg -> JObj [ "refusal", JStr msg ]

  let rngJson =
    JArr
      [ for d in rngDraws ->
          JObj
            [ "below18", JInt d.Below18
              "step", JInt d.Step
              "uniform53", JFloat d.Uniform53
              "wordHex", JStr d.WordHex ] ]

  let distJson =
    JObj
      [ "criticalQuantile", JFloat criticalQ
        "df1", JInt p.Df1
        "df2", JInt p.Df2
        "family", JStr(distFamilyName p.Dist)
        "quantiles",
        JArr
          [ for r in distRows ->
              JObj
                [ "bits", JStr r.QuantileBits
                  "cdf", JFloat r.RoundTripCdf
                  "p", JFloat r.Probability
                  "q", JFloat r.Quantile ] ] ]

  let payloadVal =
    JObj
      [ "alpha", JFloat p.Alpha
        "bootstrap", bootstrapJson
        "bootstrapPipeline", JStr bootstrapPipelineWire
        "distributions", distJson
        "k", JInt p.K
        "kmeans", kmeansJson
        "kmeansPipeline", JStr kmeansPipelineWire
        "replicates", JInt p.Replicates
        "rng", rngJson
        "seed", JStr(string p.Seed) ]

  let canonicalBytes = Canonical.write Rendering.CrossHost payloadVal
  let fingerprint = Fuaran.Core.Hash.sha256Hex canonicalBytes

  { Params = p
    KMeansPipelineWire = kmeansPipelineWire
    BootstrapPipelineWire = bootstrapPipelineWire
    KMeans = kmeansRes
    Bootstrap = bootRes
    RngDraws = rngDraws
    DistRows = distRows
    CriticalQuantile = criticalQ
    CanonicalBytes = canonicalBytes
    Fingerprint = fingerprint }

// ─── pure-SVG Drawing visualisation (100% Fuaran.UI DrawingSpec) ─────────────

let private clusterPalette: string array =
  [| "var(--fuaran-chart-series-1)"
     "var(--fuaran-chart-series-2)"
     "var(--fuaran-chart-series-4)"
     "var(--fuaran-chart-series-5)"
     "var(--fuaran-chart-series-8)" |]

let private clusterColour (clusterIndex: int) : string =
  let idx = abs (clusterIndex - 1) % clusterPalette.Length
  clusterPalette.[idx]

let private paint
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

let private pt (x: float) (y: float) : DrawPoint = { X = round2 x; Y = round2 y }

let private textStyle (colour: string) (size: float) (anchor: TextAnchor) : DrawStyle =
  { paint (Some colour) None None None with
      FontSize = Some size
      TextAnchor = Some anchor }

let private diamondPolygon (cx: float) (cy: float) (r: float) (fill: string) : Shape =
  Shape.Polygon(
    [ pt cx (cy - r); pt (cx + r) cy; pt cx (cy + r); pt (cx - r) cy ],
    paint (Some fill) (Some "var(--fuaran-surface-bg)") (Some 0.45) (Some 0.96)
  )

/// Build the pure-SVG `Drawing` node showing:
///   - Left pane: K-Means++ scatter plot of the 18 observations and cluster centroids
///     (or a typed refusal frame when `k` exceeds the row count).
///   - Right pane: Bootstrap percentile confidence intervals for `mean_x`, `mean_y`,
///     and `mean_score` at coverage `1 − α`.
let figure (res: LabResult) : Node<obj> =
  let vb: ViewBox =
    { MinX = 0.0
      MinY = 0.0
      Width = 100.0
      Height = 58.0 }

  // Left scatter pane bounds in viewBox coordinates (maps data [0..10] x [0..10]).
  let sxMin, sxMax = 8.0, 52.0
  let syMin, syMax = 10.0, 48.0
  let mapX (x: float) = sxMin + (x / 10.0) * (sxMax - sxMin)
  let mapY (y: float) = syMax - (y / 10.0) * (syMax - syMin)

  let scatterFrame: Shape list =
    [ yield
        Shape.Rectangle(
          sxMin,
          syMin,
          sxMax - sxMin,
          syMax - syMin,
          Some 1.0,
          paint (Some "var(--fuaran-tone-subdued-bg)") (Some "var(--fuaran-surface-rule)") (Some 0.35) None
        )
      yield
        Shape.Label(
          sxMin,
          6.5,
          TextSource.Literal(sprintf "K-Means++ scatter (seed %d, k = %d)" res.Params.Seed res.Params.K),
          textStyle "var(--fuaran-surface-ink)" 2.5 TextAnchor.Start
        )
      for tick in [ 2.0; 4.0; 6.0; 8.0 ] do
        let gx = mapX tick
        let gy = mapY tick

        yield
          Shape.Line(round2 gx, syMin, round2 gx, syMax, paint None (Some "var(--fuaran-surface-rule)") (Some 0.2) None)

        yield
          Shape.Line(sxMin, round2 gy, sxMax, round2 gy, paint None (Some "var(--fuaran-surface-rule)") (Some 0.2) None)

        yield
          Shape.Label(
            round2 gx,
            syMax + 3.2,
            TextSource.Literal(sprintf "%.0f" tick),
            textStyle "var(--fuaran-surface-muted-ink)" 2.0 TextAnchor.Middle
          )

        yield
          Shape.Label(
            sxMin - 1.5,
            round2 gy + 0.7,
            TextSource.Literal(sprintf "%.0f" tick),
            textStyle "var(--fuaran-surface-muted-ink)" 2.0 TextAnchor.End
          )
      yield
        Shape.Label(
          (sxMin + sxMax) * 0.5,
          55.2,
          TextSource.Literal "feature x",
          textStyle "var(--fuaran-surface-secondary-ink)" 2.1 TextAnchor.Middle
        ) ]

  let scatterContent: Shape list =
    match res.KMeans with
    | Ok km ->
      let centreByCluster = km.Centres |> List.map (fun c -> c.Cluster, c) |> Map.ofList

      let spokes =
        km.Assignments
        |> List.choose (fun a ->
          Map.tryFind a.Cluster centreByCluster
          |> Option.map (fun c ->
            Shape.Line(
              round2 (mapX a.X),
              round2 (mapY a.Y),
              round2 (mapX c.X),
              round2 (mapY c.Y),
              paint None (Some(clusterColour a.Cluster)) (Some 0.22) (Some 0.35)
            )))

      let dots =
        km.Assignments
        |> List.map (fun a ->
          Shape.Circle(
            round2 (mapX a.X),
            round2 (mapY a.Y),
            1.15,
            paint (Some(clusterColour a.Cluster)) (Some "var(--fuaran-surface-bg)") (Some 0.3) (Some 0.92)
          ))

      let centroids =
        km.Centres
        |> List.collect (fun c ->
          let cx = mapX c.X
          let cy = mapY c.Y
          let col = clusterColour c.Cluster

          [ Shape.Circle(round2 cx, round2 cy, 2.5, paint (Some "none") (Some col) (Some 0.4) (Some 0.55))
            diamondPolygon cx cy 1.65 col
            Shape.Label(
              round2 (cx + 2.4),
              round2 (cy - 1.8),
              TextSource.Literal(sprintf "C%d" c.Cluster),
              textStyle col 2.3 TextAnchor.Start
            ) ])

      spokes @ dots @ centroids
    | Error refusal ->
      let mutedDots =
        observations
        |> List.map (fun o ->
          Shape.Circle(
            round2 (mapX o.X),
            round2 (mapY o.Y),
            1.0,
            paint (Some "var(--fuaran-chart-neutral)") (Some "var(--fuaran-surface-bg)") (Some 0.25) (Some 0.55)
          ))

      let banner =
        [ Shape.Rectangle(
            sxMin + 2.0,
            23.0,
            sxMax - sxMin - 4.0,
            11.5,
            Some 1.2,
            paint
              (Some "var(--fuaran-tone-critical-bg)")
              (Some "var(--fuaran-tone-critical-border)")
              (Some 0.4)
              (Some 0.95)
          )
          Shape.Label(
            (sxMin + sxMax) * 0.5,
            27.6,
            TextSource.Literal "KMeansError: typed refusal",
            textStyle "var(--fuaran-tone-critical-fg)" 2.4 TextAnchor.Middle
          )
          Shape.Label(
            (sxMin + sxMax) * 0.5,
            31.6,
            TextSource.Literal refusal,
            textStyle "var(--fuaran-tone-critical-fg)" 1.85 TextAnchor.Middle
          ) ]

      mutedDots @ banner

  // Right bootstrap CI pane bounds in viewBox coordinates.
  let bxMin, bxMax = 58.0, 96.0
  let byMin, byMax = 10.0, 48.0
  let ciPct = int (Math.Round((1.0 - res.Params.Alpha) * 100.0))

  let bootFrame: Shape list =
    [ Shape.Rectangle(
        bxMin,
        byMin,
        bxMax - bxMin,
        byMax - byMin,
        Some 1.0,
        paint (Some "var(--fuaran-tone-subdued-bg)") (Some "var(--fuaran-surface-rule)") (Some 0.35) None
      )
      Shape.Label(
        bxMin,
        6.5,
        TextSource.Literal(sprintf "Bootstrap %d%% CI (B = %d)" ciPct res.Params.Replicates),
        textStyle "var(--fuaran-surface-ink)" 2.5 TextAnchor.Start
      )
      Shape.Label(
        (bxMin + bxMax) * 0.5,
        55.2,
        TextSource.Literal(sprintf "SHA-256: %s…" (res.Fingerprint.Substring(0, 16))),
        textStyle "var(--fuaran-surface-secondary-ink)" 2.0 TextAnchor.Middle
      ) ]

  let bootContent: Shape list =
    match res.Bootstrap with
    | Ok(rows, _) ->
      let trackLeft = bxMin + 3.0
      let trackRight = bxMax - 3.0
      let trackSpan = trackRight - trackLeft

      rows
      |> List.mapi (fun idx r ->
        let laneY = byMin + 7.5 + float idx * 11.5

        let halfSpan =
          Math.Max(1e-6, Math.Max(r.Estimate - r.Lower, r.Upper - r.Estimate) * 1.45)

        let domLo = r.Estimate - halfSpan
        let domHi = r.Estimate + halfSpan

        let toPx (v: float) =
          trackLeft + ((v - domLo) / (domHi - domLo)) * trackSpan

        let xLo = toPx r.Lower
        let xEst = toPx r.Estimate
        let xHi = toPx r.Upper
        let col = clusterPalette.[idx % clusterPalette.Length]

        [ Shape.Label(
            trackLeft,
            round2 (laneY - 3.2),
            TextSource.Literal r.Aggregate,
            textStyle "var(--fuaran-surface-ink)" 2.15 TextAnchor.Start
          )
          Shape.Label(
            trackRight,
            round2 (laneY - 3.2),
            TextSource.Literal(sprintf "%.2f [%.2f, %.2f]" r.Estimate r.Lower r.Upper),
            textStyle "var(--fuaran-surface-secondary-ink)" 1.9 TextAnchor.End
          )
          Shape.Line(
            round2 trackLeft,
            round2 laneY,
            round2 trackRight,
            round2 laneY,
            paint None (Some "var(--fuaran-surface-rule)") (Some 0.3) None
          )
          Shape.Line(round2 xLo, round2 laneY, round2 xHi, round2 laneY, paint None (Some col) (Some 1.2) (Some 0.9))
          Shape.Line(
            round2 xLo,
            round2 (laneY - 1.6),
            round2 xLo,
            round2 (laneY + 1.6),
            paint None (Some col) (Some 0.55) None
          )
          Shape.Line(
            round2 xHi,
            round2 (laneY - 1.6),
            round2 xHi,
            round2 (laneY + 1.6),
            paint None (Some col) (Some 0.55) None
          )
          Shape.Circle(
            round2 xEst,
            round2 laneY,
            1.35,
            paint (Some col) (Some "var(--fuaran-surface-bg)") (Some 0.35) None
          )
          Shape.Label(
            trackRight,
            round2 (laneY + 3.4),
            TextSource.Literal(sprintf "SE = %.3f" r.StdError),
            textStyle "var(--fuaran-surface-muted-ink)" 1.75 TextAnchor.End
          ) ])
      |> List.concat
    | Error msg ->
      [ Shape.Label(
          (bxMin + bxMax) * 0.5,
          29.0,
          TextSource.Literal msg,
          textStyle "var(--fuaran-tone-critical-fg)" 2.0 TextAnchor.Middle
        ) ]

  let desc =
    match res.KMeans with
    | Ok km ->
      sprintf
        "Seed %d: %d clusters over %d observations (withinSS %.2f, silhouette %.3f), %d bootstrap replicates at %d%% CI, SHA-256 %s."
        res.Params.Seed
        km.Summary.K
        datasetRowCount
        km.Summary.WithinSS
        km.Summary.Silhouette
        res.Params.Replicates
        ciPct
        res.Fingerprint
    | Error refusal ->
      sprintf
        "Seed %d: clustering refused (%s); bootstrap and distributions remain deterministic with SHA-256 %s."
        res.Params.Seed
        refusal
        res.Fingerprint

  Fuaran.drawingSpec
    "seeded-reproducibility-figure"
    { Defaults.drawing with
        ViewBox = vb
        Shapes = scatterFrame @ scatterContent @ bootFrame @ bootContent
        Title =
          Some(
            TextSource.Literal
              "K-Means++ cluster assignments with centroids beside bootstrap percentile confidence intervals"
          )
        Description = Some(TextSource.Literal desc) }

// ─── pure Fuaran.UI composition helpers ──────────────────────────────────────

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
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some gap)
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

// ─── pure Fuaran.UI page ─────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | SetSeed of int64
  | StepSeed of int64
  | SetK of int
  | SetReplicates of int
  | SetAlpha of float
  | SetDist of DistFamily
  | StepDf1 of int
  | StepDf2 of int
  | Reset

let private clamp (lo: int) (hi: int) (v: int) : int = max lo (min hi v)

/// The lab at one set of parameters: the run, an independent replay of it, and
/// the run at the next seed.
type private Model =
  { Params: LabParams
    Res: LabResult
    Replay: LabResult
    Shifted: LabResult }

let private modelAt (p: LabParams) : Model =
  { Params = p
    Res = evaluate p
    Replay = evaluate p
    Shifted = evaluate { p with Seed = p.Seed + 1L } }

let private update (msg: Msg) (model: Model) : Model =
  let labParams = model.Params

  match msg with
  | Msg.SetSeed s -> { labParams with Seed = s }
  | Msg.StepSeed d ->
    { labParams with
        Seed = labParams.Seed + d }
  | Msg.SetK k -> { labParams with K = k }
  | Msg.SetReplicates b -> { labParams with Replicates = b }
  | Msg.SetAlpha a -> { labParams with Alpha = a }
  | Msg.SetDist d -> { labParams with Dist = d }
  | Msg.StepDf1 d ->
    { labParams with
        Df1 = clamp 1 30 (labParams.Df1 + d) }
  | Msg.StepDf2 d ->
    { labParams with
        Df2 = clamp 2 60 (labParams.Df2 + d) }
  | Msg.Reset -> defaultParams
  |> modelAt

let private view (model: Model) : Node<Msg> =
  let labParams = model.Params
  let res = model.Res
  let replayMatches = model.Replay.Fingerprint = res.Fingerprint
  let shifted = model.Shifted
  let seedDistinct = shifted.Fingerprint <> res.Fingerprint
  let drawingNode = figure res

  let activeVariant (isOn: bool) =
    if isOn then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  let ciPercent = int (Math.Round((1.0 - labParams.Alpha) * 100.0))

  let controlsTree: Node<Msg> =
    uiStack
      "sr-controls-root"
      8
      [ uiRow
          "sr-seed-row"
          6
          [ yield uiBadge "sr-seed-badge" ToneVariant.Brand (sprintf "Seed = %d" labParams.Seed)
            for s in seedPresets do
              yield
                uiButton
                  (sprintf "sr-seed-%d" s)
                  (sprintf "Seed %d" s)
                  (activeVariant (labParams.Seed = s))
                  false
                  (Msg.SetSeed s)
            yield uiButton "sr-seed-dec" "Seed −1" Fuaran.tertiaryButton false (Msg.StepSeed -1L)
            yield uiButton "sr-seed-inc" "Seed +1" Fuaran.tertiaryButton false (Msg.StepSeed 1L)
            yield uiButton "sr-reset" "Reset defaults" Fuaran.tertiaryButton false Msg.Reset ]
        uiRow
          "sr-kmeans-row"
          6
          [ yield uiBadge "sr-k-badge" ToneVariant.Info (sprintf "Clusters k = %d" labParams.K)
            for k in kOptions do
              yield
                uiButton (sprintf "sr-k-%d" k) (sprintf "k = %d" k) (activeVariant (labParams.K = k)) false (Msg.SetK k)
            yield
              uiButton
                "sr-k-refusal"
                (sprintf "k = %d (> %d rows — refusal)" refusalK datasetRowCount)
                (if labParams.K = refusalK then
                   Fuaran.primaryButton
                 else
                   Fuaran.destructiveButton)
                false
                (Msg.SetK refusalK) ]
        uiRow
          "sr-boot-row"
          6
          [ yield
              uiBadge
                "sr-rep-badge"
                ToneVariant.Info
                (sprintf "Bootstrap B = %d · α = %.2f (%d%% CI)" labParams.Replicates labParams.Alpha ciPercent)
            for b in replicateOptions do
              yield
                uiButton
                  (sprintf "sr-rep-%d" b)
                  (sprintf "B = %d" b)
                  (activeVariant (labParams.Replicates = b))
                  false
                  (Msg.SetReplicates b)
            for a in alphaOptions do
              let pct = int (Math.Round((1.0 - a) * 100.0))

              yield
                uiButton
                  (sprintf "sr-alpha-%d" pct)
                  (sprintf "α = %.2f (%d%%)" a pct)
                  (activeVariant (abs (labParams.Alpha - a) < 1e-9))
                  false
                  (Msg.SetAlpha a) ]
        uiRow
          "sr-dist-row"
          6
          [ uiBadge "sr-dist-badge" ToneVariant.Default (sprintf "Distribution: %s" (distFamilyName labParams.Dist))
            uiButton
              "sr-dist-normal"
              "Normal"
              (activeVariant (labParams.Dist = DistFamily.Normal))
              false
              (Msg.SetDist DistFamily.Normal)
            uiButton
              "sr-dist-chi"
              "ChiSquare"
              (activeVariant (labParams.Dist = DistFamily.ChiSquare))
              false
              (Msg.SetDist DistFamily.ChiSquare)
            uiButton
              "sr-dist-f"
              "FisherF"
              (activeVariant (labParams.Dist = DistFamily.FisherF))
              false
              (Msg.SetDist DistFamily.FisherF)
            uiButton
              "sr-df1-dec"
              (sprintf "df₁ − (%d)" labParams.Df1)
              Fuaran.tertiaryButton
              (labParams.Dist = DistFamily.Normal || labParams.Df1 <= 1)
              (Msg.StepDf1 -1)
            uiButton
              "sr-df1-inc"
              "df₁ +"
              Fuaran.tertiaryButton
              (labParams.Dist = DistFamily.Normal || labParams.Df1 >= 30)
              (Msg.StepDf1 1)
            uiButton
              "sr-df2-dec"
              (sprintf "df₂ − (%d)" labParams.Df2)
              Fuaran.tertiaryButton
              (labParams.Dist <> DistFamily.FisherF || labParams.Df2 <= 2)
              (Msg.StepDf2 -2)
            uiButton
              "sr-df2-inc"
              "df₂ +"
              Fuaran.tertiaryButton
              (labParams.Dist <> DistFamily.FisherF || labParams.Df2 >= 60)
              (Msg.StepDf2 2) ] ]

  let verdictHeading, verdictTone, verdictBody =
    match res.KMeans with
    | Ok km ->
      sprintf
        "Replay verified (%s) · SHA-256 %s"
        (if replayMatches && seedDistinct then
           "identical seed = identical bytes"
         else
           "mismatch")
        res.Fingerprint,
      (if replayMatches && seedDistinct then
         ToneVariant.Success
       else
         ToneVariant.Warning),
      sprintf
        "Two independent runs from seed %d both hash to %s…; seed %d hashes to %s…. K-Means++ converged in %d iterations (withinSS = %.3f, silhouette = %.4f)."
        labParams.Seed
        (res.Fingerprint.Substring(0, 16))
        (labParams.Seed + 1L)
        (shifted.Fingerprint.Substring(0, 16))
        km.Summary.Iterations
        km.Summary.WithinSS
        km.Summary.Silhouette
    | Error refusal ->
      sprintf "Typed refusal from DataFrame.evalPipeline: %s" refusal,
      ToneVariant.Critical,
      sprintf
        "Requesting k = %d over %d rows is refused as a typed KMeansError rather than crashing or truncating. The refused result, bootstrap intervals and distributions still hash deterministically to %s."
        labParams.K
        datasetRowCount
        res.Fingerprint

  let summaryFacts: Node<Msg> =
    let kmSummaryText =
      match res.KMeans with
      | Ok km -> sprintf "k=%d · withinSS=%.3f · sil=%.3f" km.Summary.K km.Summary.WithinSS km.Summary.Silhouette
      | Error _ -> sprintf "Refused (k=%d > %d rows)" labParams.K datasetRowCount

    let distCritLabel =
      match labParams.Dist with
      | DistFamily.Normal -> sprintf "z(%.3f)" (1.0 - labParams.Alpha * 0.5)
      | DistFamily.ChiSquare -> sprintf "χ²_%d(%.3f)" labParams.Df1 (1.0 - labParams.Alpha * 0.5)
      | DistFamily.FisherF -> sprintf "F_{%d,%d}(%.3f)" labParams.Df1 labParams.Df2 (1.0 - labParams.Alpha * 0.5)

    uiStack
      "sr-verdict-stack"
      8
      [ uiCallout "sr-verdict" verdictTone (Some verdictHeading) verdictBody
        uiRow
          "sr-facts-row"
          12
          [ uiFact "sr-fact-seed" "Declared seed" (string labParams.Seed) true
            uiFact "sr-fact-hash" "SHA-256 prefix" (res.Fingerprint.Substring(0, 24) + "…") true
            uiFact "sr-fact-km" "K-Means++ status" kmSummaryText false
            uiFact "sr-fact-crit" distCritLabel (sprintf "%.6f" res.CriticalQuantile) false ] ]

  let controlsPanel =
    Exhibit.panelTree
      "sr-controls-panel"
      "Declared seed, controls & SHA-256 replay proof"
      "Every clustering seeding, bootstrap resample, and SplitMix64 stream is derived from the single integer seed below. Re-running the same seed reproduces the exact 64-character SHA-256 digest; incrementing the seed by 1 changes it."
      [ controlsTree; summaryFacts ]

  let kmeansTableNode: Node<Msg> =
    match res.KMeans with
    | Ok km ->
      let rows =
        km.Centres
        |> List.map (fun c ->
          [ sprintf "Cluster %d" c.Cluster
            sprintf "%.4f" c.X
            sprintf "%.4f" c.Y
            string c.Size
            sprintf "%.4f" c.WithinSS ])

      uiTable "sr-kmeans-centres" [ "Cluster"; "Centre x"; "Centre y"; "Size"; "WithinSS" ] rows
    | Error refusal ->
      uiCallout
        "sr-kmeans-refusal"
        ToneVariant.Critical
        (Some "KMeans step refused")
        (sprintf "%s — choose k between 2 and 5 to inspect cluster centroids." refusal)

  let bootstrapTableNode: Node<Msg> =
    match res.Bootstrap with
    | Ok(rows, _) ->
      let tableRows =
        rows
        |> List.map (fun r ->
          [ sprintf "`%s`" r.Aggregate
            sprintf "%.4f" r.Estimate
            sprintf "%.4f" r.StdError
            sprintf "%.4f" r.Lower
            sprintf "%.4f" r.Upper ])

      uiTable
        "sr-bootstrap-table"
        [ "Aggregate"
          "Estimate"
          "Std. error"
          sprintf "Lower (%d%% CI)" ciPercent
          sprintf "Upper (%d%% CI)" ciPercent ]
        tableRows
    | Error refusal -> uiCallout "sr-boot-refusal" ToneVariant.Critical (Some "Bootstrap step refused") refusal

  let visualPanel =
    Exhibit.panelTree
      "sr-visual-panel"
      "Cluster assignments, centroids & bootstrap percentile intervals"
      "Left: DataFrame KMeans (Assignments + Centres) over the 18 inline observations. Right: DataFrame Bootstrap (Summary) percentile confidence intervals at 1 − α coverage."
      [ Node.mapMsg (fun _ -> Msg.Reset) drawingNode
        uiStack "sr-tables-stack" 10 [ kmeansTableNode; bootstrapTableNode ] ]

  let rngRows =
    res.RngDraws
    |> List.map (fun d ->
      [ string d.Step
        sprintf "`0x%s`" d.WordHex
        sprintf "%.12f" d.Uniform53
        string d.Below18 ])

  let distTitle =
    match labParams.Dist with
    | DistFamily.Normal -> "Standard Normal — Φ(x) and Φ⁻¹(p)"
    | DistFamily.ChiSquare ->
      sprintf "Chi-Square (df = %d) — regularized gamma CDF and bracketed Newton quantile" labParams.Df1
    | DistFamily.FisherF ->
      sprintf "Fisher F (d₁ = %d, d₂ = %d) — regularized beta CDF and inverse beta quantile" labParams.Df1 labParams.Df2

  let distTableRows =
    res.DistRows
    |> List.map (fun r ->
      [ sprintf "%.3f" r.Probability
        sprintf "%.8f" r.Quantile
        sprintf "%.12f" r.RoundTripCdf
        sprintf "%.2e" r.Residual
        sprintf "`%s`" r.QuantileBits ])

  let rngAndDistPanel =
    Exhibit.panelTree
      "sr-rng-dist-panel"
      "SplitMix64 streams & bit-exact statistical distributions"
      (sprintf
        "Top: first 6 draws from Fuaran.Compute.Elementary.Rng streams 0, 1, 2 for seed %d. Bottom: %s."
        labParams.Seed
        distTitle)
      [ (uiStack
          "sr-rng-dist-stack"
          10
          [ uiTable
              "sr-rng-table"
              [ "Draw"
                "Stream 0: Rng.next (64-bit hex)"
                "Stream 1: Rng.uniform53"
                "Stream 2: Rng.below 18" ]
              rngRows
            uiTable
              "sr-dist-table"
              [ "Probability p"
                "Quantile Q(p)"
                "Round-trip CDF(Q(p))"
                "|CDF(Q(p)) − p|"
                "IEEE-754 bits of Q(p)" ]
              distTableRows ]) ]

  Exhibit.shellTree
    "seeded-reproducibility"
    "Seeded Reproducibility Lab"
    "Stochastic-looking workflows do not have to drift across hosts or reloads. From one declared integer seed, this lab runs k-means++ clustering and bootstrap percentile confidence intervals through DataFrame.evalPipeline, previews indexed SplitMix64 streams from Fuaran.Compute.Elementary.Rng, evaluates bit-exact Normal, Chi-Square and Fisher-F quantiles from Fuaran.Compute.Distributions, and hashes the canonical output bytes with SHA-256."
    [ controlsPanel
      visualPanel
      rngAndDistPanel
      Exhibit.wireDrawerTree
        "sr-figure-wire"
        "The SVG figure, as the Drawing node the renderer drew"
        (CJson.encodeNode drawingNode)
      Exhibit.wireDrawerTree "sr-payload-wire" "The canonical compute payload hashed by SHA-256" res.CanonicalBytes ]
    [ Exhibit.Claim.Verified
        "K-Means++ clustering (Assignments, Centres, Summary with silhouette) and Bootstrap percentile confidence intervals execute directly in your browser via DataFrame.evalPipeline in Fuaran.Compute.DataFrame."
      Exhibit.Claim.Verified
        "All random draws come from Fuaran.Compute.Elementary.Rng (SplitMix64) and all distribution CDF/quantile values come from Fuaran.Compute.Distributions (Normal, ChiSquare, FisherF), with zero host Math.random or platform maths calls."
      Exhibit.Claim.Verified
        "The live SHA-256 digest hashes the canonical wire JSON of the pipelines, result tables, RNG streams and distribution quantiles via Fuaran.Core.Hash.sha256Hex; repeating a seed reproduces the exact 64-character digest, changing the seed changes it, and k > 18 surfaces a typed KMeansError refusal."
      Exhibit.Claim.Verified
        "Every button, badge, fact readout, verdict callout, table and SVG Drawing is authored as typed Fuaran.UI nodes rendered through Fuaran.UI.Renderer with zero raw Html controls and zero network egress."
      Exhibit.Claim.Limit
        "The inline dataset holds 18 observations so clustering and 50–400 bootstrap replicates replay interactively on every click; larger tables run the same pipeline algebra with higher CPU time."
      Exhibit.Claim.Limit
        "This zero-egress page proves replay determinism inside your browser runtime; cross-host bit parity against .NET is certified by the published compute packages' own conformance suites rather than by calling a remote .NET server." ]

open Fuaran.MVU
open Fuaran.UI.MVU

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain
    (fun _ -> modelAt defaultParams, [])
    (fun msg model -> update msg model, [])
    (fun _ -> Map.empty)
    (view >> TreeView.ofTree)

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
