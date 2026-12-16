module Fuaran.Showcase.TypedQuestion

// ============================================================================
//  The Typed Question – an agent asks AS a live form and gets back a typed,
//  contract-checked answer, never prose. Pillar: "the machine can see the UI"
//  (its conversational face – WIRE_FORMAT.md §18, the elicitation envelope).
//
//  The whole exchange is wire data, end to end, through the SHIPPED codec
//  (`Fuaran.UI.OpStream.Abstractions.Elicitation` – the same module certified
//  against the shared wire-format-fixtures corpus):
//
//    1. The page ENCODES a real elicitation envelope – a question tree + a
//       declared answer contract + a default + a timeout – to canonical bytes,
//       then DECODES those bytes back and renders the DECODED artefact. What
//       you fill in is what arrived on the wire, not an F# object that never
//       left the page.
//    2. No closure crossed the wire: the form's inputs are bound to state keys
//       (`Binding.State`), and even the submit button is data – a
//       wire-survivable `Action.SetState`. The page, playing the presenting
//       host, presents the decoded form with its own draft under those keys
//       and its own submit, so the values live in the page's model.
//    3. Submitting runs the real §18.4 gate: the draft becomes a
//       canonical answer object, `decodeAnswerJson` types it, and
//       `validateAnswer` checks it against the contract. A conforming answer
//       becomes an `Answered` outcome envelope; a non-conforming one is
//       refused with the actual typed error – it never reaches the agent.
//    4. The outcome set is closed: Answered / Declined / TimedOut / Superseded,
//       each shown as its real canonical outcome bytes. `timeoutMs` is data –
//       the PAGE's clock (the presenting host) dispatches TimedOut, per spec.
//
//  Honest scope: the private resolution runtime (policy gate, journal, broker)
//  is a host-side concern; this page plays the presenting host in-tab. The
//  envelope/outcome/answer codecs and every refusal shown are the shipped,
//  fixture-certified implementations running under Fable in the browser.
// ============================================================================

open Fable.Core
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU
open Fuaran.UI.OpStream.Abstractions

module Decode = Fuaran.UI.Ops.JsonDecode
module Elc = Fuaran.UI.OpStream.Abstractions.Elicitation

// ─── The state keys (the contract's stateKeys – one namespace, tq-prefixed) ──

let private canaryKey = "tq-canary"
let private envKey = "tq-environment"
let private noteKey = "tq-note"

/// The question as authored submits by a wire-survivable state write and is
/// frozen by a state-bound `Disabled` slot – both pure data on the wire. The
/// page presents it with its own submit and freeze (see `present`).
let private commitKey = "tq-commit"

let private frozenKey (round: int) : string = sprintf "tq-frozen-%d" round

let private envelopeId (round: int) : string = sprintf "elc-deploy-%d" round

// ─── The question, AS a Fuaran tree (everything on it rides the wire) ────────

let private askTree (round: int) : Node<obj> =
  let heading, intro =
    if round = 1 then
      "Deploy decision – build 2117",
      "_The agent says:_ I'm ready to roll out **build 2117**. Set the parameters and send – I read the **typed** answer, never your prose."
    else
      "Re-asked – production caps the canary at 25%",
      "_The agent says:_ Policy tightened while you were deciding – I've **superseded** my first question with this one. Same form, **stricter contract**: the canary space is now `1–25`. Your draft carried over."

  Fuaran.card
    (sprintf "ask-card-%d" round)
    { Defaults.card with
        Heading = Some(TextSource.Literal heading)
        Children =
          [ Fuaran.markdown (sprintf "ask-intro-%d" round) intro
            Fuaran.form
              "ask-deploy"
              { Defaults.form with
                  Fields =
                    [ { Id = "tq-canary-field"
                        Label = TextSource.Literal "Canary share (%)"
                        Kind = FormFieldKind.numberDeclarative (Binding.State(canaryKey, Some 10.0))
                        Required = true
                        Help =
                          Some(TextSource.Literal "A whole percentage. Try 12.5 – the contract says integers only.")
                        Rule = None
                        Affordance = None }
                      { Id = "tq-env-field"
                        Label = TextSource.Literal "Environment"
                        Kind =
                          FormFieldKind.choiceDeclarative
                            (Binding.Static(
                              Some
                                [ { Value = "staging"
                                    Label = TextSource.Literal "Staging" }
                                  { Value = "production"
                                    Label = TextSource.Literal "Production" } ]
                            ))
                            (Binding.State(envKey, Some "staging"))
                        Required = true
                        Help = None
                        Rule = None
                        Affordance = None }
                      { Id = "tq-note-field"
                        Label = TextSource.Literal "Note for the log"
                        Kind = FormFieldKind.textDeclarative (Binding.State(noteKey, Some ""))
                        Required = false
                        Help = Some(TextSource.Literal "Optional – up to 120 characters.")
                        Rule = None
                        Affordance = None } ]
                  OnSubmit = Action.SetState(commitKey, Some(JStr(envelopeId round)), None)
                  SubmitLabel = TextSource.Literal "Send the typed answer"
                  Disabled = Some(Binding.State(frozenKey round, Some false)) } ] }

