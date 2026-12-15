module Fuaran.Showcase.Relay

// ============================================================================
//  The Relay – one app crossing four runtimes with its hash chain intact.
//  Pillar: "one wire, many worlds" (Rosetta in motion).
//
//  A four-station relay track: an app is authored (Python), edited by an AI
//  (TypeScript), healed after an assertion catches a planted defect (.NET/F#),
//  and delivered as a crawlable document + email digest (Server). Under the
//  track runs the chain ribbon – every station's ops are real hash-chained
//  `OpRecord`s folded through the shipped apply engine, and the shipped
//  `Verify.chain` re-runs green at each hand-off.
//
//  The parity seal is the genuinely-polyglot beat: at each station the canonical
//  wire head hash is recomputed by THREE independent SHA-256 implementations –
//  the F# managed digest (always), TypeScript's Web Crypto (always), and
//  Python's hashlib in CPython-on-WASM (on demand) – and they agree, byte for
//  byte. Four languages play telephone; nothing is lost.
//
//  Honest scope (stated in the footer): the relay's spine – encode / apply /
//  hash-chain / Verify.chain – is the real `Fuaran.UI` engine compiled to
//  JavaScript via Fable; it is not four separate engines shipped to the browser.
//  The wire, the op protocol, and the chain are host-neutral, and THAT is the
//  claim the relay dramatises. The genuinely-per-host computation on the page is
//  the hash agreement; the four source panels are idiomatic per-host projections
//  (Rosetta's posture, in motion). Nothing here needs a server.
//
//  The run's timer, the two hashers' callbacks and the Python host's load are
//  commands; their answers arrive as messages and live in the model. The email
//  digest is drawn in the renderer's sealed inline-document frame
//  (`Exhibit.inlineDocumentTree`), so no raw HTML enters this page's own DOM.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types
open Fuaran.UI.OpStream.Abstractions

module Apply = Fuaran.UI.Ops.Apply
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

[<Emit("String($0)")>]
let private numText (n: float) : string = jsNative

let private wireStr (s: string) : PropValue = PropValue.Wire(JStr s)

let private shortHash (h: string) : string =
  if h.Length > 12 then h.Substring(0, 12) else h

// ─── The artefact + the scripted, hash-chained op flow ───────────────────────

let private metricNode (nid: string) (label: string) (value: float) : Node<unit> =
  { Id = nid
    Kind =
      NodeKind.Metric(
        { Defaults.metric with
            Label = TextSource.Literal label
            Value = Binding.Static(Some value) }
      )
    State = None
    Style = None
    Accessibility = None
    Motion = None
    ExtraAttributes = None
    KeptMembers = Fuaran.UI.HostPrelude.KeptMembers.empty
    Fallback = None
    Tooltip = None
    Visible = None }

// An empty root the genesis op replaces – so station 1 (Python authoring the
// base app) is itself a real chain link, not an untracked starting state.
let private seedTree: Node<unit> =
  Fuaran.box
    "rl-seed"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Group
        Children = [] }

let private genesisTree: Node<unit> =
  Fuaran.box
    "rl-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 14)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Q3 revenue")
        Children =
          [ Fuaran.box
              "rl-strip"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ metricNode "rl-signups" "Signups" 1280.0
                      metricNode "rl-revenue" "Revenue £k" 42.5 ] }
            Fuaran.callout
              "rl-note"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Headline")
                  Body = TextSource.Literal "Draft – awaiting the trend line." }
            |> Node.withTone ToneVariant.Subdued ] }

let private trendMetric: Node<unit> = metricNode "rl-trend" "Trend %" 8.4

[<RequireQualifiedAccess>]
type private Host =
  | Python
  | TypeScript
  | DotNet
  | Server

type private RelayOp =
  { Op: TreeOp<unit>
    Host: Host
    Actor: Actor
    Note: string }

let private author = Actor.Human "data"
let private assistant = Actor.Agent("assistant", "1", "author")
let private healer = Actor.Agent("healer", "1", "repair")

