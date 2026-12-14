module Fuaran.Showcase.GoSessions

// ============================================================================
//  Go sessions – the same playground identity in a new key: BYOK becomes BYOS.
//  Pillar: "one wire, many worlds".
//
//  A Go session server is another world speaking the same wire. This page puts
//  that story on the playground in its two honest forms:
//
//   1. RECORDED REPLAY (zero setup, no server). A canned recording of the demo
//      binary's scripted run – the actual resolved-projection frames the Go core
//      served (first paint -> $state write -> valid op -> a validator reject that
//      keeps the last good tree) – stepped through THIS renderer. Fetched by the page
//      from its recorded artefact; labelled as recorded, never live.
//
//   2. BYOS LIVE-CONNECT. "Run one binary", then the page connects to
//      http://localhost:14050 and drives the live session end to end: it renders
//      the resolved projection, sends interactions, and re-renders per response –
//      surfacing the typed validator reject and the kept last-good tree. The
//      distribution constraint IS the demo: the server is one binary you just ran.
//
//  Both modes render by DECODING the core's resolved-projection wire JSON and
//  drawing it through the F# Fuaran.UI.Renderer – the site is exhibit zero. The
//  resolved projection folds scalar Transforms to literals but leaves $state
//  slots unresolved, so the current $state values ride alongside (a per-frame
//  `states` map in the artefact; the client's own writes in BYOS) and seed the
//  renderer's binding sources – a decode-only surface with no evaluator.
//
//  Boundary: the server's public framing is "a Go session surface of the Fuaran
//  UI wire format, over the Rust reference core" – never "conformant host". No
//  private sibling / product name appears here or in the recorded artefact.
//
//  The view is a pure tree. The recording's fetch and every BYOS request are
//  commands, the replay's auto-advance is a timer resource that runs only while
//  playing, and each answer arrives as a message and lives in the model.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.Live.Interop

module Decode = Fuaran.UI.Ops.JsonDecode

// ─── small JS interop (tryParseJson / field / fetchText: shared/Interop.fs) ───

[<Emit("(function(){ var v = ($0==null?null:$0[$1]); return Array.isArray(v)?v:[]; })()")>]
let private fieldArr (o: obj) (k: string) : obj[] = jsNative

[<Emit("JSON.stringify($0)")>]
let private stringify (o: obj) : string = jsNative

[<Emit("Object.keys($0 || {})")>]
let private objKeys (o: obj) : string[] = jsNative

let private gStr (o: obj) (k: string) : string =
  let v = field o k
  if isNull (box v) then "" else string v

// ─── replay artefact: pure parsing (testable across the Fable boundary) ───────
//
// The artefact is regenerable from the demo binary (`--record <dir>`), never
// hand-authored. These project its shape to flat values a headless test asserts on
// and the page consumes.

/// The recorded artefact's id; the page fetches it from ./replays/<id>.json itself.
[<Literal>]
let replayId = "go-sessions"

/// Parse the artefact JSON. Returns `null` for anything malformed – the page maps
/// that to a Missing state (an honest absent view, never fabricated success).
let parseArtefact (json: string) : obj = tryParseJson json

/// The frames array (empty for a malformed / frameless artefact).
let private frames (art: obj) : obj[] = fieldArr art "frames"

/// How many frames the artefact carries.
let frameCount (art: obj) : int = (frames art).Length

let private frameAt (art: obj) (i: int) : obj =
  let fs = frames art
  if i >= 0 && i < fs.Length then fs.[i] else null

/// A frame's resolved-projection wire JSON (the tree the renderer draws), or "".
let frameResolvedJson (art: obj) (i: int) : string =
  let r = field (frameAt art i) "resolved"
  if isNull (box r) then "" else stringify r

/// A frame's human label (the interaction narration).
let frameLabel (art: obj) (i: int) : string = gStr (frameAt art i) "label"