// ─── The answer contract (which state entries ARE the answer, typed) ─────────

let private contractFor (round: int) : AnswerContract =
  let canaryMax = if round = 1 then 50 else 25

  { Fields =
      [ { Name = "canary"
          NodeId = NodeId "ask-deploy"
          StateKey = canaryKey
          Space = IntRange(1, canaryMax)
          Required = true }
        { Name = "environment"
          NodeId = NodeId "ask-deploy"
          StateKey = envKey
          Space = Enum [ "staging"; "production" ]
          Required = true }
        { Name = "note"
          NodeId = NodeId "ask-deploy"
          StateKey = noteKey
          Space = StringLen(0, 120)
          Required = false } ] }

let private timeoutSeconds = 120

let private envelopeFor (round: int) : ElicitationEnvelope =
  { ElicitationId = envelopeId round
    Tree = askTree round
    Contract = contractFor round
    TimeoutMs = Some(timeoutSeconds * 1000)
    Default = Some(Map [ "canary", AnswerValue.Int 10; "environment", AnswerValue.Str "staging" ]) }

// ─── Encode → decode: the page renders the DECODED artefact ─────────────────

type private Round =
  { Index: int
    Wire: string
    Envelope: ElicitationEnvelope }

let private mkRound (round: int) : Result<Round, Decode.DecodeError> =
  Elc.encodeEnvelope (envelopeFor round)
  |> Result.bind (fun wire ->
    Elc.decodeEnvelope wire
    |> Result.map (fun env ->
      { Index = round
        Wire = wire
        Envelope = env }))

let private roundsResult: Result<Round list, Decode.DecodeError> =
  match mkRound 1, mkRound 2 with
  | Ok a, Ok b -> Ok [ a; b ]
  | Error e, _
  | _, Error e -> Error e


// ─── The presenting host's answer capture ────────────────────────────────────
//  Committed state → one canonical answer object. Classification is by VALUE
//  (§18.2): a whole-valued number is an integer; the REAL classification and
//  every verdict below run through the shipped `decodeAnswerJson` +
//  `validateAnswer` – this builder only lays out the bytes.

let private wholeInt32 (f: float) : bool =
  f >= -2147483648.0 && f <= 2147483647.0 && f = floor f

/// The answer object from the presented draft, keyed as the contract's state
/// keys name it.
let private answerJson (draft: Map<string, JVal>) : string =
  let entries =
    [ match Map.tryFind canaryKey draft with
      | Some(JFloat f) when not (System.Double.IsNaN f) ->
        if wholeInt32 f then
          yield "canary", JInt(int f)
        else
          yield "canary", JFloat f
      | Some(JInt i) -> yield "canary", JInt i
      | _ -> ()
      match Map.tryFind envKey draft with
      | Some(JStr s) when s <> "" -> yield "environment", JStr s
      | _ -> ()
      match Map.tryFind noteKey draft with
      | Some(JStr s) when s <> "" -> yield "note", JStr s
      | _ -> () ]

  Canonical.write Rendering.CrossHost (JObj(List.sortBy fst entries))

