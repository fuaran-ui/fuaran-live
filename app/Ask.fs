module Fuaran.Live.Ask

// ============================================================================
//  The askUser host surface – the presenting side of a §18 elicitation
//  (Phase 465) inside the playground's agent loop.
//
//  When the model calls the `askUser` tool, the loop mounts an ASK ROW at that
//  spot in the transcript: the DECODED envelope tree rendered live in its own
//  state scope (so its `Binding.State` keys can't collide with panels or other
//  asks), plus host chrome – a "Send typed answer" button that runs the real
//  §18.4 gate (`decodeAnswerJson` + `validateAnswer`), a Decline button, and
//  the envelope's own timeout counting down. A non-conforming answer is
//  refused IN PLACE with the actual typed error and never reaches the agent;
//  a conforming one resolves the elicitation as an `Answered` outcome the
//  loop threads back to the model as the tool result.
//
//  Mirrors the showcase's Typed Question page, with two pragmatic deltas for
//  a live loop: (1) the submit path is host chrome rather than a
//  wire-survivable commit action, because the MODEL authors the envelope and
//  should not have to know a host-private commit-key convention; (2) each ask
//  renders in a per-question scope (`StateStore.forScope`), the same
//  isolation the transcript's live panels use.
//
//  The page keys each question by a key of its own (`keyOf`: the run and the
//  transcript row the question mounts at), never by the elicitation id: that id
//  is the model's to write, and a model that writes one id twice would
//  otherwise have the second question draw into the first one's row and start
//  from its answer. The id the model wrote stays on the envelope, and the
//  outcome sent back carries it.
//
//  The row is a pure `Node` view over its record (Phase 2078): the countdown
//  and the refusal verdict live in the record, the clock is a message carrying
//  the run's epoch, and every act on the scoped store is an effect the page
//  runs. Only the question tree itself is drawn apart, in its own scope.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions

module Decode = Fuaran.UI.Ops.JsonDecode
module Elc = Fuaran.UI.OpStream.Abstractions.Elicitation

/// The page's own key for a question: the run that asked it and the ordinal of
/// the transcript row it mounts at, unique within a conversation whatever
/// elicitation id the model wrote.
let keyOf (run: int) (ord: int) : string = sprintf "%d-%d" run ord

/// One ask's host-side record: the page's key for it, the decoded envelope + its
/// canonical wire, the
/// resolution once the human (or the clock) provides one – `(kind, wire)` –
/// the seconds left on the envelope's clock (-1 when it declares none), and the
/// answer gate's refusal of the last attempt, if it refused one.
type AskRecord =
  { Key: string
    Envelope: ElicitationEnvelope
    Wire: string
    Outcome: (string * string) option
    Remaining: int
    Verdict: Decode.DecodeError option }

/// A fresh, unresolved record for a decoded envelope, under the page's `key`.
let opened (key: string) (env: ElicitationEnvelope) (wire: string) : AskRecord =
  { Key = key
    Envelope = env
    Wire = wire
    Outcome = None
    Remaining = env.TimeoutMs |> Option.map (fun ms -> ms / 1000) |> Option.defaultValue -1
    Verdict = None }

/// The renderer state scope an ask's tree lives in – per question, by the
/// page's key, so its `Binding.State` keys are isolated from the default store,
/// every panel, and every other ask, one that reuses an elicitation id
/// included (the same isolation `Panels.scopeId` gives panels).
let scopeId (key: string) : string = "ask/" + key

// ─── the answer builder (pure given a state getter) ─────────────────────────

/// §18.2 integer classification, identical to the codec's: a whole-valued
/// number within 32-bit signed range IS an integer.
let private wholeInt32 (f: float) : bool =
  f >= -2147483648.0 && f <= 2147483647.0 && f = floor f