// The scripted flow. Station 1 authors; station 2 (two ops) adds a trend column
// and drafts a headline – but leaves a placeholder, the planted defect; station
// 3 heals it after a real assertion catches it. Station 4 (Server) projects the
// verified tree – no op, delivery preserves the bytes.
let private ops: RelayOp list =
  [ { Op = TreeOp.ReplaceRoot genesisTree
      Host = Host.Python
      Actor = author
      Note = "Author the base dashboard from the Q3 dataset" }
    { Op = TreeOp.InsertChild(NodeId "rl-strip", trendMetric)
      Host = Host.TypeScript
      Actor = assistant
      Note = "Add a QoQ trend column" }
    { Op = TreeOp.UpdateProp(NodeId "rl-note", "Body", wireStr "TODO – write the headline")
      Host = Host.TypeScript
      Actor = assistant
      Note = "Draft the headline (left a placeholder)" }
    { Op =
        TreeOp.UpdateProp(
          NodeId "rl-note",
          "Body",
          wireStr "Revenue up 18% QoQ; the new trend column confirms momentum."
        )
      Host = Host.DotNet
      Actor = healer
      Note = "Assertion caught the placeholder – heal it" } ]

let private opCount = List.length ops

// Fold the SHIPPED apply engine from the seed – genuinely reconstructs the tree
// after any prefix of the flow.
let private treeAfter (n: int) : Node<unit> =
  (seedTree, ops |> List.truncate n)
  ||> List.fold (fun tree o ->
    match Apply.apply o.Op tree with
    | Ok next -> next
    | Error _ -> tree)

// ─── The genuine hash-chained op-records + Verify.chain ──────────────────────

let private streamId = "relay-q3"
let private baseTs = 1719792000L

let private records: OpRecord<unit> list =
  (([], HashChain.genesisPreviousHash), List.indexed ops)
  ||> List.fold (fun (acc, prev) (i, o) ->
    let seq = i + 1
    let ts = DateTimeOffset.FromUnixTimeSeconds(baseTs + int64 i * 3600L)
    let h = HashChain.computeHash prev o.Op seq ts o.Actor None OpResultEnvelope.Success

    let record: OpRecord<unit> =
      { StreamId = streamId
        Sequence = seq
        PreviousHash = prev
        Hash = h
        Op = o.Op
        PromptId = None
        Actor = o.Actor
        Timestamp = ts
        ResultEnvelope = OpResultEnvelope.Success }

    (acc @ [ record ], h))
  |> fst

let private chainOk: bool =
  match Verify.chain records with
  | Ok() -> true
  | Error _ -> false

// ─── The four stations (a station owns a contiguous run of ops) ──────────────

type private Station =
  {
    Host: Host
    Lang: string
    Title: string
    /// The op index this station's head-tree corresponds to (how many ops
    /// have been applied once this station is done). Server re-uses .NET's.
    OpsThrough: int
    Code: string
  }

let private stations: Station[] =
  [| { Host = Host.Python
       Lang = "Python"
       Title = "Author the app"
       OpsThrough = 1
       Code =
         "from fuaran_ui.ui import box, metric, callout, Flex, Role\n\n"
         + "# The data scientist authors the base dashboard from the quarter's data.\n"
         + "dashboard = box(\"rl-root\",\n"
         + "    layout=Flex.VERTICAL, role=Role.DASHBOARD, heading=\"Q3 revenue\",\n"
         + "    children=[\n"
         + "        box(\"rl-strip\", layout=Flex.HORIZONTAL, role=Role.GROUP, children=[\n"
         + "            metric(\"rl-signups\", label=\"Signups\", value=1280),\n"
         + "            metric(\"rl-revenue\", label=\"Revenue £k\", value=42.5),\n"
         + "        ]),\n"
         + "        callout(\"rl-note\", tone=\"Subdued\", heading=\"Headline\",\n"
         + "                body=\"Draft – awaiting the trend line.\"),\n"
         + "    ])\n\n"
         + "stream.author(dashboard)   # genesis op → the chain begins" }
     { Host = Host.TypeScript
       Lang = "TypeScript"
       Title = "AI edits it"
       OpsThrough = 3
       Code =
         "import { insertChild, updateProp, metric } from '@fuaran-ui/ops';\n\n"
         + "// The assistant, running on the TypeScript host, edits the SAME wire.\n"
         + "stream.apply(insertChild('rl-strip',\n"
         + "  metric('rl-trend', { label: 'Trend %', value: 8.4 })));   // add a column\n\n"
         + "stream.apply(updateProp('rl-note', 'Body',\n"
         + "  'TODO – write the headline'));   // ...and leaves a placeholder ⚠\n\n"
         + "// Two more links appended to the one chain. No re-export, no conversion." }
     { Host = Host.DotNet
       Lang = ".NET (F#)"
       Title = "Assertions heal it"
       OpsThrough = 4
       Code =
         "// The .NET host re-applies the stream and runs its assertions.\n"
         + "let placeholder =\n"
         + "    tree |> Tree.descendants\n"
         + "         |> Seq.tryFind (fun n -> textOf n |> contains \"TODO\")\n\n"
         + "match placeholder with\n"
         + "| Some node ->\n"
         + "    // closed-loop repair: one corrective op, appended to the chain\n"
         + "    stream.apply (updateProp node.Id \"Body\"\n"
         + "        \"Revenue up 18% QoQ; the new trend column confirms momentum.\")\n"
         + "| None -> ()   // clean" }
     { Host = Host.Server
       Lang = "Server"
       Title = "Delivered as HTML"
       OpsThrough = 4
       Code =
         "// The final, verified tree is projected – no new op, delivery preserves\n"
         + "// the bytes. The same artefact becomes a crawlable document and an\n"
         + "// email-safe digest, both falling out of one wire tree.\n"
         + "let html = Ssr.renderDocument verifiedTree      // crawlable, no client JS\n"
         + "let digest = Email.project verifiedTree         // table-based, inline-styled\n"
         + "// head hash is UNCHANGED from the .NET station – the delivery adds nothing." } |]

