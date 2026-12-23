module Fuaran.Showcase.Testing.ChartHandlesProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `ChartHandles.fs` (Phase 3262).
//  Imported by `test/chartHandlesExhibit.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

module CH = Fuaran.Showcase.ChartHandles
module Charts = Fuaran.UI.Charts
module Validate = Fuaran.UI.PreEmitValidate
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Validate the exhibit's content nodes via `PreEmitValidate.validate` (excluding
/// the shell's `<details>` wire-drawer disclosure chrome). Empty = 0 defects.
let chdValidateExhibit () : string array =
  let tree: Node<obj> = CH.buildExhibitTree ()

  match Validate.validate tree with
  | Ok() -> [||]
  | Error defects ->
    defects
    |> List.filter (fun d ->
      match d with
      | Validate.PreEmitDefect.InertControl("chd-wire", "Disclosure") -> false
      | _ -> true)
    |> List.map (sprintf "%A")
    |> List.toArray

/// Canonical wire JSON of the three chart nodes: `[| planWire; latencyWire; rolloutWire |]`.
let chdChartWires () : string array =
  let plan: Node<obj> = CH.buildPlanChartNode ()
  let lat: Node<obj> = CH.buildLatencyChartNode ()
  let roll: Node<obj> = CH.buildRolloutChartNode ()
  [| CJson.encodeNode plan; CJson.encodeNode lat; CJson.encodeNode roll |]

let private lowerChart (node: Node<obj>) : Result<DrawingSpec * string, string> =
  match node.Kind with
  | NodeKind.Chart spec ->
    match fst (BindingResolver.resolveRowsWithFields BindingResolver.empty spec.Source) with
    | BindingResolver.Resolved rows ->
      let rowList = Seq.toList rows

      match Charts.tryLower spec rowList with
      | Ok drawing ->
        let svg =
          Charts.renderSvg BindingResolver.empty (BindingResolver.resolveTextSource BindingResolver.empty) spec rowList

        Ok(drawing, svg)
      | Error refusal -> Error(Charts.describeRefusal refusal)
    | _ -> Error "source not resolved"
  | _ -> Error "not a Chart node"

/// Lower all three charts and report `[| "id|handleCount|scaleKinds|hasSvg" |]`.
let chdLowerSummary () : string array =
  let nodes: Node<obj> list =
    [ CH.buildPlanChartNode ()
      CH.buildLatencyChartNode ()
      CH.buildRolloutChartNode () ]

  nodes
  |> List.map (fun n ->
    match lowerChart n with
    | Ok(drawing, svg) ->
      let scaleKinds =
        drawing.Handles
        |> List.collect (fun h ->
          [ h.XScale |> Option.map (fun s -> sprintf "x:%A" s.Kind)
            h.YScale |> Option.map (fun s -> sprintf "y:%A" s.Kind) ]
          |> List.choose id)
        |> String.concat ","

      sprintf "%s|%d|%s|%b" n.Id drawing.Handles.Length scaleKinds (svg.Contains("<svg"))
    | Error err -> sprintf "%s|ERROR:%s" n.Id err)
  |> List.toArray