/// A frame's interaction event kind ("load" | "setState" | "applyOp").
let frameActionKind (art: obj) (i: int) : string =
  gStr (field (frameAt art i) "action") "kind"

/// Does this frame carry a validator reject?
let frameIsReject (art: obj) (i: int) : bool =
  not (isNull (box (field (frameAt art i) "reject")))

/// The typed reject code on a reject frame, or "".
let frameRejectCode (art: obj) (i: int) : string =
  gStr (field (frameAt art i) "reject") "code"

/// The reject detail message on a reject frame, or "".
let frameRejectMessage (art: obj) (i: int) : string =
  gStr (field (frameAt art i) "reject") "message"

/// A frame's `$state` values, as a `Map<string, obj>` for the binding sources –
/// the resolved projection leaves State slots unresolved, so these carry the
/// current values the renderer folds in (a decode-only surface, no evaluator).
let private frameStateMap (art: obj) (i: int) : Map<string, obj> =
  let states = field (frameAt art i) "states"

  if isNull (box states) then
    Map.empty
  else
    Map.ofList [ for k in objKeys states -> k, box (field states k) ]

// ─── BYOS client: pure request builders + response parsing (testable) ─────────
//
// The client logic – URL construction, request bodies, envelope parsing, reject
// and connection-refused detection – is pure F# so the vitest suite covers it
// against a stubbed local endpoint. Only the fetch itself is interop.

let sessionUrl (baseUrl: string) : string =
  baseUrl.TrimEnd('/') + "/api/v1/session"

let stateUrl (baseUrl: string) : string = baseUrl.TrimEnd('/') + "/api/v1/state"
let opUrl (baseUrl: string) : string = baseUrl.TrimEnd('/') + "/api/v1/op"

/// The POST body for a `$state` write: `{"key":…,"value":<raw json>}`. `valueJson`
/// is a raw JSON literal (e.g. "7500"), embedded verbatim as the core expects.
let stateRequestBody (key: string) (valueJson: string) : string =
  sprintf "{\"key\":%s,\"value\":%s}" (stringify key) valueJson

/// The POST body for an op: `{"op":<wire TreeOp>}`, the op embedded verbatim.
let opRequestBody (opJson: string) : string = sprintf "{\"op\":%s}" opJson

/// The flat outcome of a BYOS call – a cross-boundary-friendly object the page and
/// the tests both read: `kind` is one of "ok" | "reject" | "error" | "refused".
[<Emit("{ kind: $0, resolved: $1, rejectCode: $2, rejectMessage: $3, error: $4 }")>]
let private mkResult
  (kind: string)
  (resolved: string)
  (rejectCode: string)
  (rejectMessage: string)
  (error: string)
  : obj =
  jsNative

let private okResult (resolved: string) = mkResult "ok" resolved "" "" ""
let private rejectResult (resolved: string) (code: string) (msg: string) = mkResult "reject" resolved code msg ""
let private errorResult (msg: string) = mkResult "error" "" "" "" msg
let private refusedResult (msg: string) = mkResult "refused" "" "" "" msg

/// Parse a v1 apiResponse envelope text into the flat outcome. Pure – the heart of
/// the client logic the stubbed-endpoint test exercises. `status` is the HTTP
/// status (0 signals a network error / connection refused from the fetch wrapper).
let parseApiResponse (status: int) (text: string) : obj =
  if status = 0 then
    refusedResult (if text = "" then "the connection was refused" else text)
  else
    let o = tryParseJson text

    if isNull (box o) then
      errorResult (sprintf "the server response was not valid JSON (HTTP %d)" status)
    else
      let reject = field o "reject"
      let resolvedRaw = field o "resolved"

      let resolved =
        if isNull (box resolvedRaw) then
          ""
        else
          stringify resolvedRaw

      if not (isNull (box reject)) then
        rejectResult resolved (gStr reject "code") (gStr reject "message")
      elif unbox<bool> (field o "ok") then
        okResult resolved
      else
        let e = gStr o "error"

        errorResult (
          if e = "" then
            sprintf "the server reported a failure (HTTP %d)" status
          else
            e
        )

