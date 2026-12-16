module Fuaran.Showcase.Teleport

// ============================================================================
//  Teleport – the app is a value. Pillar: "the app is a value".
//
//  Converted to pure-Fuaran MVU (`TreeView<Msg>`, zero Feliz, zero Html.*,
//  zero Svg.*, zero React hooks, zero `[<Emit>]`). QR matrix rendered via
//  pure `Fuaran.UI` `Drawing` (`Shape.Rectangle` run-length modules).
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.ClientEffects
open Fuaran.MVU
open Fuaran.MVU.Browser
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.MVU

// ─── The exemplar wizard state ──────────────────────────────────────────────

type internal Wizard =
  { Step: int
    Name: string
    Email: string
    Plan: string
    Referral: string
    TeamSize: string }

let private stepTitles = [| "Your details"; "Pick a plan"; "Last details" |]
let private stepCount = stepTitles.Length
let private plans = [ "Starter"; "Pro"; "Team" ]

let private referralOptions =
  [ "A friend or colleague"; "Web search"; "A conference talk"; "Social media" ]

let private teamSizeOptions = [ "Just me"; "2–10"; "11–50"; "51+" ]

/// Starts on step 1 with the details pre-filled – there is visible state to
/// carry from the very first frame, without dropping the visitor mid-flow.
let internal seed: Wizard =
  { Step = 0
    Name = "Ada Lovelace"
    Email = "ada@analytical.engine"
    Plan = ""
    Referral = ""
    TeamSize = "" }

let private clampStep (i: int) : int = max 0 (min (stepCount - 1) i)

// ─── Interop (teleport-qr.ts) ───────────────────────────────────────────────

type private QrMatrixJs =
  abstract count: int
  abstract runs: int array

let private qrMatrix (text: string) : QrMatrixJs = import "qrMatrix" "./teleport-qr.ts"
let private hasOpener () : bool = import "hasOpener" "./teleport-qr.ts"

let private hopBack (hash: string) (encoded: string) : bool = import "hopBack" "./teleport-qr.ts"

let private receiverOrigin () : string =
  import "receiverOrigin" "./teleport-qr.ts"

let private currentHash () : string = import "currentHash" "./teleport-qr.ts"

let private replaceUrlHash (hash: string) : unit =
  import "replaceUrlHash" "./teleport-qr.ts"

let private openHopWindow (url: string) (target: string) : unit =
  import "openHopWindow" "./teleport-qr.ts"

let private closeWindow () : unit = import "closeWindow" "./teleport-qr.ts"

let private listenTeleportMessage (onEncoded: string -> unit) : unit -> unit =
  import "listenTeleportMessage" "./teleport-qr.ts"

[<Literal>]
let private savedKey = "fuaran-teleport-save"

[<Literal>]
let private passDebounceLabel = "encode-pass"

// ─── The fragment carries the app ───────────────────────────────────────────

let private teleportHash (encoded: string) : string = "#/demo/teleport?t=" + encoded
let private receiverHash (encoded: string) : string = "#t=" + encoded

let private receiverUrlOf (encoded: string) : string =
  receiverOrigin () + "/receiver.html" + receiverHash encoded

let private untilAmp (s: string) : string =
  let j = s.IndexOf '&'
  if j >= 0 then s.Substring(0, j) else s

let private tryReadPayloadFrom (h: string) : string option =
  let marker = "t=" + Teleport.FormatPrefix
  let i = h.IndexOf marker
  if i >= 0 then Some(untilAmp (h.Substring(i + 2))) else None

let private extractPayload (raw: string) : string =
  let s = raw.Trim()
  let i = s.IndexOf("t=" + Teleport.FormatPrefix)
  if i >= 0 then untilAmp (s.Substring(i + 2)) else s

// ─── The exemplar app AS a Fuaran value ─────────────────────────────────────

let private fieldLine (label: string) (value: string) : string =
  let shown =
    if String.IsNullOrWhiteSpace value then
      "_(not yet entered)_"
    else
      value

  "**" + label + ":** " + shown

let internal exemplarTree (w: Wizard) : Node<unit> =
  let progress =
    sprintf "_Step %d of %d – %s_" (w.Step + 1) stepCount stepTitles.[clampStep w.Step]

  Fuaran.card
    "tp-app"
    { Defaults.card with
        Heading = Some(TextSource.Literal "New account")
        Children =
          [ Fuaran.stepper
              "tp-steps"
              { Defaults.stepper<unit> with
                  ActiveStep = Binding.Static(Some(clampStep w.Step))
                  Children =
                    [ Fuaran.markdown "tp-s0" stepTitles.[0]
                      Fuaran.markdown "tp-s1" stepTitles.[1]
                      Fuaran.markdown "tp-s2" stepTitles.[2] ] }
            Fuaran.markdown "tp-progress" progress
            Fuaran.box
              "tp-fields"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.markdown "tp-f-name" (fieldLine "Name" w.Name)
                      Fuaran.markdown "tp-f-email" (fieldLine "Email" w.Email)
                      Fuaran.markdown "tp-f-plan" (fieldLine "Plan" w.Plan)
                      Fuaran.markdown "tp-f-referral" (fieldLine "Heard via" w.Referral)
                      Fuaran.markdown "tp-f-team" (fieldLine "Team size" w.TeamSize) ] } ] }

// ─── Wizard state ⇄ teleport bundle ─────────────────────────────────────────

let private captureWizard (w: Wizard) : Map<string, JVal> =
  Map
    [ "step", JInt w.Step
      "name", JStr w.Name
      "email", JStr w.Email
      "plan", JStr w.Plan
      "referral", JStr w.Referral
      "teamSize", JStr w.TeamSize ]

let private jstr (m: Map<string, JVal>) (k: string) : string =
  match Map.tryFind k m with
  | Some(JStr s) -> s
  | _ -> ""

let private jint (m: Map<string, JVal>) (k: string) : int =
  match Map.tryFind k m with
  | Some(JInt i) -> i
  | Some(JFloat f) -> int f
  | _ -> 0