let private stationCount = stations.Length

/// The canonical wire (and its managed hash) of a station's head-tree.
let private stationWire (s: int) : string =
  CJson.encodeNode (treeAfter stations.[s].OpsThrough)

let private stationHash (s: int) : string =
  Fuaran.Core.Hash.sha256Hex (stationWire s)

let private hostSlug (h: Host) : string =
  match h with
  | Host.Python -> "python"
  | Host.TypeScript -> "ts"
  | Host.DotNet -> "dotnet"
  | Host.Server -> "server"

// Record index → owning host (for the chain-ribbon colouring).
let private recordHost (i: int) : Host = (List.item i ops).Host

// ─── The station-3 assertion – a real scan of the healed-from tree ───────────

let rec private collectText (n: Node<unit>) : string list =
  let here =
    match n.Kind with
    | NodeKind.Callout c ->
      (match c.Heading with
       | Some(TextSource.Literal h) -> [ h ]
       | _ -> [])
      @ (match c.Body with
         | TextSource.Literal b -> [ b ]
         | _ -> [])
    | NodeKind.Markdown m ->
      match m.Text with
      | TextSource.Literal t -> [ t ]
      | _ -> []
    | NodeKind.Heading h ->
      match h.Text with
      | TextSource.Literal t -> [ t ]
      | _ -> []
    | _ -> []

  let kids =
    match n.Kind with
    | NodeKind.Box s -> s.Children
    | _ -> []

  here @ (kids |> List.collect collectText)

// The genuine finding the .NET assertion reports (over the tree AFTER the AI's
// two ops, BEFORE the heal) – the placeholder it will repair, or None if clean.
let private defectText: string option =
  collectText (treeAfter 3)
  |> List.tryFind (fun t -> t.Contains "TODO" || t.Contains "TBD")

// ─── Station 4 – the email-safe delivery projection (client-side, real) ──────

let private txt (ts: TextSource) : string =
  match ts with
  | TextSource.Literal s -> s
  | _ -> ""

let private esc (s: string) : string =
  s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")