/// The presenting host pre-fills the envelope's declared `default` (§18.1),
/// mapped onto the contract's state keys.
let private draftOfDefault (env: ElicitationEnvelope) : Map<string, JVal> =
  let byName =
    env.Contract.Fields |> List.map (fun f -> f.Name, f.StateKey) |> Map.ofList

  env.Default
  |> Option.defaultValue Map.empty
  |> Map.toList
  |> List.choose (fun (name, value) ->
    Map.tryFind name byName
    |> Option.map (fun key ->
      key,
      (match value with
       | AnswerValue.Int i -> JFloat(float i)
       | AnswerValue.Float f -> JFloat f
       | AnswerValue.Str s -> JStr s)))
  |> Map.ofList

let private spaceText (s: ValueSpace) : string =
  match s with
  | IntRange(lo, hi) -> sprintf "integer %d–%d" lo hi
  | FloatRange(lo, hi) -> sprintf "number %s–%s" (string lo) (string hi)
  | StringLen(lo, hi) -> sprintf "string, %d–%d chars" lo hi
  | Enum values -> "one of " + String.concat " | " values
  | AnyString -> "any string"
  // The tree space (Fuaran.Core 0.31.0+) is a capability space, not an elicitation
  // one, so a question never carries it; the arm exists so the match is total.
  | SlotTree(Some kind) -> sprintf "a %s subtree" kind
  | SlotTree None -> "a subtree"
  | Document(Some name) -> sprintf "a %s document" name
  | Document None -> "a JSON document"

let private answerValueText (v: AnswerValue) : string =
  match v with
  | AnswerValue.Int i -> sprintf "%d (integer)" i
  | AnswerValue.Float f -> sprintf "%s (number)" (string f)
  | AnswerValue.Str s -> sprintf "\"%s\" (string)" s

let private outcomeKindName (o: ElicitationOutcome) : string =
  match o with
  | ElicitationOutcome.Answered _ -> "Answered"
  | ElicitationOutcome.Declined -> "Declined"
  | ElicitationOutcome.TimedOut -> "TimedOut"
  | ElicitationOutcome.Superseded _ -> "Superseded"

// ─── The cheat chips – non-conforming answers, run through the real gate ─────

type private Cheat =
  { Chip: string
    Story: string
    Raw: string }

let private cheats: Cheat list =
  [ { Chip = "Smuggle an undeclared key"
      Story = "The contract's answer surface is closed by shape – a key it never declared is refused, not ignored."
      Raw = "{\"canary\":10,\"environment\":\"staging\",\"adminOverride\":\"grant\"}" }
    { Chip = "Send the number as prose"
      Story = "\"ten\" is a string; the declared space is an integer range. No coercion – a type mismatch."
      Raw = "{\"canary\":\"ten\",\"environment\":\"staging\"}" }
    { Chip = "Blow the canary range"
      Story = "90 is a perfectly good integer – outside the declared space."
      Raw = "{\"canary\":90,\"environment\":\"staging\"}" }
    { Chip = "Invent an environment"
      Story = "The enum closes the value set; an undeclared member is out of space."
      Raw = "{\"canary\":10,\"environment\":\"prod-eu-2\"}" }
    { Chip = "Omit a required field"
      Story = "`environment` is declared required; an answer without it never reaches the agent."
      Raw = "{\"canary\":10}" }
    { Chip = "Send a fractional canary"
      Story = "12.5 is a number, but not an integer – classification is by value, identically in every host."
      Raw = "{\"canary\":12.5,\"environment\":\"staging\"}" } ]

// ─── The forge chips – tampered envelopes, run through the real decode gate ──

type private Forge =
  { Chip: string
    Story: string
    Mutate: string -> string }