/// Classify one committed state value as a canonical answer scalar, or `None`
/// to omit it (absent, empty string, NaN). A bool commits as "true"/"false" –
/// the contract's value-space vocabulary has no boolean, so a toggle-backed
/// field is declared as `enum ["true","false"]`.
let private classify (v: obj) : JVal option =
  if isNull v then
    None
  else
    match v with
    | :? string as s -> if s = "" then None else Some(JStr s)
    | :? bool as b -> Some(JStr(if b then "true" else "false"))
    | :? float as f ->
      if System.Double.IsNaN f then None
      elif wholeInt32 f then Some(JInt(int f))
      else Some(JFloat f)
    | _ -> None

/// Build the canonical answer object from the committed state, reading each
/// contract field's `stateKey` through `getState`. Pure given the getter –
/// headlessly testable; the row passes the ask's scoped store.
let buildAnswerJson (getState: string -> obj option) (contract: AnswerContract) : string =
  let entries =
    contract.Fields
    |> List.choose (fun f -> getState f.StateKey |> Option.bind classify |> Option.map (fun jv -> f.Name, jv))

  Canonical.write Rendering.CrossHost (JObj(List.sortBy fst entries))

// ─── display helpers ─────────────────────────────────────────────────────────

let spaceText (s: ValueSpace) : string =
  match s with
  | IntRange(lo, hi) -> sprintf "integer %d–%d" lo hi
  | FloatRange(lo, hi) -> sprintf "number %s–%s" (string lo) (string hi)
  | StringLen(lo, hi) -> sprintf "string, %d–%d chars" lo hi
  | Enum values -> "one of " + String.concat " | " values
  | AnyString -> "any string"
  // The tree space (a capability space) is not one an elicitation normally carries;
  // the arm keeps the match total, so the ask table never fails on a contract that does.
  | SlotTree(Some kind) -> sprintf "a %s subtree" kind
  | SlotTree None -> "a subtree"
  | Document(Some name) -> sprintf "a %s document" name
  | Document None -> "a JSON document"

let outcomeKindName (o: ElicitationOutcome) : string =
  match o with
  | ElicitationOutcome.Answered _ -> "Answered"
  | ElicitationOutcome.Declined -> "Declined"
  | ElicitationOutcome.TimedOut -> "TimedOut"
  | ElicitationOutcome.Superseded _ -> "Superseded"

// ─── the ask row ─────────────────────────────────────────────────────────────

/// The write-back substrate for ask trees: routes the decoded controls' value
/// write-backs into this ask's scoped store, which `submit` reads to build the
/// answer. Lazy so importing this module headlessly (testing/AskProbes.fs does)
/// never touches the browser.
///
/// Deny-by-default is deliberate here, and this host wants no policy of its own.
/// The write-back is a tree-originated State write rather than a dispatched
/// action, so it never meets the gate — the question's controls stay fully live
/// under a runtime that refuses everything. Nothing in the ask flow needs a
/// dispatched action at all: `Send typed answer` and `Decline` are host chrome
/// below, and the answer is built by reading the scoped store directly.
///
/// So a model-emitted `Action.SetState` inside an ask tree IS refused, and that
/// is the point rather than a capability lost. An ask is a contract-bound
/// question whose answer must come from the person answering it; a tree that
/// could write its own answer keys would let the asker pre-fill the reply it
/// wanted. (Model-emitted panels take the opposite posture, for the opposite
/// reason — see `panelRuntime`: a panel is an app whose interactivity is the
/// whole product.) A refusal surfaces on the Warn channel as
/// `dispatch denied by policy gate: SetState(<key>)`; do not "repair" it to
/// `createPermissive`.
let runtime = lazy (BrowserRuntime.create (): Runtime.IFuaranRuntime)


// ─── the row's messages, update and effects ──────────────────────────────────

/// Every message and effect names its ask by the page's key (`keyOf`).
[<RequireQualifiedAccess>]
type Msg =
  /// One second of an ask's clock, stamped with the epoch it was started in.
  | Tick of key: string * epoch: int
  /// The person pressed "Send typed answer".
  | Send of key: string
  /// The person pressed "Decline".
  | Decline of key: string
  /// The answer gate refused the composed answer.
  | Refused of key: string * error: Decode.DecodeError
  /// Something wrote into the ask's scoped store; the page redraws the row.
  | Written of key: string