// The one interop point: fetch → `{status, text}`, a network error mapped to
// status 0 so `parseApiResponse` reports it as refused. Global fetch is present in
// the browser and in the Node test environment.
[<Emit("fetch($0, $1).then(function(r){ return r.text().then(function(t){ return { status: r.status, text: t }; }); }).catch(function(e){ return { status: 0, text: String(e && e.message ? e.message : e) }; })")>]
let private rawFetch (url: string) (init: obj) : JS.Promise<obj> = jsNative

// A single-argument mapper so Fable calls it as f(x) across the .then boundary
// (a curried F# function would be miscalled). Reads the {status,text} pair.
let private parseResp (resp: obj) : obj =
  parseApiResponse (unbox<int> (field resp "status")) (unbox<string> (field resp "text"))

// Promise .then combinators (this project doesn't reference the Fable.Promise CE,
// so the two we need are thin Emit wrappers over the native method).
[<Emit("$0.then($1)")>]
let private promiseThen (p: JS.Promise<obj>) (f: obj -> obj) : JS.Promise<obj> = jsNative

[<Emit("$0.then($1)")>]
let private promiseIter (p: JS.Promise<obj>) (f: obj -> unit) : unit = jsNative

let private runFetch (url: string) (init: obj) : JS.Promise<obj> =
  promiseThen (rawFetch url init) parseResp

let private postInit (body: string) : obj =
  createObj
    [ "method" ==> "POST"
      "headers" ==> createObj [ "Content-Type" ==> "application/json" ]
      "body" ==> body ]

/// GET the current session projection.
let byosGetSession (baseUrl: string) : JS.Promise<obj> =
  runFetch (sessionUrl baseUrl) (createObj [])

/// POST a `$state` write.
let byosPostState (baseUrl: string) (key: string) (valueJson: string) : JS.Promise<obj> =
  runFetch (stateUrl baseUrl) (postInit (stateRequestBody key valueJson))

/// POST an op (valid or a deliberate reject).
let byosPostOp (baseUrl: string) (opJson: string) : JS.Promise<obj> =
  runFetch (opUrl baseUrl) (postInit (opRequestBody opJson))

// The two preset interactions the BYOS controls drive (mirroring the recorded
// script): one valid structural op, one deliberate validator reject.
[<Literal>]
let private editHeadlineOp =
  """{"$type":"EditNode","newKind":{"$type":"Markdown","text":{"$type":"Literal","text":"Investigating incident"}},"target":"headline"}"""

[<Literal>]
let private invalidOp =
  """{"$type":"EditNode","newKind":{"$type":"NotAKind"},"target":"headline"}"""

[<Literal>]
let defaultBaseUrl = "http://localhost:14050"

// ─── the page model ───────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Mode =
  | Replay
  | Byos

[<RequireQualifiedAccess>]
type private ReplayLoad =
  | Loading
  | Loaded of obj // the parsed artefact
  | Missing of string

[<RequireQualifiedAccess>]
type private Conn =
  | Idle
  | Busy
  | Live of string // the current resolved wire JSON
  | Refused of string

/// A BYOS call's flat outcome (`parseApiResponse`), read into F# in the performer.
type private Outcome =
  { Kind: string
    Resolved: string
    RejectCode: string
    RejectMessage: string
    Error: string }

type private Model =
  {
    Mode: Mode
    Load: ReplayLoad
    Step: int
    Playing: bool
    BaseUrl: string
    Conn: Conn
    /// The client's own `$state` writes: the resolved projection leaves `$state`
    /// slots unresolved, so the client owns the values it set.
    ClientState: Map<string, obj>
    Reject: (string * string) option
  }

[<RequireQualifiedAccess>]
type private Msg =
  | SelectMode of string
  | ReplayFetched of string
  | ReplayFailed of string
  | Prev
  | Next
  | PlayPause
  | Tick
  | SetBaseUrl of string
  | Connect
  | WriteRevenue
  | ApplyValid
  | ApplyInvalid
  | Answered of Outcome
  | NoOp