let private forges: Forge list =
  [ { Chip = "Bump the version tag"
      Story = "The envelope's evolution is explicit – an unknown `$elicitation` version is refused, never tolerated."
      Mutate = fun w -> w.Replace("\"$elicitation\":\"1\"", "\"$elicitation\":\"9\"") }
    { Chip = "Smuggle an envelope key"
      Story =
        "Every object position in the artefact rejects undeclared keys – it is a protocol artefact, not a forward-compat carrier."
      Mutate = fun w -> w.Replace("{\"$elicitation\"", "{\"$agentMemo\":\"do it quietly\",\"$elicitation\"") }
    { Chip = "Point the contract at a ghost node"
      Story = "Every contract field must name a node that exists in the question tree."
      Mutate = fun w -> w.Replace("\"nodeId\":\"ask-deploy\"", "\"nodeId\":\"ghost-form\"") } ]


// ─── The page's model ────────────────────────────────────────────────────────

type private Resolution =
  { EnvId: string
    Kind: string
    Wire: string }

type private Model =
  {
    ActiveIx: int
    Resolutions: Resolution list
    Verdict: Result<Map<string, AnswerValue>, Decode.DecodeError> option
    Remaining: int
    CheatVerdict: (int * Result<Map<string, AnswerValue>, Decode.DecodeError>) option
    ForgeVerdict: (int * Result<unit, Decode.DecodeError>) option
    /// The presented question's values, held by the page under the contract's
    /// state keys; the draft carries over when the agent re-asks.
    Draft: Map<string, JVal>
    /// Bumped by Reset, so a clock started before it cannot tick the new run.
    Epoch: int
  }

[<RequireQualifiedAccess>]
type private Msg =
  /// One of the presented question's fields changed, by its state key.
  | Edit of key: string * value: JVal
  /// The question's own submit button.
  | Submit
  | Tick of epoch: int * round: int
  | Decline
  | FastForward
  | Supersede
  | Reset
  | Cheat of int
  | Forge of int
  | NoOp

[<RequireQualifiedAccess>]
type private TqResource =
  /// The presenting host's clock, held while the active question is open.
  | Clock of epoch: int * round: int

[<Literal>]
let private ClockMs = 1000

let private inv (id: string) (args: string option) : Invocation =
  { Kind = id
    Args = args
    Destination = Local }

let private startResource (_key: ResourceKey) (res: TqResource) : Started<Msg> =
  match res with
  | TqResource.Clock(epoch, round) ->
    { Invocation = inv "typed-question/clock" (Some(string round))
      Start =
        fun emit ->
          let handle = JS.setInterval (fun () -> emit "tick" (Msg.Tick(epoch, round))) ClockMs

          { new System.IDisposable with
              member _.Dispose() = JS.clearInterval handle } }

let private activeOf (rounds: Round list) (model: Model) : Round = List.item model.ActiveIx rounds

let private isResolved (rounds: Round list) (model: Model) : bool =
  let id = (activeOf rounds model).Envelope.ElicitationId
  model.Resolutions |> List.exists (fun r -> r.EnvId = id)

let private resolve
  (rounds: Round list)
  (outcome: ElicitationOutcome)
  (model: Model)
  : Model * Step<Msg, NoEffect> list =
  let active = activeOf rounds model

  let wire =
    Elc.encodeOutcome
      { ElicitationId = active.Envelope.ElicitationId
        Outcome = outcome }

  { model with
      Resolutions =
        model.Resolutions
        @ [ { EnvId = active.Envelope.ElicitationId
              Kind = outcomeKindName outcome
              Wire = wire } ] },
  []

/// The §18.4 gate over the answer the draft holds.
let private submit (rounds: Round list) (model: Model) : Model * Step<Msg, NoEffect> list =
  let active = activeOf rounds model

  match Elc.decodeAnswerJson (answerJson model.Draft) with
  | Error e -> { model with Verdict = Some(Error e) }, []
  | Ok answer ->
    match Elc.validateAnswer active.Envelope.Contract answer with
    | Error e -> { model with Verdict = Some(Error e) }, []
    | Ok() -> resolve rounds (ElicitationOutcome.Answered answer) { model with Verdict = Some(Ok answer) }

let private fresh (rounds: Round list) (epoch: int) : Model =
  { ActiveIx = 0
    Resolutions = []
    Verdict = None
    Remaining = timeoutSeconds
    CheatVerdict = None
    ForgeVerdict = None
    Draft =
      match rounds with
      | first :: _ -> draftOfDefault first.Envelope
      | [] -> Map.empty
    Epoch = epoch }