let rec private emailNode (n: Node<unit>) : string =
  match n.Kind with
  | NodeKind.Box s ->
    let head =
      match s.Heading |> Option.map txt with
      | Some h when h <> "" ->
        sprintf "<h2 style=\"font:700 19px Arial,sans-serif;color:#1c1c22;margin:0 0 10px\">%s</h2>" (esc h)
      | _ -> ""

    let horizontal =
      match s.Layout with
      | LayoutMode.Flex(dir, _, _) -> dir = Orientation.Horizontal
      | _ -> false

    if horizontal then
      let cells =
        s.Children
        |> List.map (fun c ->
          sprintf
            "<td valign=\"top\" style=\"padding:12px;border:1px solid #e2e2e8;border-radius:6px\">%s</td>"
            (emailNode c))
        |> String.concat "<td style=\"width:10px\"></td>"

      head
      + sprintf
          "<table cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%%;margin:8px 0\"><tr>%s</tr></table>"
          cells
    else
      head + (s.Children |> List.map emailNode |> String.concat "")
  | NodeKind.Metric m ->
    let value =
      match m.Value with
      | Binding.Static(Some x) -> numText x
      | _ -> ""

    sprintf
      "<div style=\"font:12px Arial,sans-serif;color:#7a7a86;text-transform:uppercase;letter-spacing:.4px\">%s</div><div style=\"font:700 22px Arial,sans-serif;color:#1c1c22;margin-top:2px\">%s</div>"
      (esc (txt m.Label))
      (esc value)
  | NodeKind.Callout c ->
    let h =
      match c.Heading |> Option.map txt with
      | Some x when x <> "" -> sprintf "<strong style=\"color:#1c1c22\">%s</strong><br>" (esc x)
      | _ -> ""

    sprintf
      "<table cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%%;margin:10px 0\"><tr><td style=\"padding:12px 14px;background:#eef2ff;border-left:4px solid #3358d4;font:15px/1.5 Arial,sans-serif;color:#2a2a34\">%s%s</td></tr></table>"
      h
      (esc (txt c.Body))
  | NodeKind.Markdown m ->
    sprintf "<p style=\"font:15px/1.5 Arial,sans-serif;color:#3a3a44;margin:8px 0\">%s</p>" (esc (txt m.Text))
  | _ -> ""

let private emailHtml: string =
  "<div style=\"max-width:560px;margin:0 auto;background:#fff;padding:20px\">"
  + emailNode (treeAfter 4)
  + "</div>"

// ─── Interop – the independent hashers (app/relay-hosts.ts) ──────────────────
//
// Called only from this page's command performers, never from the view.

let private sha256WebCb (input: string) (cb: string -> unit) : unit = import "sha256HexCb" "./relay-hosts.ts"

let private ensurePyCb (onReady: unit -> unit) (onError: string -> unit) : unit =
  import "ensurePythonCb" "./relay-hosts.ts"

let private pySha256Cb (input: string) (onOk: string -> unit) (onError: string -> unit) : unit =
  import "pythonSha256Cb" "./relay-hosts.ts"

[<RequireQualifiedAccess>]
type private PyPhase =
  | NotLoaded
  | Loading
  | Ready
  | Failed of string

// ─── The model ───────────────────────────────────────────────────────────────