[<RequireQualifiedAccess>]
type private ByosRequest =
  | GetSession of baseUrl: string
  | PostState of baseUrl: string * key: string * valueJson: string
  | PostOp of baseUrl: string * opJson: string

[<RequireQualifiedAccess>]
type private GoEffect =
  | FetchReplay
  | Byos of ByosRequest

[<RequireQualifiedAccess>]
type private GoResource = | Autoplay

/// The pause between two replay frames while playing.
[<Literal>]
let private FrameMs = 1600

let private outcomeOf (result: obj) : Outcome =
  { Kind = gStr result "kind"
    Resolved = gStr result "resolved"
    RejectCode = gStr result "rejectCode"
    RejectMessage = gStr result "rejectMessage"
    Error = gStr result "error" }

let private inv (id: string) (args: string option) : Invocation =
  { Kind = id
    Args = args
    Destination = Local }

let private handle (eff: GoEffect) : Handled<Msg> =
  match eff with
  | GoEffect.FetchReplay ->
    { Invocation = inv "go-sessions/fetch-replay" (Some replayId)
      Perform =
        fun _ ->
          Reply(fun deliver ->
            fetchText
              (sprintf "./replays/%s.json" replayId)
              (Msg.ReplayFetched >> deliver "ok")
              (Msg.ReplayFailed >> deliver "err")) }
  | GoEffect.Byos request ->
    let call, promise =
      match request with
      | ByosRequest.GetSession b -> "session", byosGetSession b
      | ByosRequest.PostState(b, key, value) -> "state", byosPostState b key value
      | ByosRequest.PostOp(b, op) -> "op", byosPostOp b op

    { Invocation = inv "go-sessions/byos" (Some call)
      Perform = fun _ -> Reply(fun deliver -> promiseIter promise (outcomeOf >> Msg.Answered >> deliver "answer")) }

[<Emit("setInterval($0,$1)")>]
let private setInterval (cb: unit -> unit) (ms: int) : int = jsNative

[<Emit("clearInterval($0)")>]
let private clearInterval (id: int) : unit = jsNative

let private startResource (_key: ResourceKey) (res: GoResource) : Started<Msg> =
  match res with
  | GoResource.Autoplay ->
    { Invocation = inv "go-sessions/autoplay" None
      Start =
        fun emit ->
          let timer = setInterval (fun () -> emit "tick" Msg.Tick) FrameMs

          { new IDisposable with
              member _.Dispose() = clearInterval timer } }

let private init (_flags: string) : Model * Step<Msg, GoEffect> list =
  { Mode = Mode.Replay
    Load = ReplayLoad.Loading
    Step = 0
    Playing = false
    BaseUrl = defaultBaseUrl
    Conn = Conn.Idle
    ClientState = Map.empty
    Reject = None },
  [ Do GoEffect.FetchReplay ]

let private frameTotal (model: Model) : int =
  match model.Load with
  | ReplayLoad.Loaded art -> frameCount art
  | _ -> 0

/// The frame on show, clamped to the recording.
let private frameIndex (model: Model) : int =
  let count = frameTotal model
  if count = 0 then 0 else max 0 (min model.Step (count - 1))

