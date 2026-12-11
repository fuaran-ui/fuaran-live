module Fuaran.Showcase.Testing.GitForPipelinesProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `GitForPipelines.fs`.
//  Imported by `test/gitForPipelines.test.ts` from the Fable output.
// ============================================================================

open Fuaran.Core
open Fuaran.Compute

module GP = Fuaran.Showcase.GitForPipelines
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private tableRowsAsPipes (tbl: Fuaran.Core.Table) : string array =
  let names = Fuaran.Core.Table.columnNames tbl
  let cols = names |> List.choose (fun n -> Fuaran.Core.Table.tryColumn n tbl)
  let n = Fuaran.Core.Table.rowCount tbl

  [| for i in 0 .. n - 1 ->
       cols
       |> List.map (fun c -> DataFrame.cellString (Fuaran.Core.Column.cell i c))
       |> String.concat "|" |]

/// Initial lifted pipeline summary:
/// `[| stepCount; pipelineHash; contentAddress; liftLowerOk; rowCount; chainOk; replayMatchesTip |]`.
let gfpInitialSummary () : string array =
  let s = GP.initialSession ()
  let lowered = PipelineTree.lower s.Tree
  let liftLowerOk = lowered = GP.basePipeline

  let rowCount =
    match GP.evaluateTree s.Tree with
    | Ok tbl -> Fuaran.Core.Table.rowCount tbl
    | Error _ -> -1

  let chainOk, replayOk, replayMatches, _ = GP.verifySession s

  [| string s.Tree.Children.Length
     PipelineTree.pipelineHash s.Tree
     PipelineTree.contentAddress s.Tree
     (if liftLowerOk then "ok" else "mismatch")
     string rowCount
     (if chainOk then "ok" else "fault")
     (if replayOk && replayMatches then "ok" else "fault") |]

/// Evaluated rows of the base pipeline as `region|total_net|order_count`.
let gfpEvaluatedRows () : string array =
  match GP.evaluateTree GP.baseTree with
  | Ok tbl -> tableRowsAsPipes tbl
  | Error err -> [| "error:" + DataFrame.errorString err |]

/// Exercise structural edits (`UpdateNode`, `insertAfter`, `ReorderChildren`, `RemoveNode`,
/// atomic `applyScript`), time-travel replay cursor, and SHA-256 chain verification:
/// `[| tightenedRows; insertedStepCount; swappedSameRows; atomicCapRows; cursorBackSteps; finalChainOk; finalReplayOk |]`.
let gfpEditLifecycle () : string array =
  let s0 = GP.initialSession ()
  let baseRows = gfpEvaluatedRows ()

  // 1. UpdateNode: tighten filter from units >= 10 to units >= 20
  let s1 = GP.adjustFilterThreshold 10 s0

  let tightenedEastTotal =
    match GP.evaluateTree s1.Tree with
    | Ok tbl ->
      let rows = tableRowsAsPipes tbl
      if rows.Length > 0 then rows.[0] else "empty"
    | Error err -> "error:" + DataFrame.errorString err

  // 2. PipelineTree.insertAfter: insert Filter(net_revenue >= 75) right after Derive
  let s2 = GP.insertNetRevenueFilter 75.0 s0
  let insertedCount = s2.Tree.Children.Length

  // 3. ReorderChildren: swap Filter and Derive (valid reorder -> same evaluated output)
  let s3 = GP.swapFilterAndDerive s0

  let swappedRowsMatch =
    match GP.evaluateTree s3.Tree with
    | Ok tbl -> tableRowsAsPipes tbl = baseRows
    | Error _ -> false

  // 4. Atomic applyScript: tighten units >= 20 + insertAfter Limit 2
  let s4 = GP.applyAtomicTightenAndCap s0

  let atomicCapRows =
    match GP.evaluateTree s4.Tree with
    | Ok tbl -> Fuaran.Core.Table.rowCount tbl
    | Error _ -> -1

  // 5. RemoveNode on Sort step + OpStream time-travel back to base
  let sortId = s4.Tree.Children.[3].Id
  let s5 = GP.removeStep sortId s4
  let sBack = GP.jumpToBase s5
  let viewedBack = GP.viewedTree sBack
  let backMatchesBase = PipelineTree.contentAddress viewedBack = PipelineTree.contentAddress GP.baseTree

  let chainOk, replayOk, replayMatches, _ = GP.verifySession s5

  [| tightenedEastTotal
     string insertedCount
     (if swappedRowsMatch then "same" else "different")
     string atomicCapRows
     (if backMatchesBase then "ok" else "mismatch")
     (if chainOk then "ok" else "fault")
     (if replayOk && replayMatches then "ok" else "fault") |]