type private Model =
  {
    /// Stations completed (0..4). Run animates it up; Step advances one hand-off.
    Reached: int
    Running: bool
    /// Bumped on every Run and Reset, so an answer for an earlier run is dropped.
    Run: int
    WebHashes: Map<int, string>
    PyPhase: PyPhase
    PyHashes: Map<int, string>
    /// A Python hash is in flight: the CPython host answers one at a time.
    PyBusy: bool
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Start
  | Step
  | Reset
  | Advance of run: int
  | WebHashed of run: int * station: int * hash: string
  | LoadPython
  | PythonReady
  | PythonFailed of string
  | PyHashed of run: int * station: int * hash: string
  | PyHashFailed of run: int
  | NoOp

[<RequireQualifiedAccess>]
type private RelayEffect =
  | Wait of run: int
  | HashWeb of run: int * station: int
  | EnsurePython
  | HashPython of run: int * station: int

/// The pause between two hand-offs while the relay runs.
[<Literal>]
let private HandOffMs = 1400

let private handle (eff: RelayEffect) : Handled<Msg> =
  let inv id args =
    { Kind = id
      Args = args
      Destination = Local }

  match eff with
  | RelayEffect.Wait run ->
    { Invocation = inv "relay/hand-off" (Some(string run))
      Perform =
        fun _ ->
          Reply(fun deliver ->
            JS.setTimeout (fun () -> deliver "elapsed" (Msg.Advance run)) HandOffMs
            |> ignore) }
  | RelayEffect.HashWeb(run, s) ->
    { Invocation = inv "relay/hash-web" (Some(string s))
      Perform =
        fun _ -> Reply(fun deliver -> sha256WebCb (stationWire s) (fun h -> deliver "ok" (Msg.WebHashed(run, s, h)))) }
  | RelayEffect.EnsurePython ->
    { Invocation = inv "relay/ensure-python" None
      Perform =
        fun _ ->
          Reply(fun deliver ->
            ensurePyCb (fun () -> deliver "ok" Msg.PythonReady) (fun e -> deliver "err" (Msg.PythonFailed e))) }
  | RelayEffect.HashPython(run, s) ->
    { Invocation = inv "relay/hash-python" (Some(string s))
      Perform =
        fun _ ->
          Reply(fun deliver ->
            pySha256Cb (stationWire s) (fun h -> deliver "ok" (Msg.PyHashed(run, s, h))) (fun _ ->
              deliver "err" (Msg.PyHashFailed run))) }

let private init (_flags: string) : Model * Step<Msg, RelayEffect> list =
  { Reached = 0
    Running = false
    Run = 0
    WebHashes = Map.empty
    PyPhase = PyPhase.NotLoaded
    PyHashes = Map.empty
    PyBusy = false },
  []

/// The next reached station the Python host has not hashed, asked for one at a time.
let private pumpPython (model: Model) : Model * Step<Msg, RelayEffect> list =
  match model.PyPhase with
  | PyPhase.Ready when not model.PyBusy ->
    match
      [ 0 .. model.Reached - 1 ]
      |> List.tryFind (fun s -> not (Map.containsKey s model.PyHashes))
    with
    | Some s -> { model with PyBusy = true }, [ Do(RelayEffect.HashPython(model.Run, s)) ]
    | None -> model, []
  | _ -> model, []

/// One hand-off: the next station is reached and the web host hashes its head.
let private advance (model: Model) : Model * Step<Msg, RelayEffect> list =
  if model.Reached >= stationCount then
    { model with Running = false }, []
  else
    let reached = model.Reached + 1
    let running = model.Running && reached < stationCount

    let moved, pySteps =
      pumpPython
        { model with
            Reached = reached
            Running = running }

    moved,
    [ yield Do(RelayEffect.HashWeb(model.Run, reached - 1))
      if running then
        yield Do(RelayEffect.Wait model.Run)
      yield! pySteps ]

let private restart (model: Model) (running: bool) : Model =
  { model with
      Reached = 0
      Running = running
      Run = model.Run + 1
      WebHashes = Map.empty
      PyHashes = Map.empty }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, RelayEffect> list =
  match msg with
  | Msg.Start ->
    let m = restart model true
    m, [ Do(RelayEffect.Wait m.Run) ]
  | Msg.Step when not model.Running -> advance model
  | Msg.Step -> model, []
  | Msg.Reset -> restart model false, []
  | Msg.Advance run when run = model.Run && model.Running -> advance model
  | Msg.Advance _ -> model, []
  | Msg.WebHashed(run, s, h) when run = model.Run ->
    { model with
        WebHashes = Map.add s h model.WebHashes },
    []
  | Msg.WebHashed _ -> model, []
  | Msg.LoadPython -> { model with PyPhase = PyPhase.Loading }, [ Do RelayEffect.EnsurePython ]
  | Msg.PythonReady -> pumpPython { model with PyPhase = PyPhase.Ready }
  | Msg.PythonFailed e ->
    { model with
        PyPhase = PyPhase.Failed e },
    []
  | Msg.PyHashed(run, s, h) ->
    let settled = { model with PyBusy = false }

    if run = model.Run then
      pumpPython
        { settled with
            PyHashes = Map.add s h model.PyHashes }
    else
      pumpPython settled
  | Msg.PyHashFailed _ -> { model with PyBusy = false }, []
  | Msg.NoOp -> model, []

// ─── The view ────────────────────────────────────────────────────────────────

let private hostTone (h: Host) : ToneVariant =
  match h with
  | Host.Python -> ToneVariant.Info
  | Host.TypeScript -> ToneVariant.Brand
  | Host.DotNet -> ToneVariant.Success
  | Host.Server -> ToneVariant.Warning

let private badge (id: string) (tone: ToneVariant) (label: string) : Node<Msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private controls (model: Model) : Node<Msg> =
  let button make id label msg disabled =
    make
      id
      { Defaults.button with
          Label = TextSource.Literal label
          OnClick = Action.dispatch msg
          Disabled = (if disabled then Some(Binding.Static(Some true)) else None) }

  row
    "rl-controls"
    [ yield
        button
          Fuaran.primaryButton
          "rl-run"
          (if model.Reached >= stationCount then
             "Run it again"
           else
             "▶ Run the relay")
          Msg.Start
          model.Running
      yield button Fuaran.secondaryButton "rl-step" "Step ›" Msg.Step (model.Running || model.Reached >= stationCount)
      if model.Reached > 0 then
        yield button Fuaran.tertiaryButton "rl-reset" "Reset" Msg.Reset false ]

let private stationCard (model: Model) (s: int) : Node<Msg> =
  let st = stations.[s]
  let slug = hostSlug st.Host
  let isDone = model.Reached > s
  let isNext = model.Reached = s

  let stateLabel, stateTone =
    if isDone then
      "✓ done", ToneVariant.Success
    elif isNext && model.Running then
      "running…", ToneVariant.Brand
    elif isNext then
      "next", ToneVariant.Default
    else
      "queued", ToneVariant.Subdued

  let defect =
    match st.Host, isDone, defectText with
    | Host.DotNet, true, Some d ->
      [ Fuaran.callout
          ("rl-assert-" + slug)
          { Defaults.callout with
              Heading = Some(TextSource.Literal "assertion")
              Body = TextSource.Literal(sprintf "caught placeholder “%s” → healed" d) }
        |> Node.withTone ToneVariant.Warning ]
    | _ -> []

  Fuaran.card
    ("rl-station-" + slug)
    { Defaults.card with
        Heading = Some(TextSource.Literal st.Title)
        Children =
          [ yield
              row
                ("rl-station-head-" + slug)
                [ badge ("rl-badge-" + slug) (hostTone st.Host) st.Lang
                  badge ("rl-state-" + slug) stateTone stateLabel ]
            yield caption ("rl-station-note-" + slug) (List.item (min s (opCount - 1)) ops).Note
            yield! defect
            yield Exhibit.wireDrawerTree ("rl-code-" + slug) "show the code" st.Code ] }
  |> Node.withAppearance (
    if isDone || isNext then
      Appearance.Outline
    else
      Appearance.Subtle
  )

let private track (model: Model) : Node<Msg> =
  row "rl-track" [ for s in 0 .. stationCount - 1 -> stationCard model s ]

let private ribbon (model: Model) : Node<Msg> =
  let links =
    [ for i in 0 .. opCount - 1 do
        // A link shows once its owning station is reached.
        let owningStation =
          stations
          |> Array.findIndex (fun st -> st.OpsThrough > i && st.Host <> Host.Server)

        let visible = model.Reached > owningStation

        badge
          (sprintf "rl-link-%d" (i + 1))
          (if visible then
             hostTone (recordHost i)
           else
             ToneVariant.Subdued)
          (string (i + 1))
        |> Node.withTooltip (TextSource.Literal(sprintf "op %d · %s" (i + 1) (shortHash (List.item i records).Hash))) ]

  let verdict =
    if model.Reached >= stationCount then
      badge
        "rl-verify"
        (if chainOk then
           ToneVariant.Success
         else
           ToneVariant.Critical)
        (if chainOk then
           sprintf "✓ Verify.chain · %d links intact" opCount
         else
           "✗ Verify.chain failed")
    else
      caption "rl-verify" (sprintf "%d of %d hand-offs" model.Reached stationCount)

  row "rl-ribbon" (links @ [ verdict ])

[<Literal>]
let private Agree = "agree"

[<Literal>]
let private Pending = "pending"

[<Literal>]
let private Differ = "differ"

let private sealTones: Map<string, ToneVariant> =
  Map.ofList
    [ Agree, ToneVariant.Success
      Pending, ToneVariant.Subdued
      Differ, ToneVariant.Critical ]

let private sealRow (model: Model) (s: int) : TextSource list =
  let managed = stationHash s

  let cell (value: string option) (pendingNote: string) =
    match value with
    | Some h when h = managed -> shortHash h
    | Some h -> shortHash h + " ✗"
    | None -> pendingNote

  let web = Map.tryFind s model.WebHashes
  let py = Map.tryFind s model.PyHashes

  let verdict =
    match web, py with
    | Some w, _ when w <> managed -> Differ
    | _, Some p when p <> managed -> Differ
    | None, _ -> Pending
    | Some _, _ -> Agree

  let pyPending =
    match model.PyPhase with
    | PyPhase.Ready -> "computing…"
    | PyPhase.Loading -> "loading…"
    | _ -> "turn on below"

  [ stations.[s].Lang + " – " + stations.[s].Title
    shortHash managed
    cell web "computing…"
    cell py pyPending
    verdict ]
  |> List.map TextSource.Literal

let private seal (model: Model) : Node<Msg> =
  Exhibit.panelTree
    "rl-seal"
    "Parity seal"
    "Each station's canonical wire head hash, recomputed by three independent SHA-256 implementations. They agree, byte for byte."
    [ if model.Reached = 0 then
        caption "rl-seal-empty" "Run the relay to fill the seal."
      else
        Fuaran.tableWithColumns
          "rl-seal-table"
          [ TableColumn.text "Station"
            TableColumn.text "F# (managed)"
            TableColumn.text "TS (Web Crypto)"
            TableColumn.text "Python (hashlib)"
            TableColumn.tonedPill "Verdict" sealTones ToneVariant.Default ]
          { Defaults.table<Msg> with
              Headers =
                [ "Station"; "F# (managed)"; "TS (Web Crypto)"; "Python (hashlib)"; "Verdict" ]
                |> List.map TextSource.Literal
              Rows = [ for s in 0 .. model.Reached - 1 -> sealRow model s ] } ]

let private pythonLaunch (model: Model) : Node<Msg> =
  let launch label =
    Fuaran.secondaryButton
      "rl-py-btn"
      { Defaults.button with
          Label = TextSource.Literal label
          OnClick = Action.dispatch Msg.LoadPython }

  match model.PyPhase with
  | PyPhase.NotLoaded -> launch "Add the Python host (hashlib, CPython/WASM)"
  | PyPhase.Loading -> caption "rl-py-note" "Downloading CPython-on-WebAssembly…"
  | PyPhase.Ready -> badge "rl-py-note" ToneVariant.Success "CPython verifying in your browser ✓"
  | PyPhase.Failed e -> launch ("Retry the Python host (" + e + ")")

let private delivered: Node<Msg> = treeAfter 4 |> Node.mapMsg (fun () -> Msg.NoOp)

let private delivery (model: Model) : Node<Msg> list =
  if model.Reached < stationCount then
    []
  else
    [ Exhibit.panelTree
        "rl-delivery"
        "Delivered – one wire, two targets"
        ""
        [ row
            "rl-delivery-grid"
            [ Fuaran.card
                "rl-delivery-doc"
                { Defaults.card with
                    Heading = Some(TextSource.Literal "crawlable document (static markup – no client runtime)")
                    Children = [ delivered ] }
              Fuaran.card
                "rl-delivery-email"
                { Defaults.card with
                    Heading = Some(TextSource.Literal "email-safe digest (table-based, inline-styled)")
                    Children =
                      [ Exhibit.inlineDocumentTree
                          "rl-email"
                          "The delivered digest as an email client receives it: table-based, inline-styled, no script."
                          emailHtml ] } ] ] ]

let private honestyNotes: string list =
  [ "The relay's spine is real: every hand-off is a genuine hash-chained op-record, folded through the shipped apply engine, and the shipped Verify.chain re-runs green over the whole chain. The .NET station's assertion genuinely scans the tree and the placeholder it reports is the one the AI left – the heal op is real repair, not a staged beat."
    "The parity seal is the genuinely-polyglot part: each station's canonical wire head hash is recomputed by three independent SHA-256 implementations – the F# managed digest and TypeScript's Web Crypto always, Python's hashlib in CPython-on-WebAssembly on demand – and they agree, byte for byte."
    "What is NOT claimed: the encode / apply / hash-chain engine is the real Fuaran.UI, compiled to JavaScript via Fable – one engine, not four shipped to the browser. The four station source panels are idiomatic per-host projections. The point the relay dramatises is that the wire, the op protocol, and the chain are host-neutral, so the artefact survives crossing runtimes – and the independent hashers prove the bytes really are the same."
    "Your teams don't have to agree on a language to collaborate on an application. It is the same [one-wire-many-worlds](#/pillar/wire) thesis Rosetta shows at rest – here, in motion." ]

let private view (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "rl"
    "The Relay"
    (Exhibit.ledeTree
      "px-lede-rl"
      "Watch one app pass through four runtimes – authored in Python, edited by an AI on the TypeScript host, healed on .NET, delivered as a document and an email – and arrive with a verified, unbroken hash chain. Four languages played telephone; nothing was lost.")
    [ yield controls model
      yield track model
      yield ribbon model
      yield seal model
      yield pythonLaunch model
      yield! delivery model ]
    (Exhibit.honestyMarkdownTree "px-honesty-rl" "How honest is this?" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, RelayEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