let private send (model: Model) (request: ByosRequest) : Model * Step<Msg, GoEffect> list =
  { model with Conn = Conn.Busy }, [ Do(GoEffect.Byos request) ]

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, GoEffect> list =
  let count = frameTotal model
  let i = frameIndex model

  match msg with
  | Msg.SelectMode "byos" ->
    { model with
        Mode = Mode.Byos
        Playing = false },
    []
  | Msg.SelectMode _ -> { model with Mode = Mode.Replay }, []
  | Msg.ReplayFetched text ->
    match box (parseArtefact text) with
    | null ->
      { model with
          Load = ReplayLoad.Missing "the recording could not be parsed" },
      []
    | art ->
      { model with
          Load = ReplayLoad.Loaded art },
      []
  | Msg.ReplayFailed err ->
    { model with
        Load = ReplayLoad.Missing(sprintf "no recording available (%s)" err) },
    []
  | Msg.Prev ->
    { model with
        Playing = false
        Step = max 0 (i - 1) },
    []
  | Msg.Next ->
    { model with
        Playing = false
        Step = min (count - 1) (i + 1) },
    []
  | Msg.PlayPause when count > 0 && i >= count - 1 -> { model with Step = 0; Playing = true }, []
  | Msg.PlayPause ->
    { model with
        Playing = not model.Playing },
    []
  | Msg.Tick when model.Playing && i < count - 1 ->
    let next = i + 1
    // Stop at the last frame.
    { model with
        Step = next
        Playing = next < count - 1 },
    []
  | Msg.Tick -> { model with Playing = false }, []
  | Msg.SetBaseUrl url -> { model with BaseUrl = url }, []
  | Msg.Connect ->
    send
      { model with
          ClientState = Map.empty
          Reject = None }
      (ByosRequest.GetSession model.BaseUrl)
  | Msg.WriteRevenue ->
    send
      { model with
          ClientState = Map.ofList [ "revenue", box 7500 ] }
      (ByosRequest.PostState(model.BaseUrl, "revenue", "7500"))
  | Msg.ApplyValid -> send model (ByosRequest.PostOp(model.BaseUrl, editHeadlineOp))
  | Msg.ApplyInvalid -> send model (ByosRequest.PostOp(model.BaseUrl, invalidOp))
  | Msg.Answered o ->
    match o.Kind with
    | "ok" ->
      { model with
          Reject = None
          Conn = Conn.Live o.Resolved },
      []
    | "reject" ->
      // The kept last-good tree rides the reject.
      { model with
          Reject = Some(o.RejectCode, o.RejectMessage)
          Conn = Conn.Live o.Resolved },
      []
    | _ ->
      { model with
          Conn = Conn.Refused o.Error },
      []
  | Msg.NoOp -> model, []

// ─── the view ─────────────────────────────────────────────────────────────────

let private callout (id: string) (tone: ToneVariant) (heading: string) (body: string) : Node<Msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private stack (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Group
        Children = children }

let private button make (id: string) (label: string) (msg: Msg) (disabled: bool) : Node<Msg> =
  make
    id
    { Defaults.button with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg
        Disabled = (if disabled then Some(Binding.Static(Some true)) else None) }

let private modeBadge (id: string) (live: bool) : Node<Msg> =
  Fuaran.badge
    id
    { Label =
        TextSource.Literal(
          if live then
            "Live – driving your local binary"
          else
            "Recorded – no server running"
        ) }
  |> Node.withTone (if live then ToneVariant.Success else ToneVariant.Subdued)

/// A resolved-projection wire tree, decoded and placed in the page, with the given
/// `$state` values as its sources. A decode failure surfaces honestly.
let private resolvedNode (id: string) (resolvedJson: string) : Node<Msg> =
  match Decode.decodeNodeObj resolvedJson with
  | Error e -> callout (id + "-decode-err") ToneVariant.Critical "The wire did not decode" e.Message
  | Ok node -> stack id [ node |> Node.mapMsg (fun _ -> Msg.NoOp) ]