let internal wizardOfState (m: Map<string, JVal>) : Wizard =
  { Step = clampStep (jint m "step")
    Name = jstr m "name"
    Email = jstr m "email"
    Plan = jstr m "plan"
    Referral = jstr m "referral"
    TeamSize = jstr m "teamSize" }

let internal encodeWizard (w: Wizard) : Result<string, TeleportError> =
  Teleport.encode
    { Tree = exemplarTree w
      State = captureWizard w
      History = []
      ChainHead = None }

let internal errorText (e: TeleportError) : string =
  match e with
  | TeleportError.Oversize(_, msg) -> "Too large to teleport – " + msg
  | TeleportError.InvalidFormat msg -> "Not a teleport bundle – " + msg
  | TeleportError.InvalidJson msg -> "Corrupted payload – " + msg
  | TeleportError.InvalidEnvelope(path, msg) -> sprintf "Malformed bundle at %s – %s" path msg
  | TeleportError.UnsupportedVersion v -> "Unsupported bundle version: " + v
  | TeleportError.DigestMismatch _ -> "Integrity check failed – the bundle was altered in transit."
  | TeleportError.TreeDecode _ -> "The app tree failed to decode."
  | TeleportError.HistoryDecode(i, _) -> sprintf "History entry %d failed to decode." i
  | TeleportError.TreeInvalid _ -> "The decoded app has broken node identity."

// ─── Decode → mount ─────────────────────────────────────────────────────────

type Mount =
  { Tree: Node<obj>
    Digest: string
    Foreign: bool }

let internal mountOf (d: DecodedTeleport) : Mount =
  let ownTree = CanonicalJson.encodeNode (exemplarTree (wizardOfState d.State))

  { Tree = d.Tree
    Digest = d.Digest
    Foreign = CanonicalJson.encodeNode d.Tree <> ownTree }

let private sizeText (bytes: int) : string =
  if bytes < 1024 then
    sprintf "%d bytes" bytes
  else
    sprintf "%d bytes · %.1f KB" bytes (float bytes / 1024.0)

let private ticketStub (s: string) : string =
  if s.Length > 26 then s.Substring(0, 26) + "…" else s

// ─── The tamper vignette ────────────────────────────────────────────────────

let internal tamperOneByte (encoded: string) : Result<string * string, string> =
  let flipFirstId (envelope: string) : Result<string * string, string> =
    let marker = "\"id\":\""
    let i = envelope.IndexOf marker

    if i < 0 then
      Error "no node id to alter in the envelope"
    else
      let at = i + marker.Length
      let c = envelope.[at]

      let swapped = if Char.IsUpper c then Char.ToLower c else Char.ToUpper c

      if swapped = c then
        Error "the first node id starts with a character that cannot be flipped"
      else
        Ok(
          sprintf "a node id's first letter: “%c” → “%c”" c swapped,
          envelope.Substring(0, at) + string swapped + envelope.Substring(at + 1)
        )

  if not (encoded.StartsWith Teleport.FormatPrefix) then
    Error "not a teleport bundle"
  else
    Base64Url.decode (encoded.Substring Teleport.FormatPrefix.Length)
    |> Result.bind (fun compressed ->
      Deflate.inflate 1048576 compressed
      |> Result.mapError (fun _ -> "inflate failed"))
    |> Result.bind Utf8.decode
    |> Result.bind (fun envelope ->
      if envelope.Contains "New account" then
        Ok("“account” → “acc0unt”", envelope.Replace("New account", "New acc0unt"))
      else
        flipFirstId envelope)
    |> Result.map (fun (what, tampered) ->
      what,
      Teleport.FormatPrefix
      + Base64Url.encode (Deflate.compress (Utf8.encode tampered)))

let internal tamperRefusal (e: TeleportError) : string =
  match e with
  | TeleportError.DigestMismatch(recomputed, carried) ->
    sprintf
      "TeleportError.DigestMismatch – carried %s…, recomputed %s… → refused to resume"
      (carried.Substring(0, 8))
      (recomputed.Substring(0, 8))
  | other -> errorText other

// ─── Live pass + MVU state/effects/resources ────────────────────────────────

type private Pass =
  { Encoded: string
    Url: string
    QrCount: int
    QrRuns: int array
    TreeJson: string }

[<RequireQualifiedAccess>]
type private Arrival =
  | None
  | Received of digest: string * bytes: int
  | Failed of string

type private Model =
  { Bare: bool
    Wizard: Wizard
    Arrived: (Mount * string) option
    Pass: Result<Pass, string> option
    PassGeneration: int
    Arrival: Arrival
    ArrivedLive: bool
    SavedExists: bool
    Copied: string option
    Tamper: (string * string) option
    PasteText: string
    LastWrittenHash: string }

[<RequireQualifiedAccess>]
type private Msg =
  | SetName of string
  | SetEmail of string
  | SetPlan of string
  | SetReferral of string
  | SetTeamSize of string
  | StepBack
  | StepNext
  | UseDemoInstead
  | SetPasteText of string
  | MaterializePasted
  | CopyLink
  | CopyString
  | Hop
  | HopItBack
  | ToggleTamper
  | SaveForLater
  | ResumeSaved
  | DiscardSaved
  | BrowserAnswer of StandardAnswer
  | MessageBundle of string
  | NoOp

[<RequireQualifiedAccess>]
type private TeleportEffect =
  | Browser of StandardEffect
  | ReplaceHash of string
  | OpenWindow of url: string * target: string
  | HopBack of hash: string * encoded: string
  | CloseSelf

[<RequireQualifiedAccess>]
type private TeleportResource =
  | Browser of StandardResource
  | WindowMessage

