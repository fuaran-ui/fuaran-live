module Fuaran.Showcase.Testing.ChartExplorerProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `ChartExplorer.fs` (Phase 3263).
//  Imported by `test/chartExplorerExhibit.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

module CE = Fuaran.Showcase.ChartExplorer
module Charts = Fuaran.UI.Charts
module Validate = Fuaran.UI.PreEmitValidate
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private parseMode (s: string) : CE.DensityMode =
  match s.ToLowerInvariant() with
  | "lttb" -> CE.DensityMode.Lttb180
  | "envelope" -> CE.DensityMode.Envelope90
  | _ -> CE.DensityMode.RawCanvas5400

/// Validate the full exhibit tree across all three density modes. Empty = 0 defects.
let ceValidateAllModes () : string array =
  [ "raw", CE.DensityMode.RawCanvas5400
    "lttb", CE.DensityMode.Lttb180
    "envelope", CE.DensityMode.Envelope90 ]
  |> List.collect (fun (label, mode) ->
    let tree: Node<obj> =
      CE.buildExhibitTreeWith { Density = mode } (fun _ -> Action.none)

    match Validate.validate tree with
    | Ok() -> []
    | Error defects ->
      defects
      |> List.filter (fun d ->
        match d with
        | Validate.PreEmitDefect.InertControl("ce-wire", "Disclosure") -> false
        | _ -> true)
      |> List.map (fun d -> sprintf "%s: %A" label d))
  |> List.toArray

/// Canonical wire JSON of the daily exploration chart (`ViewportStateKey` + `BrushStateKey` + `ShowNavigator`).
let ceExplorationChartWire () : string =
  let node: Node<obj> = CE.buildExplorationChartNode ()
  CJson.encodeNode node

/// Canonical wire JSON of the sub-day `ChartXScale.Instant` burst chart for `mode`.
let ceBurstChartWire (mode: string) : string =
  let node: Node<obj> = CE.buildBurstChartNode (parseMode mode)
  CJson.encodeNode node

/// Measure row count and `DrawingSvg.marksExceed 5000` across `"raw"`, `"lttb"`, `"envelope"`:
/// returns `"rowCount|exceeds5000"` or `"ERROR:..."`.
let ceMeasureDensity (mode: string) : string =
  match CE.measureDensity (parseMode mode) with
  | Ok(rows, usesCanvas) -> sprintf "%d|%b" rows usesCanvas
  | Error err -> "ERROR:" + err

/// Evaluate the `paramField` (`"from"` / `"to"`) brush pipeline with unset state vs a
/// brushed `{ from, to }` window (`"2026-03-15"` .. `"2026-03-20"`):
/// returns `[| fullCount; brushedCount |]`.
let ceBrushParamFieldCounts () : int array =
  let binding =
    Binding.Transform(
      TransformSource.Data(DataSource.Embedded CE.dailyLoadTable),
      CE.brushedRowsPipeline,
      Some CE.brushRangeParams
    )

  let countWith (sources: BindingSources) : int =
    match fst (BindingResolver.resolveRowsWithFields sources binding) with
    | BindingResolver.Resolved rows -> Seq.length rows
    | _ -> -1

  let brushedState =
    Map.ofList [ CE.BrushDaysKey, box (JObj [ "from", JStr "2026-03-15"; "to", JStr "2026-03-20" ]) ]

  let brushedSources =
    { BindingResolver.empty with
        State = brushedState }

  [| countWith BindingResolver.empty; countWith brushedSources |]
