module Fuaran.Showcase.Testing.DragTheCurveProbes

// ============================================================================
//  TEST-ONLY. The headless surface of the drag-the-curve page (Phase 2761).
//
//  Imported by test/dragTheCurve.test.ts from the Fable output and by nothing
//  in the app. Knot lists cross as JSON text (`[[x, y], …]`) and methods as
//  their wire tokens; everything the suite compares crosses as canonical bytes
//  or as plain `x|y` lines.
// ============================================================================

open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module DC = Fuaran.Showcase.DragTheCurve

let private methodOf (token: string) : CurveMethod =
  match token with
  | "linear" -> CurveMethod.Linear
  | "step" -> CurveMethod.Step
  | "monotoneCubic" -> CurveMethod.MonotoneCubic
  | other -> failwithf "no method %s" other

let private knotsOf (json: string) : (float * float) list =
  match Canonical.read json with
  | Ok j ->
    match HostPrelude.Knots.read j with
    | Ok knots -> knots
    | Error e -> failwith e
  | Error e -> failwithf "not JSON: %A" e

let private cellText (row: Row) (field: string) : string =
  match Map.tryFind field row with
  | Some v -> string v
  | None -> "absent"

/// The method tokens, in the page's order.
let methodTokens: string array = [| "linear"; "step"; "monotoneCubic" |]

/// The starting knots, as the bytes the control holds.
let initialKnotBytes: string = DC.knotBytes DC.initialKnots

/// The scales, as `min|max`.
let sunScale: string = sprintf "%g|%g" DC.sunScale.Min DC.sunScale.Max
let yieldScale: string = sprintf "%g|%g" DC.yieldScale.Min DC.yieldScale.Max

/// The pipeline read at each knot's own x under `knots`: one `knotY|curve`
/// line per knot, each figure in its shortest round-trip form, else
/// `error:<the pipeline's refusal>`.
let atKnots (token: string) (knots: string) : string =
  match DC.atKnotsRows (methodOf token) (knotsOf knots) with
  | Ok rows ->
    rows
    |> List.map (fun r -> cellText r "knot_y" + "|" + cellText r "curve" + "|" + cellText r "equal")
    |> String.concat "\n"
  | Error e -> "error:" + e

/// The beds scored under `knots`: one `bed|sun|area|kg_per_m2|kg` line each,
/// else `error:<the pipeline's refusal>`.
let scored (token: string) (knots: string) : string =
  match DC.scoredRows (methodOf token) (knotsOf knots) with
  | Ok rows ->
    rows
    |> List.map (fun r ->
      [ "bed"; "sun"; "area"; "kg_per_m2"; "kg" ]
      |> List.map (cellText r)
      |> String.concat "|")
    |> String.concat "\n"
  | Error e -> "error:" + e

/// The page's demonstration move under `knots`: what was asked for, what the
/// knot rule says about it, what the control wrote, and what the rule says
/// about that, as four lines.
let push (knots: string) : string =
  let k = knotsOf knots
  let wanted = DC.unclamped k
  let wrote = DC.clamped k

  [ DC.knotBytes wanted
    DC.ruleWords wanted |> Option.defaultValue "holds"
    DC.knotBytes wrote
    DC.ruleWords wrote |> Option.defaultValue "holds" ]
  |> String.concat "\n"

/// Any move of knot `k` to `(x, y)` under `knots`, as the control's clamp
/// writes it, in canonical bytes.
let moveTo (knots: string) (k: int) (x: float) (y: float) : string =
  DC.knotBytes (Fuaran.UI.Renderer.CurveModel.moveTo DC.sunScale DC.yieldScale (knotsOf knots) k (x, y))

/// What the knot rule says about `knots`, else `holds`.
let rule (knots: string) : string =
  DC.ruleWords (knotsOf knots) |> Option.defaultValue "holds"

/// The tree for one method, as canonical wire.
let deskWire (token: string) : string =
  CJson.encodeNode (DC.desk (methodOf token))

/// The pipeline panel's three step lists, in words: `table`, `total` and
/// `chart`, each a line per step.
let pipelineWords (token: string) : string =
  let m = methodOf token

  [ "table", DC.scoring m; "total", DC.totalSteps m; "chart", DC.chartSteps m ]
  |> List.collect (fun (name, steps) -> steps |> List.map (fun s -> name + ": " + DC.stepWords s))
  |> String.concat "\n"

/// The table's pipeline as the panel shows it, in canonical bytes.
let pipelineBytes (token: string) : string =
  DC.pipelineBytes (DC.scoring (methodOf token))

/// Whether the shown bytes decode back to exactly the steps the table runs.
let pipelineRoundTrips (token: string) : bool =
  let m = methodOf token

  match Fuaran.Compute.DataFrameCodec.decodePipeline (DC.pipelineBytes (DC.scoring m)) with
  | Ok steps -> steps = DC.scoring m
  | Error _ -> false

/// The parameter names the scoring pipeline reads.
let scoringParams (token: string) : string array =
  Fuaran.Compute.Transform.paramsOf (DC.scoring (methodOf token)) |> Array.ofList