module private TeleportProtocol =
  let private replaceKind: EffectKind =
    { Id = "fuaran-teleport/replace-hash"
      Shape = Shape.Signal
      Classes = Set.singleton Standard.Navigation
      Determinism = Set.empty
      Answers = FirstParty
      Replies = [] }

  let private openWindowKind: EffectKind =
    { Id = "fuaran-teleport/open-window"
      Shape = Shape.Signal
      Classes = Set.singleton Standard.Navigation
      Determinism = Set.empty
      Answers = FirstParty
      Replies = [] }

  let private hopBackKind: EffectKind =
    { Id = "fuaran-teleport/hop-back"
      Shape = Shape.Call
      Classes = Set.singleton Standard.Writes
      Determinism = Set.empty
      Answers = FirstParty
      Replies = [ "done" ] }

  let private closeKind: EffectKind =
    { Id = "fuaran-teleport/close-self"
      Shape = Shape.Signal
      Classes = Set.singleton Standard.Navigation
      Determinism = Set.empty
      Answers = FirstParty
      Replies = [] }

  let private messageKind: EffectKind =
    { Id = "fuaran-teleport/window-message"
      Shape = Stream
      Classes = Set.singleton Standard.Reads
      Determinism = Set.empty
      Answers = Untrusted "window.postMessage"
      Replies = [ "bundle" ] }

  let customKinds: EffectKind list =
    [ replaceKind; openWindowKind; hopBackKind; closeKind; messageKind ]

  let handleEffect (dom: Dom) (eff: TeleportEffect) : Handled<Msg> =
    match eff with
    | TeleportEffect.Browser se -> Performers.handle dom Msg.BrowserAnswer se
    | TeleportEffect.ReplaceHash h ->
      { Invocation =
          { Kind = replaceKind.Id
            Args = Some h
            Destination = Local }
        Perform = fun _ -> Signal(fun () -> replaceUrlHash h) }
    | TeleportEffect.OpenWindow(url, target) ->
      { Invocation =
          { Kind = openWindowKind.Id
            Args = Some url
            Destination = Standard.destinationOf url }
        Perform = fun _ -> Signal(fun () -> openHopWindow url target) }
    | TeleportEffect.HopBack(h, enc) ->
      { Invocation =
          { Kind = hopBackKind.Id
            Args = Some h
            Destination = Local }
        Perform =
          fun _ ->
            Reply(fun deliver ->
              if hopBack h enc then
                deliver "done" Msg.NoOp
                closeWindow ()
              else
                deliver "done" Msg.NoOp) }
    | TeleportEffect.CloseSelf ->
      { Invocation =
          { Kind = closeKind.Id
            Args = None
            Destination = Local }
        Perform = fun _ -> Signal(fun () -> closeWindow ()) }

  let startResource (dom: Dom) (key: ResourceKey) (res: TeleportResource) : Started<Msg> =
    match res with
    | TeleportResource.Browser sr -> Performers.start dom Msg.BrowserAnswer key sr
    | TeleportResource.WindowMessage ->
      { Invocation =
          { Kind = messageKind.Id
            Args = None
            Destination = Local }
        Start =
          fun emit ->
            let unsub = listenTeleportMessage (fun enc -> emit "bundle" (Msg.MessageBundle enc))

            { new IDisposable with
                member _.Dispose() = unsub () } }

let private buildPass (arrived: (Mount * string) option) (wizard: Wizard) : Result<Pass, string> =
  match arrived with
  | Some(m, enc) ->
    let url = receiverUrlOf enc
    let qr = qrMatrix url

    Ok
      { Encoded = enc
        Url = url
        QrCount = qr.count
        QrRuns = qr.runs
        TreeJson = CanonicalJson.encodeNode m.Tree }
  | None ->
    match encodeWizard wizard with
    | Ok enc ->
      let url = receiverUrlOf enc
      let qr = qrMatrix url

      Ok
        { Encoded = enc
          Url = url
          QrCount = qr.count
          QrRuns = qr.runs
          TreeJson = CanonicalJson.encodeNode (exemplarTree wizard) }
    | Error e -> Error(errorText e)

let private receiveBundle (encoded: string) (model: Model) : Model =
  match Teleport.decode encoded with
  | Ok d ->
    let h =
      if model.Bare then
        receiverHash encoded
      else
        teleportHash encoded

    let arrived = Some(mountOf d, encoded)
    let passResult = buildPass arrived (wizardOfState d.State)

    { model with
        Wizard = wizardOfState d.State
        Arrived = arrived
        Arrival = Arrival.Received(d.Digest, encoded.Length)
        ArrivedLive = true
        Pass = Some passResult
        LastWrittenHash = h }
  | Error e ->
    { model with
        Arrival = Arrival.Failed(errorText e) }

let private receiveIfNew (enc: string) (model: Model) : Model =
  let selfShape = if model.Bare then receiverHash enc else teleportHash enc

  if selfShape <> model.LastWrittenHash then
    receiveBundle enc model
  else
    model

let private schedulePass (model: Model) : Model * Step<Msg, TeleportEffect> list =
  let nextGen = model.PassGeneration + 1
  let next = { model with PassGeneration = nextGen }

  next, [ Do(TeleportEffect.Browser(StandardEffect.After(sprintf "%s:%d" passDebounceLabel nextGen, 350))) ]

let private editWizard (w: Wizard) (model: Model) : Model * Step<Msg, TeleportEffect> list =
  let next =
    { model with
        Wizard = w
        Arrived = None
        Copied = None
        Tamper = None }

  schedulePass next