let private replayPane (model: Model) : Node<Msg> =
  match model.Load with
  | ReplayLoad.Loading -> Fuaran.markdown "gs-loading" "_Loading the recorded session…_"
  | ReplayLoad.Missing reason -> callout "gs-missing" ToneVariant.Subdued "Replay unavailable" reason
  | ReplayLoad.Loaded art ->
    let count = frameCount art

    if count = 0 then
      Fuaran.markdown "gs-empty" "_The recording has no frames._"
    else
      let i = frameIndex model
      let atReject = frameIsReject art i

      stack
        "gs-panel"
        [ yield
            row
              "gs-strip"
              [ modeBadge "gs-badge" false
                Fuaran.text "gs-frame-counter" (sprintf "Frame %d of %d" (i + 1) count) ]
          yield
            row
              "gs-controls"
              [ button Fuaran.secondaryButton "gs-prev" "‹ Prev" Msg.Prev (i <= 0)
                button
                  Fuaran.primaryButton
                  "gs-play"
                  (if model.Playing then "❚❚ Pause"
                   elif i >= count - 1 then "↻ Replay"
                   else "▶ Play")
                  Msg.PlayPause
                  false
                button Fuaran.secondaryButton "gs-next" "Next ›" Msg.Next (i >= count - 1) ]
          yield
            callout
              "gs-narration"
              (if atReject then ToneVariant.Critical else ToneVariant.Info)
              (sprintf "Step %d – %s" i (frameActionKind art i))
              (frameLabel art i)
          if atReject then
            yield
              callout
                "gs-reject"
                ToneVariant.Critical
                (sprintf "Validator reject – %s" (frameRejectCode art i))
                (sprintf "%s – the op never applied; the last good tree below is unchanged." (frameRejectMessage art i))
          yield resolvedNode (sprintf "gs-frame-%d" i) (frameResolvedJson art i) ]

let private byosIdle: Node<Msg> =
  Fuaran.markdown
    "gs-byos-idle"
    "**Getting started** – this page never talks to a hosted service; it becomes the client for a server *you* run. Everything below happens between your browser and your own machine.\n\n\
1. **Get the server.** Check out the `fuaran-go-sessions` repository (the “Run it yourself” panel below has the details).\n\
2. **Build and run it** – one binary, listening on `http://localhost:14050`. The exact commands are in the panel below; the repository `README.md` is the authoritative walkthrough.\n\
3. **Press Connect.** Leave the address as-is unless you started the server elsewhere. Your browser may ask permission for a local-network connection – that grant is between you and your browser.\n\
4. **Drive it.** Once connected: write a live `$state` value, apply a valid op, then apply an *invalid* one – the server's validator rejects it with a typed error and keeps the last good tree.\n\n\
_Not connected yet. Start the binary, then **Connect**._"

let private byosPane (model: Model) : Node<Msg> =
  let busy = (model.Conn = Conn.Busy)

  let connectBar =
    row
      "gs-connect-bar"
      [ Fuaran.filters
          "gs-server"
          [ { Name = "server"
              Label = TextSource.Literal "Server"
              Kind = FormFieldKind.textControl (Binding.Static(Some model.BaseUrl), Msg.SetBaseUrl >> Action.dispatch) } ]
        button Fuaran.primaryButton "gs-connect" (if busy then "Connecting…" else "Connect") Msg.Connect busy ]

  let permissionNote =
    callout
      "gs-perm"
      ToneVariant.Info
      "Your browser may ask permission"
      "A page served over https connecting to a program on your own machine triggers the browser's local-network access prompt. Allow it to let the page reach the binary. If you decline – or nothing is running – the connection is refused and you can fall back to the recorded replay, which needs no server."

  let body =
    match model.Conn with
    | Conn.Idle -> byosIdle
    | Conn.Busy -> Fuaran.markdown "gs-byos-busy" "_Talking to the server…_"
    | Conn.Refused err ->
      callout
        "gs-refused-callout"
        ToneVariant.Warning
        "Couldn’t reach the server"
        (sprintf
          "%s. Check the binary is running and the address is right, or switch to the recorded replay – it needs no server."
          (if err = "" then "The connection was refused" else err))
    | Conn.Live resolved ->
      stack
        "gs-live"
        [ yield row "gs-live-strip" [ modeBadge "gs-live-badge" true ]
          yield
            Fuaran.markdown
              "gs-live-hint"
              "_Each button sends a real request to your binary; the tree below re-renders from your server's response._"
          yield
            row
              "gs-live-controls"
              [ button Fuaran.secondaryButton "gs-write" "Write $state.revenue = 7500" Msg.WriteRevenue busy
                button Fuaran.secondaryButton "gs-valid" "Apply valid op (edit headline)" Msg.ApplyValid busy
                button Fuaran.secondaryButton "gs-invalid" "Apply invalid op (expect reject)" Msg.ApplyInvalid busy
                |> Node.withTone ToneVariant.Critical ]
          match model.Reject with
          | Some(code, msg) ->
            yield
              callout
                "gs-byos-reject"
                ToneVariant.Critical
                (sprintf "Validator reject – %s" code)
                (sprintf "%s – the last good tree below is unchanged." msg)
          | None -> ()
          yield resolvedNode "gs-live-tree" resolved ]

  stack "gs-byos" [ connectBar; permissionNote; body ]

