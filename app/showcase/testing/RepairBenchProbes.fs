module Fuaran.Showcase.Testing.RepairBenchProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `RepairBench.fs`.
//  Imported by `test/repairBench.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI.KindPolicy

module RB = Fuaran.Showcase.RepairBench
module Decode = Fuaran.UI.Ops.JsonDecode
module Repair = Fuaran.UI.Ops.Repair
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Return `(catalogueVersion, catalogueRepairIds)` directly from `Fuaran.UI.Ops.Repair`.
let rbCatalogueInfo () : int * string array =
  Repair.CatalogueVersion, Repair.RepairId.catalogue |> List.toArray

/// Ordered ids of all curated presets in `RepairBench.presets`.
let rbPresetIds () : string array =
  RB.presets |> List.map _.Id |> List.toArray

let private projectResult
  (res: RB.BenchResult)
  : string * string * string * string array * string * string =
  let strictStatus, strictCode =
    match res.Strict with
    | RB.StrictVerdict.Accepted _ -> "accepted", "DECODED"
    | RB.StrictVerdict.Refused err -> "refused", err.Code

  let repairStatus, applied, refusalReason, canonicalWire =
    match res.Repaired with
    | RB.RepairVerdict.RepairedAndDecoded(_, ids, _, wire) ->
      "repaired-decoded", List.toArray ids, "", wire
    | RB.RepairVerdict.RepairedButSchemaRefused(_, ids, schemaErr) ->
      "repaired-schema-refused", List.toArray ids, schemaErr.Code, ""
    | RB.RepairVerdict.NotRepairable reason ->
      "not-repairable", [||], reason, ""

  strictStatus, strictCode, repairStatus, applied, refusalReason, canonicalWire

/// Evaluate arbitrary wire text through `RepairBench.evaluate` and return
/// `(strictStatus, strictCode, repairStatus, appliedIds, refusalReason, canonicalWire)`.
let rbEvaluateText (input: string) : string * string * string * string array * string * string =
  RB.evaluate input |> projectResult

/// Evaluate a named preset from `RepairBench.presets` by id.
let rbEvaluatePreset (presetId: string) : string * string * string * string array * string * string =
  match RB.presetById presetId with
  | Some p -> rbEvaluateText p.Payload
  | None -> "missing", "UNKNOWN_PRESET", "missing", [||], "unknown-preset", ""

/// Verify that `Recovery.Lenient` agrees with `JsonDecode.repair` followed by
/// strict `JsonDecode.decodeNodeObj` on a named preset: returns
/// `(parityOk, lenientRecoveredIds)`.
let rbLenientParity (presetId: string) : bool * string array =
  match RB.presetById presetId with
  | None -> false, [||]
  | Some p ->
    let lenientPolicy = DecodePolicy.admitAll |> DecodePolicy.withRecovery Recovery.Lenient
    let lenientOutcome = Decode.decodeNodeObjWithOutcome lenientPolicy p.Payload
    let bench = RB.evaluate p.Payload

    let parityOk =
      match bench.Repaired, lenientOutcome.Result with
      | RB.RepairVerdict.RepairedAndDecoded(_, applied, _, wire), Ok lenientNode ->
        CJson.encodeNode lenientNode = wire && lenientOutcome.Recovered = applied
      | RB.RepairVerdict.RepairedButSchemaRefused(_, applied, schemaErr), Error lenientErr ->
        lenientErr.Code = schemaErr.Code && lenientOutcome.Recovered = applied
      | RB.RepairVerdict.NotRepairable _, Error _ -> List.isEmpty lenientOutcome.Recovered
      | _ -> false

    parityOk, List.toArray lenientOutcome.Recovered

/// Canonical wire JSON of the exhibit's own side-by-side comparison tree for a
/// named preset.
let rbComparisonTreeWire (presetId: string) : string =
  match RB.presetById presetId with
  | Some p -> RB.evaluate p.Payload |> RB.comparisonTree |> CJson.encodeNode
  | None -> ""