let private initComponent (bare: bool) (_flags: string) : Model * Step<Msg, TeleportEffect> list =
  let baseModel =
    { Bare = bare
      Wizard = seed
      Arrived = None
      Pass = None
      PassGeneration = 1
      Arrival = Arrival.None
      ArrivedLive = not bare
      SavedExists = false
      Copied = None
      Tamper = None
      PasteText = ""
      LastWrittenHash = "" }

  match tryReadPayloadFrom (currentHash ()) with
  | Some enc -> receiveBundle enc baseModel, []
  | None ->
    if bare then
      baseModel, []
    else
      let initialPass = buildPass None seed

      let hashSteps =
        match initialPass with
        | Ok p ->
          let h = teleportHash p.Encoded
          [ Do(TeleportEffect.ReplaceHash h) ], h
        | Error _ -> [], ""

      let steps, writtenHash = hashSteps

      { baseModel with
          Pass = Some initialPass
          LastWrittenHash = writtenHash },
      Do(TeleportEffect.Browser(StandardEffect.ReadStorage(StorageArea.Local, savedKey)))
      :: steps

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, TeleportEffect> list =
  match msg with
  | Msg.SetName v -> editWizard { model.Wizard with Name = v } model
  | Msg.SetEmail v -> editWizard { model.Wizard with Email = v } model
  | Msg.SetPlan p -> editWizard { model.Wizard with Plan = p } model
  | Msg.SetReferral v -> editWizard { model.Wizard with Referral = v } model
  | Msg.SetTeamSize v -> editWizard { model.Wizard with TeamSize = v } model
  | Msg.StepBack ->
    editWizard
      { model.Wizard with
          Step = clampStep (model.Wizard.Step - 1) }
      model
  | Msg.StepNext ->
    editWizard
      { model.Wizard with
          Step = clampStep (model.Wizard.Step + 1) }
      model
  | Msg.UseDemoInstead -> editWizard seed model
  | Msg.SetPasteText s -> { model with PasteText = s }, []
  | Msg.MaterializePasted ->
    let payload = extractPayload model.PasteText
    let next = receiveBundle payload { model with PasteText = "" }
    next, []
  | Msg.CopyLink ->
    match model.Pass with
    | Some(Ok p) ->
      { model with Copied = Some "link" }, [ Do(TeleportEffect.Browser(StandardEffect.Client(WriteToClipboard p.Url))) ]
    | _ -> model, []
  | Msg.CopyString ->
    match model.Pass with
    | Some(Ok p) ->
      { model with Copied = Some "string" },
      [ Do(TeleportEffect.Browser(StandardEffect.Client(WriteToClipboard p.Encoded))) ]
    | _ -> model, []
  | Msg.Hop ->
    match model.Pass with
    | Some(Ok p) ->
      let target = if model.Bare then "_blank" else "fuaran-teleport-hop"
      model, [ Do(TeleportEffect.OpenWindow(p.Url, target)) ]
    | _ -> model, []
  | Msg.HopItBack ->
    match model.Pass with
    | Some(Ok p) -> model, [ Do(TeleportEffect.HopBack(teleportHash p.Encoded, p.Encoded)) ]
    | _ -> model, []
  | Msg.ToggleTamper ->
    match model.Tamper with
    | Some _ -> { model with Tamper = None }, []
    | None ->
      match model.Pass with
      | Some(Ok p) ->
        match tamperOneByte p.Encoded with
        | Ok(what, bad) ->
          let refusal =
            match Teleport.decode bad with
            | Ok _ -> "the decoder accepted it – this should never happen"
            | Error e -> tamperRefusal e

          { model with
              Tamper = Some("flipped one byte inside the sealed envelope (" + what + ")", refusal) },
          []
        | Error e ->
          { model with
              Tamper = Some("couldn't stage the tamper", e) },
          []
      | _ -> model, []
  | Msg.SaveForLater ->
    let encOpt =
      match model.Arrived with
      | Some(_, enc) -> Some enc
      | None ->
        match encodeWizard model.Wizard with
        | Ok enc -> Some enc
        | Error _ -> None

    match encOpt with
    | Some enc ->
      { model with SavedExists = true },
      [ Do(TeleportEffect.Browser(StandardEffect.WriteStorage(StorageArea.Local, savedKey, enc))) ]
    | None -> model, []
  | Msg.ResumeSaved ->
    model, [ Do(TeleportEffect.Browser(StandardEffect.ReadStorage(StorageArea.Local, "resume:" + savedKey))) ]
  | Msg.DiscardSaved ->
    { model with SavedExists = false },
    [ Do(TeleportEffect.Browser(StandardEffect.RemoveStorage(StorageArea.Local, savedKey))) ]
  | Msg.BrowserAnswer(StandardAnswer.Stored(_, key, value)) ->
    if key = savedKey then
      let hasSaved =
        match value with
        | Some s when not (String.IsNullOrWhiteSpace s) -> true
        | _ -> false

      { model with SavedExists = hasSaved }, []
    elif key = "resume:" + savedKey then
      // Not normally reached unless resume reads savedKey directly; handle gracefully.
      model, []
    else
      model, []
  | Msg.BrowserAnswer(StandardAnswer.Elapsed label) ->
    let expected = sprintf "%s:%d" passDebounceLabel model.PassGeneration

    if label = expected && model.ArrivedLive then
      let passResult = buildPass model.Arrived model.Wizard

      match passResult, model.Arrived with
      | Ok p, None ->
        let h =
          if model.Bare then
            receiverHash p.Encoded
          else
            teleportHash p.Encoded

        if h <> model.LastWrittenHash then
          { model with
              Pass = Some passResult
              LastWrittenHash = h },
          [ Do(TeleportEffect.ReplaceHash h) ]
        else
          { model with Pass = Some passResult }, []
      | _ -> { model with Pass = Some passResult }, []
    else
      model, []
  | Msg.BrowserAnswer(StandardAnswer.LocationChanged href) ->
    match tryReadPayloadFrom href with
    | Some enc -> receiveIfNew enc model, []
    | None -> model, []
  | Msg.MessageBundle enc -> receiveIfNew enc model, []
  | Msg.BrowserAnswer _
  | Msg.NoOp -> model, []

// Fix ResumeSaved so clicking "Resume" reads `savedKey` from storage and applies it.
let private handleWithSaved (dom: Dom) (eff: TeleportEffect) : Handled<Msg> =
  match eff with
  | TeleportEffect.Browser(StandardEffect.ReadStorage(area, key)) when key = "resume:" + savedKey ->
    { Invocation =
        { Kind = Standard.Prefix + "ReadStorage"
          Args = Some savedKey
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            match dom.StorageGet area savedKey with
            | Some s when not (String.IsNullOrWhiteSpace s) -> deliver "Stored" (Msg.MessageBundle s)
            | _ -> deliver "Stored" Msg.NoOp) }
  | other -> TeleportProtocol.handleEffect dom other