/// What the page does for the row. `Resolve` settles the elicitation;
/// `Gate` runs the answer gate over the ask's scoped store; `ScheduleTick`
/// sends the next `Tick` a second from now.
[<RequireQualifiedAccess>]
type Effect =
  | Resolve of key: string * outcome: ElicitationOutcome
  | Gate of record: AskRecord
  | ScheduleTick of key: string * epoch: int

/// The effects that start a freshly opened ask: its clock, when it has one.
let start (epoch: int) (record: AskRecord) : Effect list =
  if record.Remaining > 0 then
    [ Effect.ScheduleTick(record.Key, epoch) ]
  elif record.Remaining = 0 then
    [ Effect.Resolve(record.Key, ElicitationOutcome.TimedOut) ]
  else
    []

/// Fold a row message. `epoch` is the page's current run epoch: a tick from an
/// earlier one — a cleared conversation — is dropped, and so is a tick for an
/// ask that is resolved or no longer held, so the clock stops with the ask.
let update (epoch: int) (msg: Msg) (asks: Map<string, AskRecord>) : Map<string, AskRecord> * Effect list =
  let unresolved (key: string) =
    Map.tryFind key asks |> Option.filter (fun r -> r.Outcome.IsNone)

  match msg with
  | Msg.Tick(id, stamped) ->
    match unresolved id with
    | Some record when stamped = epoch && record.Remaining > 0 ->
      let left = record.Remaining - 1

      Map.add id { record with Remaining = left } asks,
      (if left = 0 then
         [ Effect.Resolve(id, ElicitationOutcome.TimedOut) ]
       else
         [ Effect.ScheduleTick(id, epoch) ])
    | _ -> asks, []
  | Msg.Send id ->
    match unresolved id with
    | Some record -> asks, [ Effect.Gate record ]
    | None -> asks, []
  | Msg.Decline id ->
    match unresolved id with
    | Some record -> Map.add id { record with Verdict = None } asks, [ Effect.Resolve(id, ElicitationOutcome.Declined) ]
    | None -> asks, []
  | Msg.Refused(id, error) ->
    match unresolved id with
    | Some record -> Map.add id { record with Verdict = Some error } asks, []
    | None -> asks, []
  | Msg.Written _ -> asks, []

// ─── the effects' own work: the ask's scoped store ───────────────────────────

/// Seed the ask's scoped store from the envelope's declared default (§18.1), so
/// what the form SHOWS is what an untouched submit sends.
let seed (record: AskRecord) : unit =
  let env = record.Envelope

  match env.Default with
  | Some d ->
    let scoped = StateStore.forScope (scopeId record.Key)

    for f in env.Contract.Fields do
      match Map.tryFind f.Name d with
      | Some(AnswerValue.Int i) -> scoped.Set(f.StateKey, box (float i))
      | Some(AnswerValue.Float value) -> scoped.Set(f.StateKey, box value)
      | Some(AnswerValue.Str s) -> scoped.Set(f.StateKey, box s)
      | None -> ()
  | None -> ()

/// Listen for writes into the ask's scoped store (the write-back liveness).
/// Returns the function that stops listening.
let watch (key: string) (onWrite: unit -> unit) : unit -> unit =
  (StateStore.forScope (scopeId key)).Subscribe onWrite

/// The §18.4 answer gate over the ask's committed values: the canonical answer
/// object, decoded and validated against the declared contract.
let gate (record: AskRecord) : Result<ElicitationOutcome, Decode.DecodeError> =
  let scoped = StateStore.forScope (scopeId record.Key)
  let json = buildAnswerJson scoped.Get record.Envelope.Contract

  Elc.decodeAnswerJson json
  |> Result.bind (fun answer ->
    Elc.validateAnswer record.Envelope.Contract answer
    |> Result.map (fun () -> ElicitationOutcome.Answered answer))