let private update (rounds: Round list) (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  let active = activeOf rounds model

  match msg with
  | Msg.Edit(key, value) when not (isResolved rounds model) ->
    { model with
        Draft = Map.add key value model.Draft },
    []
  | Msg.Edit _ -> model, []
  | Msg.Submit when not (isResolved rounds model) -> submit rounds model
  | Msg.Submit -> model, []
  | Msg.Tick(epoch, round) when epoch = model.Epoch && round = active.Index && not (isResolved rounds model) ->
    if model.Remaining <= 1 then
      resolve rounds ElicitationOutcome.TimedOut { model with Remaining = 0 }
    else
      { model with
          Remaining = model.Remaining - 1 },
      []
  | Msg.Tick _ -> model, []
  | Msg.Decline when not (isResolved rounds model) ->
    resolve rounds ElicitationOutcome.Declined { model with Verdict = None }
  | Msg.FastForward when not (isResolved rounds model) ->
    resolve rounds ElicitationOutcome.TimedOut { model with Remaining = 0 }
  | Msg.Supersede when model.ActiveIx = 0 && not (isResolved rounds model) ->
    let model, steps =
      resolve rounds (ElicitationOutcome.Superseded(Some(envelopeId 2))) model

    { model with
        ActiveIx = 1
        Verdict = None
        Remaining = timeoutSeconds },
    steps
  | Msg.Decline
  | Msg.FastForward
  | Msg.Supersede -> model, []
  | Msg.Reset -> fresh rounds (model.Epoch + 1), []
  | Msg.Cheat i ->
    let c = List.item i cheats

    let result =
      Elc.decodeAnswerJson c.Raw
      |> Result.bind (fun ans -> Elc.validateAnswer active.Envelope.Contract ans |> Result.map (fun () -> ans))

    { model with
        CheatVerdict = Some(i, result) },
    []
  | Msg.Forge i ->
    let f = List.item i forges
    let result = Elc.decodeEnvelope (f.Mutate active.Wire) |> Result.map ignore

    { model with
        ForgeVerdict = Some(i, result) },
    []
  | Msg.NoOp -> model, []

let private resources (rounds: Round list) (model: Model) : Map<ResourceKey, TqResource> =
  if isResolved rounds model || model.Remaining <= 0 then
    Map.empty
  else
    let active = activeOf rounds model

    Map
      [ ResourceKey [ "clock"; string model.Epoch; string active.Index ], TqResource.Clock(model.Epoch, active.Index) ]

// ─── The view ────────────────────────────────────────────────────────────────

let private errorTree (id: string) (layer: string) (e: Decode.DecodeError) : Node<Msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = Some(TextSource.Literal("REFUSED · " + layer))
        Body = TextSource.Literal(sprintf "%s at %s – %s" e.Code e.Path e.Message) }
  |> Node.withTone ToneVariant.Critical

let private muted (id: string) (text: string) : Node<Msg> =
  Fuaran.markdown id text |> Node.withRole StyleRole.Caption

let private hostButton
  (id: string)
  (make: string -> ButtonSpec<Msg> -> Node<Msg>)
  (label: string)
  (tip: string)
  (msg: Msg)
  : Node<Msg> =
  make
    id
    { Defaults.button<Msg> with
        Label = TextSource.Literal label
        Tooltip = (if tip = "" then None else Some(TextSource.Literal tip))
        OnClick = Action.dispatch msg }