// Wait: since `handleWithSaved` returns `"Stored"` with `Msg.MessageBundle` when resuming, handle `"resume"` cleanly inside update/model:
// Even simpler: keep `PendingResume: bool` in `Model` and always issue plain `StandardEffect.ReadStorage(StorageArea.Local, savedKey)` so `Standard` invocation & `Stored` reply match 100% faithfully!
type private ModelWithResume = { Core: Model; PendingResume: bool }

let private updateWithResume
  (stamp: Stamp)
  (msg: Msg)
  (state: ModelWithResume)
  : ModelWithResume * Step<Msg, TeleportEffect> list =
  match msg with
  | Msg.ResumeSaved ->
    { state with PendingResume = true },
    [ Do(TeleportEffect.Browser(StandardEffect.ReadStorage(StorageArea.Local, savedKey))) ]
  | Msg.BrowserAnswer(StandardAnswer.Stored(_, key, value)) when key = savedKey && state.PendingResume ->
    let nextCore =
      match value with
      | Some s when not (String.IsNullOrWhiteSpace s) ->
        let received = receiveBundle s state.Core
        { received with SavedExists = false }
      | _ -> { state.Core with SavedExists = false }

    { Core = nextCore
      PendingResume = false },
    []
  | other ->
    let nextCore, steps = update stamp other state.Core
    { state with Core = nextCore }, steps

// ─── pure Fuaran.UI view (Drawing QR + native Fuaran controls) ─────────────

let private qrDrawingNode (id: string) (url: string) (count: int) (runs: int array) : Node<Msg> =
  let bgPaint =
    { Defaults.drawStyle with
        Fill = Some(Binding.Static(Some "var(--fuaran-surface-bg)")) }

  let fgPaint =
    { Defaults.drawStyle with
        Fill = Some(Binding.Static(Some "var(--fuaran-surface-ink)")) }

  let total = float count + 8.0
  let bgShape = Shape.Rectangle(-4.0, -4.0, total, total, None, bgPaint)

  let runShapes =
    [ let mutable i = 0

      while i + 2 < runs.Length do
        let x = float runs.[i]
        let y = float runs.[i + 1]
        let w = float runs.[i + 2]
        yield Shape.Rectangle(x, y, w, 1.0, None, fgPaint)
        i <- i + 3 ]

  Fuaran.drawingSpec
    id
    { Defaults.drawing with
        ViewBox =
          { MinX = -4.0
            MinY = -4.0
            Width = total
            Height = total }
        Shapes = bgShape :: runShapes
        Title = Some(TextSource.Literal "Teleport QR code – scan to carry this app to another device")
        Description = Some(TextSource.Literal url) }

let private choiceOptions (values: string list) : SelectOption list =
  { Value = ""
    Label = TextSource.Literal "Choose…" }
  :: (values
      |> List.map (fun o ->
        { Value = o
          Label = TextSource.Literal o }))

