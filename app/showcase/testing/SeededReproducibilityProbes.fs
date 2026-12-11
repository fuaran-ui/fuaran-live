module Fuaran.Showcase.Testing.SeededReproducibilityProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `SeededReproducibility.fs`.
//  Imported by `test/seededReproducibility.test.ts` from the Fable output.
// ============================================================================

module SR = Fuaran.Showcase.SeededReproducibility
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private parseDist (family: string) : SR.DistFamily =
  match family with
  | "ChiSquare" -> SR.DistFamily.ChiSquare
  | "FisherF" -> SR.DistFamily.FisherF
  | _ -> SR.DistFamily.Normal

let private paramsOf (seed: int) (k: int) (replicates: int) (alpha: float) : SR.LabParams =
  { SR.defaultParams with
      Seed = int64 seed
      K = k
      Replicates = replicates
      Alpha = alpha }

/// 64-character lowercase SHA-256 hex digest over the canonical compute payload.
let srFingerprint (seed: int) (k: int) (replicates: int) (alpha: float) : string =
  (SR.evaluate (paramsOf seed k replicates alpha)).Fingerprint

/// K-Means++ status and summary metrics:
///   Ok    -> `[| "ok"; k; iterations; withinSS; converged; silhouette; assignedCount; centreCount; sizeSum |]`
///   Error -> `[| "error"; refusalMessage |]`
let srKMeansSummary (seed: int) (k: int) : string array =
  let res = SR.evaluate { SR.defaultParams with Seed = int64 seed; K = k }

  match res.KMeans with
  | Ok km ->
    let sizeSum = km.Centres |> List.sumBy _.Size

    [| "ok"
       string km.Summary.K
       string km.Summary.Iterations
       sprintf "%.6f" km.Summary.WithinSS
       (if km.Summary.Converged then "true" else "false")
       sprintf "%.6f" km.Summary.Silhouette
       string km.Assignments.Length
       string km.Centres.Length
       string sizeSum |]
  | Error msg -> [| "error"; msg |]

/// Cluster assignment vector (length 18, 1-based cluster ids), or empty on refusal.
let srKMeansAssignments (seed: int) (k: int) : int array =
  let res = SR.evaluate { SR.defaultParams with Seed = int64 seed; K = k }

  match res.KMeans with
  | Ok km -> km.Assignments |> List.map _.Cluster |> List.toArray
  | Error _ -> [||]

/// Bootstrap summary flattened as 4 floats per aggregate (`mean_x`, `mean_y`, `mean_score`):
/// `[| estimate; stdError; lower; upper; ... |]`.
let srBootstrapSummary (seed: int) (replicates: int) (alpha: float) : float array =
  let res = SR.evaluate (paramsOf seed SR.defaultParams.K replicates alpha)

  match res.Bootstrap with
  | Ok(rows, _) ->
    rows
    |> List.collect (fun r -> [ r.Estimate; r.StdError; r.Lower; r.Upper ])
    |> List.toArray
  | Error _ -> [||]

/// Six 64-bit SplitMix64 hex words from stream 0 of `seed`.
let srRngWords (seed: int) : string array =
  SR.sampleRng (int64 seed) |> List.map _.WordHex |> List.toArray

/// Six `uniform53` draws in `[0, 1)` from stream 1 of `seed`.
let srRngUniforms (seed: int) : float array =
  SR.sampleRng (int64 seed) |> List.map _.Uniform53 |> List.toArray

/// Six `below 18` draws in `0 .. 17` from stream 2 of `seed`.
let srRngBelow (seed: int) : int array =
  SR.sampleRng (int64 seed) |> List.map _.Below18 |> List.toArray

/// Distribution round-trip probe for `Normal`, `ChiSquare`, or `FisherF`:
/// `[| maxCdfQuantileResidual; criticalQuantile975; medianQuantile |]`.
let srDistRoundTrip (family: string) (df1: int) (df2: int) : float array =
  let p =
    { SR.defaultParams with
        Dist = parseDist family
        Df1 = df1
        Df2 = df2
        Alpha = 0.05 }

  let res = SR.evaluate p
  let maxResidual = res.DistRows |> List.map _.Residual |> List.max
  let medianQ = SR.distQuantile p 0.50
  [| maxResidual; res.CriticalQuantile; medianQ |]

/// Canonical wire JSON of the pure-SVG `Drawing` node for `(seed, k)`.
let srFigureWire (seed: int) (k: int) : string =
  let res = SR.evaluate { SR.defaultParams with Seed = int64 seed; K = k }
  CJson.encodeNode (SR.figure res)

/// Canonical compute JSON bytes that feed the SHA-256 fingerprint.
let srCanonicalBytes (seed: int) (k: int) : string =
  (SR.evaluate { SR.defaultParams with Seed = int64 seed; K = k }).CanonicalBytes