// ─── the row's view ──────────────────────────────────────────────────────────

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Children = children }

/// The row's head: what it is, which elicitation, and where it stands.
let head (record: AskRecord) : Node<Msg> =
  let id = record.Key

  let status, tone =
    match record.Outcome with
    | Some(kind, _) ->
      "resolved · " + kind,
      (if kind = "Answered" then
         ToneVariant.Success
       else
         ToneVariant.Default)
    | None when record.Remaining >= 0 ->
      sprintf "awaiting your answer · times out in %ds" record.Remaining, ToneVariant.Info
    | None -> "awaiting your answer", ToneVariant.Info

  row
    ("fl-ask-head-" + id)
    [ Fuaran.text ("fl-ask-title-" + id) "❓ The agent asks – typed answer"
      Fuaran.text ("fl-ask-id-" + id) ("#" + record.Envelope.ElicitationId)
      |> Node.withRole StyleRole.Data
      Fuaran.badge ("fl-ask-status-" + id) { Label = TextSource.Literal status }
      |> Node.withTone tone ]

/// Below the question: the gate's refusal, the answer controls while the ask is
/// open, and the contract the answer is held to.
let foot (record: AskRecord) : Node<Msg> =
  let env = record.Envelope
  let id = record.Key

  Fuaran.box
    ("fl-ask-foot-" + id)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Children =
          [ match record.Verdict with
            | Some e when record.Outcome.IsNone ->
              row
                ("fl-ask-refusal-" + id)
                [ Fuaran.text ("fl-ask-refusal-mark-" + id) "⛔ refused"
                  Fuaran.text ("fl-ask-refusal-code-" + id) e.Code |> Node.withRole StyleRole.Data
                  Fuaran.text ("fl-ask-refusal-path-" + id) e.Path |> Node.withRole StyleRole.Data
                  Fuaran.text ("fl-ask-refusal-detail-" + id) e.Message ]
              |> Node.withTone ToneVariant.Critical
            | _ -> ()
            if record.Outcome.IsNone then
              row
                ("fl-ask-chrome-" + id)
                [ Fuaran.primaryButton
                    ("fl-ask-send-" + id)
                    { Defaults.button<Msg> with
                        Label = TextSource.Literal "Send typed answer"
                        Tooltip =
                          Some(
                            TextSource.Literal
                              "Runs the answer gate: your committed values become one canonical answer object, validated against the declared contract. Non-conforming answers are refused here and never reach the agent."
                          )
                        OnClick = Action.dispatch (Msg.Send id) }
                  Fuaran.secondaryButton
                    ("fl-ask-decline-" + id)
                    { Defaults.button<Msg> with
                        Label = TextSource.Literal "Decline"
                        Tooltip =
                          Some(
                            TextSource.Literal
                              "Resolve as Declined – a first-class typed outcome; the agent proceeds without your answer."
                          )
                        OnClick = Action.dispatch (Msg.Decline id) } ]
            Fuaran.disclosure
              ("fl-ask-drawer-" + id)
              { Defaults.disclosure<Msg> with
                  // The browser holds this drawer's open flag: nothing on the page
                  // reads it, and its body is a small table.
                  Open = Binding.Static None
                  Heading = TextSource.Literal "The answer contract – what the agent will hold your answer to"
                  Children =
                    [ Fuaran.table
                        ("fl-ask-contract-" + id)
                        { Defaults.table<Msg> with
                            Headers =
                              [ TextSource.Literal "field"
                                TextSource.Literal "space"
                                TextSource.Literal "required" ]
                            Rows =
                              [ for f in env.Contract.Fields ->
                                  [ TextSource.Literal f.Name
                                    TextSource.Literal(spaceText f.Space)
                                    TextSource.Literal(if f.Required then "yes" else "no") ] ] }
                      match record.Outcome with
                      | Some(_, wire) -> Fuaran.codeBlock ("fl-ask-wire-" + id) "json" wire
                      | None -> () ] } ] }