/// Exercise one-click sabotage (`ReorderChildren` moving `Derive` after `GroupBy`),
/// `RemoveNode` on `Derive`, and atomic `applyScript` rollback on a partially valid batch:
/// `[| sabotageRefusal; offendingStepId; missingColumn; stateUnchanged; removeDeriveRefusal; batchRollbackRefusal |]`.
let gfpSabotageRefusal () : string array =
  let s0 = GP.initialSession ()
  let beforeHash = PipelineTree.pipelineHash s0.Tree
  let beforeAddr = PipelineTree.contentAddress s0.Tree
  let beforeLen = s0.Records.Length
  let deriveId = s0.Tree.Children.[1].Id
  let groupById = s0.Tree.Children.[2].Id

  // 1. One-click sabotage: move Derive after GroupBy
  let sSab = GP.sabotageDeriveAfterConsumer s0

  let sabText, offendingStep, missingCol =
    match sSab.LastRefusal with
    | Some(PipelineEditRefusal.UnknownColumn(stepId, col, _) as refusal) ->
      GP.formatRefusal refusal, stepId, col
    | Some other -> GP.formatRefusal other, "", ""
    | None -> "none", "", ""

  let stateUnchanged =
    PipelineTree.pipelineHash sSab.Tree = beforeHash
    && PipelineTree.contentAddress sSab.Tree = beforeAddr
    && sSab.Records.Length = beforeLen
    && offendingStep = groupById

  // 2. RemoveNode on Derive while GroupBy reads net_revenue
  let sRem = GP.removeStep deriveId s0

  let removeRefusal =
    match sRem.LastRefusal with
    | Some r -> GP.formatRefusal r
    | None -> "none"

  // 3. Atomic applyScript rollback: op 1 valid (UpdateNode filter), op 2 invalid (RemoveNode derive)
  let filterId = s0.Tree.Children.[0].Id
  let validUpdate = UpdateNode(PipelineTree.step filterId (GP.unitsFilterStep 25))
  let invalidRemove = RemoveNode deriveId

  let batchRollback =
    match PipelineTree.applyScript GP.context [ validUpdate; invalidRemove ] s0.Tree with
    | Error r -> GP.formatRefusal r
    | Ok _ -> "unexpected-ok"

  [| sabText
     offendingStep
     missingCol
     (if stateUnchanged then "unchanged" else "mutated")
     removeRefusal
     batchRollback |]

/// Exercise `PipelineTree.derive`, `PipelineTree.footprint`, `Ops.independent`,
/// and `pipelineHash` (id-agnostic) vs `contentAddress` (id-sensitive):
/// `[| derivedOpCount; deriveRoundTripOk; disjointIndep; structuralIndep; samePipelineHashDiffAddr |]`.
let gfpDeriveAndFootprint () : string array =
  let s0 = GP.initialSession ()
  let sEdited = s0 |> GP.adjustFilterThreshold 10 |> GP.insertLimitTail 2

  let derivedCount, roundTripOk =
    match GP.deriveFromBase sEdited.Tree with
    | Ok ops ->
      let rtOk =
        match PipelineTree.applyScript GP.context ops GP.baseTree with
        | Ok rebuilt ->
          PipelineTree.contentAddress rebuilt = PipelineTree.contentAddress sEdited.Tree
          && PipelineTree.pipelineHash rebuilt = PipelineTree.pipelineHash sEdited.Tree
        | Error _ -> false

      ops.Length, rtOk
    | Error _ -> -1, false

  let disjointIndep, structuralIndep, fpFilter, fpReorder = GP.branchFootprintCheck ()
  let fpNonEmpty = not (Set.isEmpty fpFilter.ContentWrites) && Set.contains PipelineTree.rootId fpReorder.StructureWrites

  // Two trees with identical lowered `Transform list` but different step ids share
  // `pipelineHash` while carrying distinct `contentAddress` digests.
  let altTree =
    { PipelineTree.empty with
        Children = GP.basePipeline |> List.mapi (fun i t -> PipelineTree.step (sprintf "alt-%d" i) t) }

  let samePipeHashDiffAddr =
    PipelineTree.pipelineHash altTree = PipelineTree.pipelineHash GP.baseTree
    && PipelineTree.contentAddress altTree <> PipelineTree.contentAddress GP.baseTree

  [| string derivedCount
     (if roundTripOk then "ok" else "mismatch")
     (if disjointIndep && fpNonEmpty then "true" else "false")
     (if structuralIndep then "true" else "false")
     (if samePipeHashDiffAddr then "ok" else "mismatch") |]

/// Canonical wire JSON of the base `PipelineTree`.
let gfpTreeWire () : string = PipelineTreeWire.encode GP.baseTree

/// Verify `PipelineTreeWire.encode` -> `PipelineTreeWire.decode` lossless round-trip.
let gfpTreeWireRoundTrip () : string =
  let wire = PipelineTreeWire.encode GP.baseTree

  match PipelineTreeWire.decode wire with
  | Ok decoded ->
    if
      PipelineTree.contentAddress decoded = PipelineTree.contentAddress GP.baseTree
      && PipelineTree.pipelineHash decoded = PipelineTree.pipelineHash GP.baseTree
    then
      "ok"
    else
      "mismatch"
  | Error msg -> "error:" + msg

/// Verify `PipelineTreeCodec.encodeScript` -> `PipelineTreeCodec.decodeScript` round-trip
/// over a derived op script.
let gfpScriptWireRoundTrip () : string =
  let sEdited = GP.initialSession () |> GP.adjustFilterThreshold 10 |> GP.insertLimitTail 2

  match GP.deriveFromBase sEdited.Tree with
  | Error rej -> "derive-error:" + Rejection.code rej
  | Ok ops ->
    let wire = PipelineTreeCodec.encodeScript ops

    match PipelineTreeCodec.decodeScript wire with
    | Error msg -> "decode-error:" + msg
    | Ok decodedOps ->
      match PipelineTree.applyScript GP.context decodedOps GP.baseTree with
      | Ok rebuilt when PipelineTree.contentAddress rebuilt = PipelineTree.contentAddress sEdited.Tree -> "ok"
      | Ok _ -> "mismatch"
      | Error ref -> "apply-error:" + GP.formatRefusal ref

/// Canonical wire JSON of the pure-`Fuaran.UI` readout node.
let gfpReadoutNodeWire () : string = CJson.encodeNode (GP.readoutNode GP.baseTree)