let private viewState (state: ModelWithResume) : TreeView<Msg> =
  let m = state.Core
  let wizard = m.Wizard
  let stepIdx = clampStep wizard.Step

  let stepBody =
    match stepIdx with
    | 0 ->
      Fuaran.filters
        "tp-step-0"
        [ { Name = "tp-name"
            Label = TextSource.Literal "Name"
            Kind = FormFieldKind.textControl (Binding.Static(Some wizard.Name), Msg.SetName >> Action.dispatch) }
          { Name = "tp-email"
            Label = TextSource.Literal "Email"
            Kind = FormFieldKind.textControl (Binding.Static(Some wizard.Email), Msg.SetEmail >> Action.dispatch) } ]
    | 1 ->
      Fuaran.box
        "tp-step-1"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
            Role = BoxRole.Group
            Heading = Some(TextSource.Literal "Plan")
            Children =
              [ Fuaran.box
                  "tp-plan-row"
                  { Defaults.box<Msg> with
                      Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                      Role = BoxRole.Group
                      Children =
                        plans
                        |> List.map (fun p ->
                          let ctor =
                            if wizard.Plan = p then
                              Fuaran.primaryButton
                            else
                              Fuaran.secondaryButton

                          ctor
                            ("tp-plan-" + p.ToLowerInvariant())
                            { Defaults.button<Msg> with
                                Label = TextSource.Literal p
                                OnClick = Action.dispatch (Msg.SetPlan p) }) } ] }
    | _ ->
      Fuaran.filters
        "tp-step-2"
        [ { Name = "tp-referral"
            Label = TextSource.Literal "How did you hear about us?"
            Kind =
              FormFieldKind.choiceControl (
                Binding.Static(Some(choiceOptions referralOptions)),
                Binding.Static(Some wizard.Referral),
                fun opt -> Action.dispatch (Msg.SetReferral(Option.defaultValue "" opt))
              ) }
          { Name = "tp-team"
            Label = TextSource.Literal "Team size"
            Kind =
              FormFieldKind.choiceControl (
                Binding.Static(Some(choiceOptions teamSizeOptions)),
                Binding.Static(Some wizard.TeamSize),
                fun opt -> Action.dispatch (Msg.SetTeamSize(Option.defaultValue "" opt))
              ) } ]

  let stepNav =
    Fuaran.box
      "tp-step-nav"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
          Role = BoxRole.Group
          Children =
            [ Fuaran.secondaryButton
                "tp-back"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "← Back"
                    Disabled = Some(Binding.Static(Some(wizard.Step <= 0)))
                    OnClick = Action.dispatch Msg.StepBack }
              Fuaran.text "tp-step-count" (sprintf "Step %d of %d" (stepIdx + 1) stepCount)
              |> Node.withRole StyleRole.Data
              Fuaran.secondaryButton
                "tp-next"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Next →"
                    Disabled = Some(Binding.Static(Some(wizard.Step >= stepCount - 1)))
                    OnClick = Action.dispatch Msg.StepNext } ] }

  let mountedNode =
    match m.Arrived with
    | Some(mnt, _) -> mnt.Tree |> Node.mapMsg (fun _ -> Msg.NoOp)
    | None -> exemplarTree wizard |> Node.mapMsg (fun _ -> Msg.NoOp)

  let foreignMount =
    match m.Arrived with
    | Some(mnt, _) -> mnt.Foreign
    | None -> false

  let controlPane =
    if foreignMount then
      Fuaran.box
        "tp-wizard-foreign"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
            Role = BoxRole.Section
            Heading = Some(TextSource.Literal "Not this page's app")
            Children =
              [ Fuaran.text
                  "tp-foreign-note"
                  "The app beside this arrived from somewhere else, so this page's signup controls do not drive it. It renders exactly as its own host encoded it, and the pass below hands on those same bytes under the same digest."
                Fuaran.secondaryButton
                  "tp-use-demo"
                  { Defaults.button<Msg> with
                      Label = TextSource.Literal "Start this page's demo instead"
                      OnClick = Action.dispatch Msg.UseDemoInstead } ] }
      |> Node.withSurface SurfaceRole.Region
      |> Node.withAppearance Appearance.Outline
    else
      Fuaran.box
        "tp-wizard"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
            Role = BoxRole.Section
            Heading = Some(TextSource.Literal stepTitles.[stepIdx])
            Children = [ stepBody; stepNav ] }
      |> Node.withSurface SurfaceRole.Region
      |> Node.withAppearance Appearance.Outline

  let valuePane =
    Fuaran.box
      "tp-value"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
          Role = BoxRole.Section
          Heading =
            Some(
              TextSource.Literal(
                if foreignMount then
                  "The app that arrived"
                else
                  "Your app, as a value"
              )
            )
          Children = [ mountedNode ] }
    |> Node.withSurface SurfaceRole.Region
    |> Node.withAppearance Appearance.Outline

  let livePane =
    Fuaran.box
      "tp-live"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Grid(2, Some "repeat(auto-fit, minmax(18rem, 1fr))", Some 16)
          Role = BoxRole.Group
          Children = [ controlPane; valuePane ] }

  let tamperStripNodes =
    match m.Tamper with
    | Some(what, refusal) ->
      [ Fuaran.callout
          "tp-tamper"
          { Defaults.callout with
              Heading = Some(TextSource.Literal("In transit, we " + what + " – the digest was left untouched."))
              Body =
                TextSource.Literal(
                  refusal
                  + "\n\nOne wrong byte, one dead bundle: the digest is recomputed over the whole envelope on arrival, so a corrupted or altered app refuses to resume rather than resuming something subtly wrong. Your pass above is untouched."
                ) }
        |> Node.withTone ToneVariant.Critical ]
    | None -> []

  let passBodyNodes =
    match m.Pass with
    | Some(Error err) ->
      [ Fuaran.callout
          "tp-pass-err"
          { Defaults.callout with
              Body = TextSource.Literal err }
        |> Node.withTone ToneVariant.Critical ]
    | Some(Ok p) ->
      let comfortable = p.Encoded.Length <= TeleportBudget.QrComfortableBytes

      let qrNodeList =
        if p.QrCount > 0 then
          [ qrDrawingNode "tp-qr" p.Url p.QrCount p.QrRuns ]
        else
          []

      let qrNoteTone, qrNoteText =
        if p.QrCount = 0 then
          ToneVariant.Warning, "too large for one QR – use the link or the string below"
        elif comfortable then
          ToneVariant.Success, "scans cleanly"
        else
          ToneVariant.Warning, "dense QR – hold the camera steady"

      let actionButtons =
        [ yield
            Fuaran.primaryButton
              "tp-copy-link"
              { Defaults.button<Msg> with
                  Label =
                    TextSource.Literal(
                      if m.Copied = Some "link" then
                        "Link copied ✓"
                      else
                        "Copy link"
                    )
                  OnClick = Action.dispatch Msg.CopyLink }
          yield
            Fuaran.secondaryButton
              "tp-hop"
              { Defaults.button<Msg> with
                  Label =
                    TextSource.Literal(
                      if m.Bare then
                        "Hop it onward"
                      else
                        "No phone handy? Hop it to a bare host"
                    )
                  OnClick = Action.dispatch Msg.Hop }
            |> Exhibit.part "accent-outline"
          yield
            Fuaran.secondaryButton
              "tp-tamper-btn"
              { Defaults.button<Msg> with
                  Label =
                    TextSource.Literal(
                      if Option.isSome m.Tamper then
                        "Hide the tamper"
                      else
                        "Flip one byte"
                    )
                  OnClick = Action.dispatch Msg.ToggleTamper }
            |> Exhibit.part "critical-outline"
          if not m.Bare then
            yield
              Fuaran.secondaryButton
                "tp-save-btn"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Save for later"
                    OnClick = Action.dispatch Msg.SaveForLater } ]

      let metaColumn =
        Fuaran.box
          "tp-pass-meta"
          { Defaults.box<Msg> with
              Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
              Role = BoxRole.Group
              Children =
                [ Fuaran.fact
                    "tp-size"
                    (if foreignMount then "This app is" else "Your app is")
                    (sizeText p.Encoded.Length)
                  |> Node.withEmphasis Emphasis.Loud
                  Fuaran.text
                    "tp-pass-caption"
                    (if foreignMount then
                       "the exact bytes that landed here – pass them on and the digest travels unchanged"
                     else
                       "re-encoded as you type – this QR is the app itself, not a link to it")
                  |> Node.withRole StyleRole.Caption
                  Fuaran.text "tp-pass-stub" (ticketStub p.Encoded)
                  |> Node.withRole StyleRole.Data
                  Fuaran.badge "tp-qr-note" { Label = TextSource.Literal qrNoteText }
                  |> Node.withTone qrNoteTone
                  Fuaran.box
                    "tp-pass-actions"
                    { Defaults.box<Msg> with
                        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                        Role = BoxRole.Group
                        Children = actionButtons } ] }

      [ Fuaran.box
          "tp-pass-row"
          { Defaults.box<Msg> with
              Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
              Role = BoxRole.Group
              Children = qrNodeList @ [ metaColumn ] } ]
    | None -> [ Fuaran.text "tp-pass-encoding" "encoding…" ]

  let passPanel =
    Fuaran.box
      "tp-pass"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "Fuaran Teleport · live boarding pass")
          Children = passBodyNodes @ tamperStripNodes }
    |> Node.withSurface SurfaceRole.Region
    |> Node.withAppearance Appearance.Outline

  let pasteRow =
    Fuaran.box
      "tp-paste-row"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
          Role = BoxRole.Group
          Children =
            [ Fuaran.filters
                "tp-paste-filter"
                [ { Name = "tp-paste"
                    Label = TextSource.Literal "Paste a teleported app here (an FT1.… string, or a whole link)"
                    Kind =
                      FormFieldKind.textAreaControl (
                        Binding.Static(Some m.PasteText),
                        3,
                        Msg.SetPasteText >> Action.dispatch
                      ) } ]
              Fuaran.primaryButton
                "tp-materialize-btn"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Materialize"
                    Disabled = Some(Binding.Static(Some(m.PasteText.Trim() = "")))
                    OnClick = Action.dispatch Msg.MaterializePasted } ] }

  let stringDrawerChildren =
    [ yield
        Fuaran.text
          "tp-string-note"
          "This is the entire application. Keep it in a text file for a year, send it over any channel that carries text, then paste it back below – or into any conformant host."
      match m.Pass with
      | Some(Ok p) ->
        yield
          Fuaran.box
            "tp-string-encoded-row"
            { Defaults.box<Msg> with
                Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
                Role = BoxRole.Group
                Children =
                  [ Fuaran.codeBlock "tp-string-code" "text" p.Encoded
                    Fuaran.secondaryButton
                      "tp-copy-string"
                      { Defaults.button<Msg> with
                          Label =
                            TextSource.Literal(
                              if m.Copied = Some "string" then
                                "Copied ✓"
                              else
                                "Copy the app"
                            )
                          OnClick = Action.dispatch Msg.CopyString } ] }
      | _ -> ()
      yield pasteRow ]

  let stringDrawer =
    Fuaran.disclosure
      "tp-string-drawer"
      { Defaults.disclosure<Msg> with
          Heading = TextSource.Literal "The app as a string – no page, no URL, just the value"
          Children = stringDrawerChildren }
    |> Exhibit.part "wire"

  let arrivalBannerNodes =
    match m.Arrival with
    | Arrival.Received(digest, bytes) ->
      let msgChildren =
        [ yield
            Fuaran.callout
              "tp-arrival-ok"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal("⚡ This app just materialized from " + sizeText bytes + "."))
                  Body =
                    TextSource.Literal(
                      sprintf
                        "Integrity verified – digest %s…. Same step, same fields; no account, no session, no upload."
                        (digest.Substring(0, 8))
                    ) }
            |> Node.withTone ToneVariant.Success
          if hasOpener () then
            yield
              Fuaran.secondaryButton
                "tp-hop-back"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Edit something, then hop it back ↩"
                    OnClick = Action.dispatch Msg.HopItBack } ]

      [ Fuaran.box
          "tp-arrival-banner"
          { Defaults.box<Msg> with
              Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
              Role = BoxRole.Group
              Children = msgChildren } ]
    | Arrival.Failed msg ->
      [ Fuaran.callout
          "tp-arrival-err"
          { Defaults.callout with
              Heading = Some(TextSource.Literal "Couldn't resume")
              Body = TextSource.Literal msg }
        |> Node.withTone ToneVariant.Critical ]
    | Arrival.None -> []

  let savedBannerNodes =
    if m.SavedExists then
      [ Fuaran.callout
          "tp-saved-note"
          { Defaults.callout with
              Heading = Some(TextSource.Literal "Saved session on this device")
              Body = TextSource.Literal "You have a saved session on this device." }
        |> Node.withTone ToneVariant.Info
        Fuaran.box
          "tp-saved-actions"
          { Defaults.box<Msg> with
              Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
              Role = BoxRole.Group
              Children =
                [ Fuaran.primaryButton
                    "tp-resume-saved"
                    { Defaults.button<Msg> with
                        Label = TextSource.Literal "Resume"
                        OnClick = Action.dispatch Msg.ResumeSaved }
                  Fuaran.secondaryButton
                    "tp-discard-saved"
                    { Defaults.button<Msg> with
                        Label = TextSource.Literal "Discard"
                        OnClick = Action.dispatch Msg.DiscardSaved } ] } ]
    else
      []

  let wireDrawerNodes =
    match m.Pass with
    | Some(Ok p) ->
      [ Exhibit.wireDrawerTree "tp-wire-drawer" "What's inside – the app tree, human-readable" p.TreeJson ]
    | _ -> []

  let body =
    arrivalBannerNodes
    @ savedBannerNodes
    @ [ livePane; passPanel; stringDrawer ]
    @ wireDrawerNodes

  let honestyNotes =
    [ if m.Bare then
        yield
          "What this page shipped with: a player – the same Fuaran renderer every host runs – plus this demo's wizard controls. What it did NOT ship with is an application: the app you see, its tree and its state, arrived as the bytes in this page's URL fragment, digest-verified on the way in."
      yield
        "The QR, the link, and the string are the same few hundred bytes: the whole app – its typed tree and live state – deflate-compressed and digest-signed. Not a pointer to a session; there is no session, anywhere."
      yield
        "The bundle rides the URL fragment, which never leaves your browser – open the network tab and watch: the server only ever serves the player, and has no database to lose. If every server behind this site were wiped tonight, this QR would still resume tomorrow."
      yield
        "Integrity is checked, not promised – flip one byte (try it on the pass) and the bundle refuses to resume rather than resuming something subtly wrong."
      yield
        "Closures can't ride the wire – by design. Only declarative, wire-survivable actions live again after a hop, and every one still passes the host's default-deny gate on the way in. \"Continue on your phone\" isn't a feature here; it falls out of treating the app as data."
      yield
        "Two receivers demonstrate two different halves of the claim: the bare receiver is vacant until bytes arrive from the fragment; the TypeScript receiver is foreign, rendering an app the F# tier minted with no F# on the page." ]

  let honestyBox =
    Fuaran.box
      "px-honesty-tp"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "What actually travels")
          Children =
            [ Exhibit.pointsTree "tp-honesty-points" honestyNotes
              Fuaran.box
                "tp-honesty-links"
                { Defaults.box<Msg> with
                    Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 12)
                    Role = BoxRole.Group
                    Children =
                      [ Fuaran.link
                          "tp-gate-link"
                          (if m.Bare then "/#/pillar/machine" else "#/pillar/machine")
                          "Default-deny gate"
                        Fuaran.link "tp-bare-rcv-link" (receiverOrigin () + "/receiver.html") "Bare receiver"
                        Fuaran.link "tp-ts-rcv-link" (receiverOrigin () + "/ts-receiver.html") "TypeScript receiver" ] } ] }
    |> Exhibit.part "honesty"

  let rootTree =
    if m.Bare && not m.ArrivedLive then
      Fuaran.box
        "tp-receiver-vacant"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
            Role = BoxRole.Main
            Children =
              ([ Fuaran.badge "rcv-badge" { Label = TextSource.Literal "HOST 2 – VACANT" }
                 |> Node.withTone ToneVariant.Subdued
                 Fuaran.heading
                   "rcv-title"
                   { Defaults.heading with
                       Level = 1
                       Text = TextSource.Literal "Nothing is installed here." }
                 |> Node.withVoice FontVoice.Display
                 Fuaran.text
                   "rcv-line-1"
                   "This page ships a player – the Fuaran renderer – and no application. View source: there is no app on this host. When one arrives, it arrives as bytes."
                 Fuaran.text "rcv-waiting" "waiting for bytes…" |> Node.withRole StyleRole.Data ]
               @ arrivalBannerNodes
               @ [ Fuaran.box
                     "rcv-sibling"
                     { Defaults.box<Msg> with
                         Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                         Role = BoxRole.Group
                         Children =
                           [ Fuaran.text
                               "rcv-line-2"
                               "This host proves the app was not already here. Its sibling proves no F# is needed to render it:"
                             Fuaran.link "rcv-ts-link" (receiverOrigin () + "/ts-receiver.html") "TypeScript receiver" ] }
                   Fuaran.text "rcv-hint" "Scan a boarding pass to land an app on this host – or paste one:"
                   pasteRow ]) }
    elif m.Bare then
      Fuaran.box
        "tp-receiver-page"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
            Role = BoxRole.Main
            Children =
              ([ Fuaran.badge "rcv-badge-ok" { Label = TextSource.Literal "HOST 2 – an app materialized here" }
                 |> Node.withTone ToneVariant.Success ]
               @ body
               @ [ honestyBox ]) }
    else
      Exhibit.frameTree
        "tp"
        "Teleport"
        (Exhibit.ledeTree
          "px-lede-tp"
          "Fill in this app on your laptop. Scan the boarding pass on your phone – same step, mid-interaction. The QR isn't a link to the app; it is the app, re-encoded live as you type.")
        body
        honestyBox

  TreeView.ofTree rootTree