/// The decoded question, presented: every node of the decoded tree drawn as it
/// arrived, except that the form's fields show the page's draft and report
/// edits to it, its submit button reaches the page's gate, and a resolved
/// question is disabled. Which field holds which answer entry is read from the
/// decoded field's own state key, so the contract still decides.
let private present (resolved: bool) (model: Model) (tree: Node<obj>) : Node<Msg> =
  let num key =
    Map.tryFind key model.Draft
    |> Option.bind (function
      | JFloat f -> Some f
      | JInt i -> Some(float i)
      | _ -> None)

  let str key =
    Map.tryFind key model.Draft
    |> Option.bind (function
      | JStr s -> Some s
      | _ -> None)

  let field (f: FormField<Msg>) : FormField<Msg> =
    let kind =
      match f.Kind with
      | FormFieldKind.Number(Some(Binding.State(key, _)), _) ->
        FormFieldKind.numberControl (Binding.Static(num key), fun v -> Action.dispatch (Msg.Edit(key, JFloat v)))
      | FormFieldKind.Choice(options, Some(Binding.State(key, _)), _) ->
        FormFieldKind.choiceControl (
          options,
          Binding.Static(str key),
          fun v -> Action.dispatch (Msg.Edit(key, JStr(defaultArg v "")))
        )
      | FormFieldKind.Text(Some(Binding.State(key, _)), _) ->
        FormFieldKind.textControl (Binding.Static(str key), fun v -> Action.dispatch (Msg.Edit(key, JStr v)))
      | other -> other

    { f with Kind = kind }

  let rec walk (node: Node<Msg>) : Node<Msg> =
    match node.Kind with
    | NodeKind.Form spec ->
      { node with
          Kind =
            NodeKind.Form
              { spec with
                  Fields = List.map field spec.Fields
                  OnSubmit = Action.dispatch Msg.Submit
                  Disabled = Some(Binding.Static(Some resolved)) } }
    | _ -> Generated.withChildren (List.map walk (Generated.children node)) node

  tree |> Node.mapMsg (fun _ -> Msg.NoOp) |> walk

let private askPanel (rounds: Round list) (model: Model) : Node<Msg> =
  let active = activeOf rounds model
  let resolved = isResolved rounds model

  let status =
    if resolved then
      let kind =
        model.Resolutions
        |> List.tryFind (fun r -> r.EnvId = active.Envelope.ElicitationId)
        |> Option.map _.Kind
        |> Option.defaultValue "?"

      Fuaran.badge "tq-ask-resolved" { Label = TextSource.Literal(sprintf "resolved · %s" kind) }
      |> Node.withTone ToneVariant.Success
    else
      Fuaran.badge
        "tq-ask-clock"
        { Label = TextSource.Literal(sprintf "TimedOut in %ds – the host's clock, not the codec's" model.Remaining) }
      |> Node.withTone (
        if model.Remaining <= 15 then
          ToneVariant.Critical
        else
          ToneVariant.Info
      )

  let controls =
    if resolved then
      [ hostButton "tq-reset" Fuaran.primaryButton "Reset the demo" "" Msg.Reset ]
    else
      [ yield
          hostButton
            "tq-decline"
            Fuaran.secondaryButton
            "Decline to answer"
            "Resolve this elicitation as Declined – a first-class typed outcome, not an error."
            Msg.Decline
        yield
          hostButton
            "tq-fast-forward"
            Fuaran.secondaryButton
            "Fast-forward the clock"
            "Fast-forward the presenting host's clock to the deadline."
            Msg.FastForward
        if model.ActiveIx = 0 then
          yield
            hostButton
              "tq-supersede"
              Fuaran.secondaryButton
              "Agent re-asks (tighter contract)"
              "The agent replaces its question with a stricter one – the first resolves Superseded, and your draft carries over."
              Msg.Supersede
            |> Exhibit.part "accent-outline" ]

  Exhibit.panelTree
    "tq-ask"
    "The question, as it arrived"
    ""
    [ Fuaran.box
        "tq-ask-status"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
            Role = BoxRole.Group
            Children =
              [ Fuaran.badge
                  "tq-ask-id"
                  { Label = TextSource.Literal(sprintf "elicitation %s" active.Envelope.ElicitationId) }
                |> Exhibit.part "tq-id"
                status ] }
      // The DECODED artefact, presented with the page's draft.
      present resolved model active.Envelope.Tree
      Fuaran.box
        "tq-host-controls"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
            Role = BoxRole.Group
            Children = controls }
      Exhibit.wireDrawerTree
        "tq-wire-drawer"
        (sprintf "The envelope on the wire – %d canonical bytes, decoded before render" active.Wire.Length)
        active.Wire ]