let private runItYourself: Node<Msg> =
  Fuaran.disclosure
    "gs-run"
    { Defaults.disclosure<Msg> with
        Heading = TextSource.Literal "Run it yourself – one binary"
        Children =
          [ Fuaran.markdown
              "gs-run-intro"
              "The server is one Go binary you run on your own machine. From a checkout of the fuaran-go repository:"
            Fuaran.codeBlock
              "gs-run-cmd"
              "powershell"
              "pwsh ./run.ps1 -SkipTests    # builds the core + stages its library\n$env:FUARAN_RS_LIB = (Resolve-Path ..\\fuaran-rs\\target\\release\\fuaran_rs.dll)\ngo run ./cmd/dashboard       # listens on http://localhost:14050"
            Fuaran.markdown
              "gs-run-more"
              "It serves the interactive HTML dashboard and the small JSON API this page drives (`/api/v1/session`, `/state`, `/op`). Full start + contract details live in the repository's `README.md` and `docs/BYOS-CONTRACT.md` – this panel links rather than duplicates them, so the instructions never drift." ] }

let private modeOptions: SelectOption list =
  [ ({ Value = "replay"
       Label = TextSource.Literal "Recorded replay" }
    : SelectOption)
    { Value = "byos"
      Label = TextSource.Literal "Bring your own server" } ]

/// The `$state` values the shown tree reads: the frame's recorded values in the
/// replay, the client's own writes against a live server.
let private sourcesOf (model: Model) : BindingSources =
  let state =
    match model.Mode, model.Load with
    | Mode.Replay, ReplayLoad.Loaded art -> frameStateMap art (frameIndex model)
    | Mode.Byos, _ -> model.ClientState
    | _ -> Map.empty

  { BindingSources.empty with
      State = state }

let private view (model: Model) : TreeView<Msg> =
  let modePicker =
    Fuaran.filters
      "gs-tabs"
      [ { Name = "mode"
          Label = TextSource.Literal "Mode"
          Kind =
            FormFieldKind.segmentedChoiceControl (
              Binding.Static(Some modeOptions),
              Binding.Static(
                Some(
                  match model.Mode with
                  | Mode.Replay -> "replay"
                  | Mode.Byos -> "byos"
                )
              ),
              Option.defaultValue "" >> Msg.SelectMode >> Action.dispatch
            ) } ]

  Exhibit.frameTree
    "gs"
    "Go Sessions – bring your own server"
    (Exhibit.ledeTree
      "px-lede-gs"
      "The playground's identity – client-only, no account, no server – extends symmetrically to **bring your own server**: the same static page becomes the client for a session server *you* run locally as one Go binary. Two honest modes below.")
    [ modePicker
      (match model.Mode with
       | Mode.Replay -> replayPane model
       | Mode.Byos -> byosPane model) ]
    runItYourself
  |> TreeView.create (sourcesOf model)

let private componentSpec: Component<string, Model, Msg, GoEffect, GoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources =
      fun model ->
        if model.Playing then
          Map [ ResourceKey [ "autoplay" ], GoResource.Autoplay ]
        else
          Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase handle startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