let private componentOf
  (bare: bool)
  : Component<string, ModelWithResume, Msg, TeleportEffect, TeleportResource, TreeView<Msg>> =
  { Init =
      fun flags ->
        let m, steps = initComponent bare flags
        { Core = m; PendingResume = false }, steps
    Update = updateWithResume
    Resources =
      fun _ ->
        Map
          [ ResourceKey [ "location" ], TeleportResource.Browser(StandardResource.Location "teleport-hash")
            ResourceKey [ "message" ], TeleportResource.WindowMessage ]
    View = viewState }

let private makeInterpreter (dom: Dom) : Interpreter<Msg, TeleportEffect, TeleportResource> =
  let own =
    Interpreter.create
      TeleportProtocol.customKinds
      (TeleportProtocol.handleEffect dom)
      (TeleportProtocol.startResource dom)

  StandardInterpreter.embed
    dom
    Msg.BrowserAnswer
    (function
    | TeleportEffect.Browser e -> Some e
    | _ -> None)
    (function
    | TeleportResource.Browser r -> Some r
    | _ -> None)
    own

/// Manifest declared eagerly by the registry before lazy chunk load.
let manifest: ChildManifest =
  { Id = "teleport"
    Kinds = TeleportProtocol.customKinds
    Uses = Standard.kinds |> List.map _.Id }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  let dom = Live.dom ()

  ChildBody.erase (TeleportProtocol.handleEffect dom) (TeleportProtocol.startResource dom) (componentOf false)
  |> ChildBody.mapView (TreeView.map box)

/// Standalone receiver MVU mount for `/receiver.html` (uses `BoxRole.Main`).
let mountReceiver (containerId: string) (runtime: Fuaran.UI.Renderer.Runtime.IFuaranRuntime) : unit =
  let dom = Live.dom ()

  let configure (ctx: Fuaran.UI.Renderer.Render.RenderContext<Msg>) : Fuaran.UI.Renderer.Render.RenderContext<Msg> =
    { ctx with
        Runtime = runtime
        Policy =
          { ctx.Policy with
              Egress = Fuaran.UI.Renderer.Sanitize.denyNonLocalEgress } }

  Live.treesWith
    configure
    containerId
    Fuaran.MVU.React.Attach.Fresh
    (Live.host ignore)
    (componentOf true)
    (makeInterpreter dom)
    "receiver"
  |> ignore