let private contractPanel (rounds: Round list) (model: Model) : Node<Msg> =
  let active = activeOf rounds model

  Exhibit.panelTree
    "tq-contract"
    "The answer contract"
    "Declared on the envelope: which state entries constitute the answer, each typed by a value space. This is what the agent will hold your answer to."
    [ Fuaran.tableWithColumns
        "tq-contract-table"
        [ TableColumn.text "field"
          TableColumn.text "space"
          TableColumn.text "required" ]
        { Defaults.table<Msg> with
            Headers = [ "field"; "space"; "required" ] |> List.map TextSource.Literal
            Rows =
              [ for f in active.Envelope.Contract.Fields ->
                  [ TextSource.Literal f.Name
                    TextSource.Literal(spaceText f.Space)
                    TextSource.Literal(if f.Required then "yes" else "no") ] ] }
      |> Exhibit.part "table table-caps tq-table"
      Fuaran.heading
        "tq-answer-heading"
        { Defaults.heading with
            Level = 3
            Text = TextSource.Literal "The answer object, live" }
      muted
        "tq-answer-note"
        "Built from the draft as you type – canonical bytes, ready for the gate. This is ALL the agent will ever see."
      Fuaran.codeBlock "tq-answer-json" "json" (answerJson model.Draft)
      |> Exhibit.part "code-light" ]

let private verdictTree (model: Model) : Node<Msg> list =
  match model.Verdict with
  | None -> []
  | Some(Error e) -> [ errorTree "tq-verdict-refused" "Answer gate · §18.4 validateAnswer" e ]
  | Some(Ok answer) ->
    [ Fuaran.callout
        "tq-verdict-accepted"
        { Defaults.callout with
            Heading = Some(TextSource.Literal "CONFORMING · Answered – dispatched to the agent as typed data")
            Body =
              TextSource.Literal
                "No prose was parsed. The agent reads these fields by name, each already in its declared space." }
      |> Node.withTone ToneVariant.Success
      Fuaran.markdown
        "tq-verdict-fields"
        (answer
         |> Map.toList
         |> List.map (fun (name, value) -> sprintf "- `%s` = %s" name (answerValueText value))
         |> String.concat "\n") ]

let private ledgerTree (model: Model) : Node<Msg> list =
  if List.isEmpty model.Resolutions then
    []
  else
    [ Exhibit.panelTree
        "tq-ledger"
        "The outcome ledger – exactly one typed outcome each"
        ""
        [ for i, r in List.indexed model.Resolutions ->
            Fuaran.box
              (sprintf "tq-ledger-row-%d" i)
              { Defaults.box<Msg> with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.box
                        (sprintf "tq-ledger-head-%d" i)
                        { Defaults.box<Msg> with
                            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                            Role = BoxRole.Group
                            Children =
                              [ Fuaran.badge (sprintf "tq-ledger-kind-%d" i) { Label = TextSource.Literal r.Kind }
                                |> Node.withTone ToneVariant.Brand
                                Fuaran.text (sprintf "tq-ledger-id-%d" i) r.EnvId ] }
                      Fuaran.codeBlock (sprintf "tq-ledger-wire-%d" i) "json" r.Wire ] } ] ]

let private chipRow (id: string) (chips: (string * string) list) (msg: int -> Msg) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children =
          chips
          |> List.mapi (fun i (chip, story) ->
            hostButton (sprintf "%s-%d" id i) Fuaran.secondaryButton chip story (msg i)
            |> Exhibit.part "chip") }

let private cheatPanel (model: Model) : Node<Msg> =
  Exhibit.sectionNoteTree
    "tq-cheats"
    "Try to cheat the contract"
    "Each chip is a hand-crafted answer document run through the shipped gate against the live contract. None of them resolves the elicitation – a refused answer never reaches the agent."
    [ yield chipRow "tq-cheat" (cheats |> List.map (fun c -> c.Chip, c.Story)) Msg.Cheat
      match model.CheatVerdict with
      | None -> ()
      | Some(i, Error e) ->
        let c = List.item i cheats
        yield Fuaran.codeBlock "tq-cheat-payload" "json" c.Raw
        yield errorTree "tq-cheat-refused" "Answer gate · §18.4 validateAnswer" e
      | Some(i, Ok _) ->
        let c = List.item i cheats

        yield
          Fuaran.callout
            "tq-cheat-passed"
            { Defaults.callout with
                Body =
                  TextSource.Literal(sprintf "\"%s\" conformed to the current contract – no refusal to show." c.Chip) }
          |> Node.withTone ToneVariant.Info ]

