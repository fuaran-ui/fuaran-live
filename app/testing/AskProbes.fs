module Fuaran.Live.Testing.AskProbes

// ============================================================================
//  TEST-ONLY. The ask surface's flat answer builder.
//
//  Compiled into the playground project so the vitest suite can import it
//  from the Fable output, and imported by NOTHING in the app: it sits in
//  app/testing/ so that `Ask.fs` holds only what the playground runs.
// ============================================================================

open Fable.Core
open Fuaran.Live
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions

module Decode = Fuaran.UI.Ops.JsonDecode
module Elc = Fuaran.UI.OpStream.Abstractions.Elicitation
open Fuaran.Live.Ask

/// Flat headless wrapper: `stateJson` is a plain `{"<stateKey>": <scalar>}`
/// object standing in for the scoped store; the contract comes from the
/// envelope wire. Returns the canonical answer object JSON ("" on bad input).
let buildAnswerJsonFlat (stateJson: string) (envelopeWire: string) : string =
  match Elc.decodeEnvelope envelopeWire with
  | Error _ -> ""
  | Ok env ->
    match Json.parse stateJson with
    | Ok(JObj fields) ->
      let getState (key: string) : obj option =
        fields
        |> List.tryPick (fun (k, v) ->
          if k <> key then
            None
          else
            match v with
            | JStr s -> Some(box s)
            | JInt i -> Some(box (float i))
            | JFloat f -> Some(box f)
            | JBool b -> Some(box b)
            | _ -> None)

      buildAnswerJson getState env.Contract
    | _ -> ""

/// The ask table's description of a tree value space, addressed by plain
/// string (`""` for an unconstrained kind), so the suite can pin the one space
/// an elicitation does not normally carry.
let slotTreeSpaceText (kind: string) : string =
  spaceText (SlotTree(if kind = "" then None else Some kind))

/// The elicitation id each of `runs` fresh scripted-demo providers asks its
/// typed question under, driven turn by turn to the ask (in parallel, so the
/// pacing sleeps overlap). The page keys open questions by this id, so two
/// runs must not share one.
let demoAskIds (runs: int) : JS.Promise<string[]> =
  let request: Fuaran.Live.Ports.AgentRequest =
    { System = ""
      Messages = []
      Model = ""
      MaxTokens = 0
      Tools = [] }

  let askId (provider: Fuaran.Live.Ports.IAgenticProvider) : Async<string> =
    async {
      let mutable found = ""
      let mutable guard = 0

      while found = "" && guard < 20 do
        guard <- guard + 1
        let! outcome = provider.SendAgentic request

        match outcome with
        | Fuaran.Live.Ports.AgentOutcome.Ok(blocks, _, _) ->
          for b in blocks do
            match b with
            | Fuaran.Live.Ports.AgentContentBlock.ToolUse(_, "askUser", input) ->
              match Elc.decodeEnvelope (JS.JSON.stringify input) with
              | Ok env -> found <- env.ElicitationId
              | Error _ -> ()
            | _ -> ()
        | _ -> guard <- 20

      return found
    }

  [ for _ in 1..runs -> askId (Fuaran.Live.Demo.createProvider ()) ]
  |> Async.Parallel
  |> Async.StartAsPromise