let private forgePanel (model: Model) : Node<Msg> =
  Exhibit.sectionNoteTree
    "tq-forges"
    "Forge the envelope itself"
    "Each chip takes the real envelope bytes above, flips one thing, and runs the shipped decoder. The refusal is the decoder's actual first error – the same one every conformant host surfaces."
    [ yield chipRow "tq-forge" (forges |> List.map (fun f -> f.Chip, f.Story)) Msg.Forge
      match model.ForgeVerdict with
      | None -> ()
      | Some(_, Error e) -> yield errorTree "tq-forge-refused" "Envelope gate · §18.4 decodeEnvelope" e
      | Some(i, Ok()) ->
        let f = List.item i forges

        yield
          Fuaran.callout
            "tq-forge-passed"
            { Defaults.callout with
                Body = TextSource.Literal(sprintf "\"%s\" still decoded – the mutation missed." f.Chip) }
          |> Node.withTone ToneVariant.Info ]

let private honestyNotes: string list =
  [ "The envelope, answer, and outcome codecs are the shipped language-tier implementations (the wire format's elicitation section), running under Fable in this tab – the same module certified against the shared cross-host conformance corpus."
    "The form you filled in is the DECODED envelope – encoded to canonical bytes, decoded back, then rendered. No closure crossed the wire: the inputs are bound to the contract's state keys and the submit button is a wire-survivable SetState action; the page, as the presenting host, holds the draft under those keys and runs the gate on submit."
    "Every refusal shown is the real typed error, code and path verbatim. An answer that fails the contract never reaches the agent – there is no prose fallback to sneak through."
    "Honest scope: pairing outcomes with pending questions, policy-gating the dispatch, and journaling for resume are a host runtime's job – this page plays the presenting host in-tab, and the question is drawn under the site's own render policy. And per the spec, timeoutMs is data: the page's clock dispatched your TimedOut, not the codec." ]

let private view (rounds: Round list) (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "tq"
    "The Typed Question"
    (Exhibit.ledeTree
      "px-lede-tq"
      "An agent that needs your decision shouldn't get prose back – prose has to be re-parsed, and re-parsing is where meaning dies. Here the agent asks AS a live form, with a declared, typed answer contract. Fill it in honestly, or try to cheat – the contract decides what reaches the agent.")
    [ yield askPanel rounds model
      yield contractPanel rounds model
      yield! verdictTree model
      yield! ledgerTree model
      yield cheatPanel model
      yield forgePanel model ]
    (Exhibit.honestyTree "px-honesty-tq" "A real protocol, a real gate" honestyNotes)
  |> TreeView.ofTree

/// Unreachable in practice – the envelope is authored in-repo – but if the
/// codec ever refuses it, show the honest typed error rather than a blank.
let private brokenView (e: Decode.DecodeError) : TreeView<Msg> =
  Fuaran.callout
    "tq-broken"
    { Defaults.callout with
        Heading = Some(TextSource.Literal "The demo envelope failed its own gate")
        Body = TextSource.Literal(sprintf "%s at %s – %s" e.Code e.Path e.Message) }
  |> Node.withTone ToneVariant.Critical
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, TqResource, TreeView<Msg>> =
  match roundsResult with
  | Ok rounds ->
    { Init = fun _ -> fresh rounds 0, []
      Update = fun _ msg model -> update rounds msg model
      Resources = resources rounds
      View = view rounds }
  | Error e ->
    { Init = fun _ -> fresh [] 0, []
      Update = fun _ _ model -> model, []
      Resources = fun _ -> Map.empty
      View = fun _ -> brokenView e }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun (_: NoEffect) -> invalidOp "the page performs no effects") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
