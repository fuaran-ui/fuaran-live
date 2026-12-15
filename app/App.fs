module Fuaran.Live.App

// ============================================================================
//  fuaran-live (F#) – browser entry. The entirely-F#/Fable rebuild (Phase 326),
//  unified into one conversation surface (Phase 328).
//
//  The whole playground is F#/Fable, no TypeScript shell: the Elmish loop owns
//  the BYOK closed loop and the chrome + panes render through the F#
//  `Fuaran.UI.Renderer` – the same renderer that draws the emitted tree. "Built
//  entirely in the language it promotes."
//
//  As of Phase 328 there is ONE interaction model. Every prompt runs the
//  emit → observe → repair self-debug loop (multi-provider via Phase 327's
//  shared `Fuaran.UI.AiWire` connectors), streaming model text + tool calls +
//  emissions + halts inline as a single transcript. A live token counter, a live
//  elapsed timer, and a Stop button are the surfaced controls; a halted/stopped
//  run is **resumable** (a follow-up prompt continues with the accumulated agent
//  context). A generous hidden budget stays as a runaway backstop but is no
//  longer user-facing. Panes: the unified Conversation, live preview, inspector,
//  examples & sharing, and compare (Fuaran-typed vs conventional JS). Effectful
//  seams (providers, key stores, clipboard) are the injected F# ports.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Browser
open Elmish
open Elmish.React
open Feliz
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.Renderer.Feliz
open Fuaran.UI.OpStream.Abstractions
open Fuaran.Live.Ports

module Elc = Fuaran.UI.OpStream.Abstractions.Elicitation

importSideEffects "@fuaran-ui/renderer/css"
// KaTeX stylesheet – the `Math` primitive's client-only enhancement
// (`MathEnhance.enhance`) renders into KaTeX markup that needs this CSS (Phase
// 294 adoption). The npm `katex` package ships it.
importSideEffects "katex/dist/katex.min.css"
// The shared brand design-system layer — MUST load after the reference CSS
// (it re-binds the --fuaran-* contract) and before the shell CSS.
importSideEffects "./brand/fuaran-brand.css"
importSideEffects "./app.css"
// The icon-contract glyph map — icons render as empty data-icon hooks; this
// maps the common names to currentColor SVG masks (see app/icon-glyphs.css).
importSideEffects "./icon-glyphs.css"

// The brand palette + dark theme + persisted preference live in Brand.fs – the
// single shared home, so the chrome and every rendered node re-colour from one
// definition.

// ─── dual-host wire-parity pane (Phase 85 surfaced in-app) ───────────────────
//
// The parity pane embeds the two render-host iframes (ts-host.html /
// fable-host.html – built only under VITE_DUAL_HOST) and drives them with the
// current tree's canonical wire JSON. Each host renders it AND reports its
// `encode(decode(wire))`; the pane asserts the two are byte-identical (and equal
// to the input), making the implementation-independent wire contract visible.
// Gated behind the same VITE_DUAL_HOST flag as the host pages themselves.

let private dualHostEnabled: bool =
  let flag: string =
    emitJsExpr () "(import.meta.env && import.meta.env.VITE_DUAL_HOST) || ''"

  flag = "1" || flag = "true"

/// Post `{kind:"fuaran:render", wire}` to a host iframe by element id (no-op if
/// the frame is absent – e.g. VITE_DUAL_HOST off, so the pages were not built).
/// Done wholly in JS via Emit so no DOM element crosses the F#/obj boundary.
[<Emit("(function(){var f=document.getElementById($0);if(f&&f.contentWindow)f.contentWindow.postMessage({kind:'fuaran:render',wire:$1},'*');})()")>]
let private postWireToFrame (frameId: string) (wire: string) : unit = jsNative

[<Literal>]
let private tsFrameId = "fl-parity-ts-frame"

[<Literal>]
let private fsFrameId = "fl-parity-fs-frame"

/// One corpus demo input for the parity pane (see src/hosts/parityFixtures.ts,
/// which inlines the real wire-format-fixtures files at build time). `wire` is
/// posted to both hosts; `expected` is the canonical bytes each host's
/// re-encoding must equal. The two differ exactly for the WIRE_FORMAT §16
/// lenient-accept shorthands, where normalising is the point of the demo.
type ParityFixture =
  abstract id: string
  abstract label: string
  abstract lenient: bool
  abstract wire: string
  abstract expected: string
  abstract description: string

[<Import("parityFixtures", "../src/hosts/parityFixtures")>]
let private parityFixtures: ParityFixture array = jsNative

// ─── Model + Msg ─────────────────────────────────────────────────────────────

type ChatError = { Source: string; Message: string }

/// One render host's parity report: did it decode, and what canonical bytes did
/// it re-encode the decoded tree to (None when the decode failed).
type HostReport = { Ok: bool; Canonical: string option }

/// Which side of a cross-device pairing this window is (Phase 295 Stage 2).
[<RequireQualifiedAccess>]
type PairRole =
  | Presenter
  | Joiner

/// The cross-device pairing handshake state (Phase 295 Stage 2). `Role` is set
/// once the visitor opts in; the token fields carry the SDP offer/answer blobs
/// exchanged out-of-band (QR + copy-paste); `Status` mirrors the live WebRTC
/// connection. `Offer`/`Answer` are the tokens THIS side produced to hand over;
/// `OfferInput`/`AnswerInput` are the paste boxes for the token from the peer.
type PairState =
  { Role: PairRole option
    Offer: string
    OfferInput: string
    Answer: string
    AnswerInput: string
    Status: WebRtc.PeerState
    Error: string option }

let pairEmpty: PairState =
  { Role = None
    Offer = ""
    OfferInput = ""
    Answer = ""
    AnswerInput = ""
    Status = WebRtc.PeerState.New
    Error = None }

/// The left column's two author surfaces (the 2026-07-30 workspace
/// recomposition): talk to the model, or hand-edit the tree. Tabbed because the
/// two are modal in practice — you prompt or you edit, not both at once.
[<RequireQualifiedAccess>]
type WorkspaceTab =
  | Conversation
  | Editor

type Model =
  {
    Session: Session.SessionState
    Prompt: string
    /// Client-only voice input (Phase 401). `VoiceSupported` gates the mic (the
    /// Web Speech API is absent in some browsers); `Listening` is dictation in
    /// flight; `VoiceBase` is the prompt text captured when dictation began, so
    /// recognised speech is appended to what the visitor already typed.
    VoiceSupported: bool
    Listening: bool
    VoiceBase: string
    /// Serverless live-drive (Phase 295). `IsAudience` – this window booted as a
    /// live-drive audience (`?live=audience`): it renders received updates and
    /// hides the authoring chrome. `Presenting` – this (authoring) window is
    /// broadcasting its tree + ops to an audience window.
    IsAudience: bool
    Presenting: bool
    ProviderId: string
    KeyPresent: bool
    AgentRunning: bool
    Error: ChatError option
    Model: string
    Dark: bool
    Comparing: bool
    Compare: Compare.CompareResult option
    /// The streamed transcript of the unified loop – user prompts, model text,
    /// tool calls, emissions, halts – accumulated ACROSS runs (so a resumed
    /// conversation stays visible).
    AgentTimeline: Agent.TimelineEntry list
    /// The live panel store (Phase 466) – every panel the agent has streamed
    /// into the transcript, each its own hash-chained op-stream scope. Panels
    /// persist across runs so a later turn can extend an earlier panel by id.
    Panels: Panels.PanelStore
    /// The accumulated provider-message context, carried across runs so a
    /// follow-up prompt resumes with prior context (Phase 328 resumability).
    AgentMessages: AgentMessage list
    /// This run's token counts + latest call number (reset on each Send) – the
    /// per-run readout reports these against the hard budget (Phase 115). In/out
    /// are tracked separately because output tokens price ~5× input.
    RunTokensIn: int
    RunTokensOut: int
    RunIteration: int
    /// Cumulative token count across the whole session (every run).
    SessionTokens: int
    /// Indicative session spend in USD, accumulated per call at that call's
    /// model pricing; `SessionCostKnown` drops to false if any call ran a model
    /// the price table doesn't know (the readout then omits the session cost).
    SessionCostUsd: float
    SessionCostKnown: bool
    /// Elapsed seconds of the current / most-recent run (reset on each Send).
    Elapsed: int
    /// Monotonic run epoch; `Tick` carries the epoch of the run that scheduled it
    /// so a stale tick chain from an earlier run is dropped.
    RunEpoch: int
    /// The selected tab of the source-projection Output box (Phase 329).
    OutputTab: Projection.Target
    /// The Navigator tab's own state: its cursor and the state keyed to the
    /// focused node (Phase 3185). The Source card highlights its id-path.
    Nav: Navigator.Model
    /// Dual-host wire-parity reports (Phase 85 surfaced in-app): the latest
    /// `rendered` result from each host iframe. None until the host reports.
    ParityTs: HostReport option
    ParityFs: HostReport option
    /// The parity pane's selected demo input: a wire-format-fixtures corpus
    /// entry (canonical node or §16 lenient shorthand), or None for the
    /// current session tree.
    ParityFixture: ParityFixture option
    /// Cross-device WebRTC pairing handshake (Phase 295 Stage 2).
    Pair: PairState
    /// The live elicitations (Phase 465 §18 via the askUser tool): every
    /// question the agent has asked this conversation, keyed by elicitation
    /// id – pending ones render as live form rows in the transcript; resolved
    /// ones stay as frozen records with their typed outcome.
    Asks: Map<string, Ask.AskRecord>
    /// The navigator loop's captured baseline (Phase 715): the canonical bytes
    /// of the human-edited tree at the instant "refine from here" was pressed,
    /// plus the ids they had touched. `Some` from that instant until the next
    /// ordinary Send — it is what the returning emission is diffed against, so
    /// "did it keep my edits?" is answered by comparison rather than by
    /// assertion. `None` means no refinement is in play and no comparison is
    /// offered.
    RefineBaseline: Refine.Baseline option
    /// The refine pane's own state: the drafted refinement (Phase 3185).
    Refine: Refine.Model
    /// The left column's active surface (the 2026-07-30 workspace recomposition):
    /// Conversation (prompt the model) or Editor (the Navigator's walk + property
    /// / structural editing + the refine loop). Tabs, because the two are modal
    /// in practice. Deep-linking `#navigator` lands on Editor; starting a run
    /// (Send / demo / refine) snaps back to Conversation so the streamed
    /// transcript — including a typed ask that would otherwise block invisibly —
    /// is on screen.
    WorkspaceTab: WorkspaceTab
    /// True when transcript activity arrived while the Editor tab was showing —
    /// rendered as a dot on the Conversation tab; cleared on selecting it.
    ConvUnseen: bool
    /// The Navigator's loaded page set (the site view): the OTHER pages'
    /// sessions, shelved with their histories intact, while the active page's
    /// session stays `Session` above — the single source of truth every pane
    /// renders. `None` until a page-set bundle is loaded.
    Site: SiteView.Site option
    /// The site bar's own state: the pasted bundle and the move destination
    /// (Phase 3185).
    SiteUi: SiteView.Model
    /// Run mode: the emission RUNNING under the bounded program loop, rather
    /// than merely rendered. `None` is Inspect — the static render, and the
    /// default. Started fresh from the session tree each time Run is entered, so
    /// leaving and re-entering resets the app's state exactly as reloading a
    /// page would; the session tree itself is untouched by anything that
    /// happens in here.
    Run: RunMode.State option
    /// The Console pane (Phase 94): the input the visitor is composing and the
    /// log of every call it has run. Ephemeral, like every other pane's state —
    /// nothing here outlives the tab.
    Console: Console.State
    /// The opt-in corpus-contribution pane (Phase 86): the per-contribution
    /// consent (always false to begin with, and reset after every attempt) and
    /// the outcome of the most recent one. In the public build no sink is
    /// configured, so no affordance renders and this state is never touched.
    Contribute: Contribute.State
    /// The pattern bank's two choices: the kind to produce and the context
    /// groups provided (Phase 2078).
    PatternBank: PatternBank.Model
    /// Which "More tools" panels the visitor has opened or closed against their
    /// default (Phase 2078).
    Tools: Disclosure.Model
  }

type Msg =
  | SetPrompt of string
  | SetKey of string
  | SelectProvider of string
  | Send
  | ToggleTheme
  | LoadTree of Node<obj>
  | Share
  | RunCompare
  | CompareDone of Compare.CompareResult
  | AgentEmit of Agent.TimelineEntry
  | AgentSession of Session.SessionState
  // A Navigator property-panel commit (Phase 711). It carries the SAME payload
  // as `AgentSession` and shares its handler: an edit from the panel is an
  // ordinary session advance — one validator-gated op applied through the public
  // engine — so it must live-drive to a paired device exactly like a model
  // emission does. Distinct case only so the provenance is readable.
  | NavigatorEdit of Session.SessionState
  // Run mode (Phase 761). `ToggleRun` swaps the preview between the static
  // render and the emission running under the bounded program loop;
  // `RunInteract` carries one interaction — the node id a delegated click landed
  // on — into that loop. No `'Msg` travels: the emission has no message type,
  // which is the whole point of the bounded path.
  | ToggleRun
  | RunInteract of nodeId: string
  // A site-view action (load / switch / cross-page move / paired undo): the
  // semantics live in `SiteView.step`; this only folds its result and, when the
  // live session changed, propagates it exactly like a navigator edit.
  | SiteAction of SiteView.Action
  // The site bar's own messages (Phase 3185).
  | SiteUi of SiteView.Msg
  // "Refine from here" (Phase 715): re-prompt with the human-EDITED tree as the
  // emission context instead of the model's last emission. Distinct from `Send`
  // because it deliberately does not resume the accumulated conversation — the
  // stale emission is dropped rather than argued with.
  | RefineFromHere of string
  // The refine pane's own messages (Phase 3185): the draft and its submit.
  | RefinePane of Refine.Msg
  | AgentPanels of Panels.PanelStore
  | AgentDone of Agent.AgentRunResult
  | DemoSend
  | StopAgent
  | ClearConversation
  | Tick of epoch: int
  // The askUser elicitation surface (Phase 465 §18 in the live loop).
  | AskOpened of envelopeWire: string
  | AskResolved of elicitationId: string * outcome: ElicitationOutcome
  // An ask row's own messages (Phase 2078): its clock, its two buttons, the
  // gate's refusal and a write into its scoped store.
  | AskPane of Ask.Msg
  // The Source card's own messages (Phase 3185): a tab choice or a copy.
  | SourceCard of ProjectionSync.Msg
  // The Navigator tab's own messages (Phase 3185).
  | Nav of Navigator.Msg
  // The left column's Conversation | Editor tab (2026-07-30 recomposition).
  | SelectWorkspaceTab of WorkspaceTab
  // Client-only voice input (Phase 401).
  | ToggleMic
  | VoiceUpdate of finalText: string * interimText: string
  | VoiceError of string
  | VoiceEnded
  // Serverless live-drive (Phase 295).
  | TogglePresent
  | LiveReceive of LiveDriveMessage
  // Cross-device WebRTC pairing (Phase 295 Stage 2).
  | StartPairing
  | JoinPairing
  | PairOfferReady of string
  | SetPairOfferInput of string
  | SubmitPairOffer
  | PairAnswerReady of string
  | SetPairAnswerInput of string
  | SubmitPairAnswer
  | PairStateChanged of WebRtc.PeerState
  | PairError of string
  | CancelPairing
  // Dual-host wire-parity pane (Phase 85 surfaced in-app).
  /// The Console pane's own messages: the composed call, and the request to run it.
  | ConsolePane of Console.Msg
  // The opt-in corpus contribution (Phase 86). `Contribute.Msg.Consent` carries
  // the tick; `Contribute.Msg.Send` is the explicit act, reachable only while the
  // tick is set AND a sink is configured; `ContributeDone` folds the outcome back
  // and clears the consent, so the next contribution is a fresh decision.
  | ContributePane of Contribute.Msg
  | ContributeDone of ContributionOutcome
  // The pattern bank's own messages (Phase 2078).
  | PatternBankPane of PatternBank.Msg
  // A "More tools" panel opened or closed (Phase 2078).
  | ToolToggled of Disclosure.Msg
  | RunParity
  | ParityReady of string
  | ParityRendered of host: string * ok: bool * canonical: string option
  | SelectParityFixture of string

// Effect seams (the injected F# ports). One memory-only key store per provider
// (so switching keeps each key independently), and one provider adapter per id –
// each reads its own store's key per call (never captured, never persisted).
let private keyStores: Map<string, Byok.KeyStore> =
  Byok.providers |> List.map (fun p -> p.Id, Byok.createKeyStore ()) |> Map.ofList

let private providersById: Map<string, IAIProvider> =
  Byok.providers
  |> List.map (fun p -> p.Id, p.Create(fun () -> (Map.find p.Id keyStores).Get()))
  |> Map.ofList

// The agentic (tool-use) providers. As of Phase 327 ALL THREE are agentic (each
// descriptor carries a `CreateAgentic` factory over the shared `Fuaran.UI.AiWire`
// connectors), so the unified loop runs on any selected provider. Each reads its
// own key store per call, exactly like the single-shot adapters.
let private agenticById: Map<string, IAgenticProvider> =
  Byok.providers
  |> List.choose (fun p ->
    p.CreateAgentic
    |> Option.map (fun mk -> p.Id, mk (fun () -> (Map.find p.Id keyStores).Get())))
  |> Map.ofList

let private keyStoreFor (id: string) : Byok.KeyStore = Map.find id keyStores
let private providerFor (id: string) : IAIProvider = Map.find id providersById
let private effects = Byok.browserEffectPorts

// The self-debug loop's preview-DOM reader (browser-only – getBoundingClientRect
// over the `.fl-preview` pane) + the polled abort flag the Stop button sets. The
// loop depends only on the `DomReader` interface + the flag getter, so the same
// loop runs headlessly in tests against `Agent.nullDomReader` + a never-abort flag.
let private domReader = Agent.createBrowserDomReader ".fl-preview"
let private agentAbort = ref false

// The in-flight elicitation's continuation (Phase 465 §18): the loop suspends
// inside `Async.FromContinuations` while the transcript's ask row awaits the
// human; resolving calls this with the outcome's canonical wire. A module ref
// (like the abort flag / voice handle) so it never enters the model. At most
// one ask is pending at a time – the loop dispatches tool calls sequentially.
let private pendingAskResolve: (string -> unit) option ref = ref None

[<Literal>]
let private AgentMaxTokensPerCall = 4096

/// Start the unified self-debug loop as an Elmish effect: each timeline entry +
/// session advance + completion dispatches back into the model, so the loop
/// streams into the UI as it runs. `priorMessages` resumes a halted run with its
/// accumulated context. The loop itself is the injected-ports core in `Agent.fs`;
/// this only wires its sinks to `dispatch`. The budget is the hidden backstop
/// (`Agent.defaultBudget`), not a user control.
let private startAgentCmd
  (provider: IAgenticProvider)
  (session: Session.SessionState)
  (panels: Panels.PanelStore)
  (priorMessages: AgentMessage list)
  (prompt: string)
  (model: string)
  // Appended to the agent system prompt for this run only (`""` for an ordinary
  // Send). Phase 715 uses it to state the human's navigator edits as
  // constraints; the seam itself is the loop's own and predates that.
  (systemSuffix: string)
  : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    agentAbort.Value <- false

    let deps: Agent.AgentLoopDeps =
      { Provider = provider
        Dom = domReader
        Model = model
        MaxTokens = AgentMaxTokensPerCall
        Budget = Agent.defaultBudget
        Emit = fun e -> dispatch (AgentEmit e)
        OnSession = fun s -> dispatch (AgentSession s)
        OnPanels = fun p -> dispatch (AgentPanels p)
        ShouldAbort = fun () -> agentAbort.Value
        WaitForPaint = Agent.waitForPaint
        Now = Agent.nowMs
        SystemSuffix = systemSuffix
        // The askUser seam: suspend the loop on a continuation, mount the ask
        // row (AskOpened), and resume when the row resolves (AskResolved →
        // the stored continuation fires with the outcome wire).
        AskUser =
          fun envelopeWire ->
            Async.FromContinuations(fun (ok, _, _) ->
              pendingAskResolve.Value <- Some ok
              dispatch (AskOpened envelopeWire)) }

    Async.StartImmediate(
      async {
        let! result = Agent.runAgentLoop session panels priorMessages prompt deps
        dispatch (AgentDone result)
      }
    ))

/// A one-shot ~1s tick: while a run is in flight the `Tick` handler advances the
/// elapsed timer and re-issues this, giving a live clock without a subscription.
/// Carries the run's epoch so a tick left pending across `AgentDone` -> `Send`
/// is dropped instead of starting a second parallel tick chain.
let private tickCmd (epoch: int) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    Async.StartImmediate(
      async {
        do! Async.Sleep 1000
        dispatch (Tick epoch)
      }
    ))

// ─── client-only developer-content enhancers (Phase 294) ─────────────────────
//
// `CodeBlock` and `Math` render deterministic markup; their interactive layer
// (a working copy button; KaTeX-rendered equations) is a post-hydration,
// client-only concern the host wires – exactly as the renderer documents. Both
// are dogfooded by the Output box + the gallery docs page.

/// The code text for a click on a `.fuaran-codeblock-copy` button (the sibling
/// `<code>` under the enclosing `.fuaran-codeblock`), or `null` for a click
/// elsewhere. The DOM walk is one Emit so it is robust across Fable bindings;
/// the actual copy goes through the injected clipboard effect (the §4l seam).
[<Emit("""(function(ev){
  var el = ev && ev.target;
  if (!el || !el.closest) return null;
  var btn = el.closest('.fuaran-codeblock-copy');
  if (!btn) return null;
  var box = btn.closest('.fuaran-codeblock');
  if (!box) return null;
  var code = box.querySelector('.fuaran-codeblock-code');
  return code ? code.textContent : null;
})($0)""")>]
let private codeTextForClick (ev: obj) : string = jsNative

/// One delegated document click listener that copies any CodeBlock's source
/// through the clipboard effect. Registered once at boot, so every CodeBlock in
/// the app (the Output box, an emitted code sample) has a working copy button.
let private copyEnhanceCmd: Cmd<Msg> =
  Cmd.ofEffect (fun _ ->
    Browser.Dom.document.addEventListener (
      "click",
      fun ev ->
        let text = codeTextForClick (box ev)

        if not (isNull (box text)) then
          effects.WriteToClipboard text
    ))

// ─── the navigator host seam (Phase 3185) ────────────────────────────────────
//
// The navigator's views are pure `Node` trees with MVU-shaped state: a model,
// messages, a pure update and effects as values. This shell is their runtime.
// It holds each model, wraps each message, runs each effect as a `Cmd` after
// the frame that drew it, and draws each view through the one helper below,
// the same renderer route the panel and intro trees take. Nothing else in the
// shell renders a navigator view.

// The showcase (the demo gallery) is a separate site entry / origin. Use a
// build-time VITE_SHOWCASE_ORIGIN when set (two-origin production), else fall
// back to the same-origin showcase.html (works in dev + a single-origin deploy).
// Mirrors how the showcase links back via VITE_PLAYGROUND_ORIGIN.
let private showcaseHref: string =
  let configured: string =
    emitJsExpr () "((import.meta.env && import.meta.env.VITE_SHOWCASE_ORIGIN) || '')"

  if configured = "" then "showcase.html" else configured

/// The host an absolute http(s) URL names, or None for a relative one.
[<Emit("(function(u){try{var p=new URL(u);return (p.protocol==='https:'||p.protocol==='http:')?p.hostname:null;}catch(e){return null;}})($0)")>]
let private absoluteHost (url: string) : string option = jsNative

/// Where the PAGE's own trees may link (Phase 2078): the docs site, and the
/// gallery's origin when the build names one, for hyperlinks only — exactly the
/// allowance the gallery's shell makes for the docs site and the playground.
/// Every other destination stays refused. A model's tree never reads this:
/// the preview, Run mode, a panel, an ask and the audience window render under
/// the renderer's own default-deny, so an emitted link to these hosts is
/// refused exactly as before.
let private pageEgress: Sanitize.EgressPolicy =
  let link host policy =
    Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost host) [ Sanitize.EgressClass.Hyperlink ] policy

  let docs = Sanitize.denyNonLocalEgress |> link "fuaran-ui.io"

  match absoluteHost showcaseHref with
  | Some host -> link host docs
  | None -> docs

/// Draw one of the page's own views inside this Feliz shell, its messages going
/// to `dispatch`, under the page's link policy. Never a model's tree.
let private drawNode (dispatch: 'Msg -> unit) (node: Node<'Msg>) : ReactElement =
  Render.renderWithSourcesAndEgress BindingResolver.empty pageEgress dispatch node
  |> Rendered.toReact

/// Run a navigator DOM effect after React's synchronous commit (a macrotask,
/// for the reason `mathEnhanceCmd` gives below), so it sees the frame it
/// follows.
let private afterPaint (effect: unit -> unit) : Cmd<'Msg> =
  Cmd.ofEffect (fun _ -> window.setTimeout (effect, 0) |> ignore)

/// The listeners on each held ask's scoped store, by elicitation id: effect
/// state, held here rather than in the model because a listener is a function
/// the page must call to stop listening.
let private askWatchers: Map<string, unit -> unit> ref = ref Map.empty

let private askUnwatch (elicitationId: string) : unit =
  match Map.tryFind elicitationId askWatchers.Value with
  | Some stop ->
    stop ()
    askWatchers.Value <- Map.remove elicitationId askWatchers.Value
  | None -> ()

let private askUnwatchAll () : unit =
  askWatchers.Value |> Map.iter (fun _ stop -> stop ())
  askWatchers.Value <- Map.empty

/// Open an ask's scoped store: seed its declared default, then redraw the row
/// on every write into it (the write-back liveness).
let private askOpenCmd (record: Ask.AskRecord) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    let id = record.Envelope.ElicitationId
    Ask.seed record
    askUnwatch id
    let stop = Ask.watch id (fun () -> dispatch (AskPane(Ask.Msg.Written id)))
    askWatchers.Value <- Map.add id stop askWatchers.Value
    dispatch (AskPane(Ask.Msg.Written id)))

/// Run an ask row's effects.
let private askEffectsCmd (effects: Ask.Effect list) : Cmd<Msg> =
  let run (effect: Ask.Effect) : Cmd<Msg> =
    match effect with
    | Ask.Effect.Resolve(id, outcome) -> Cmd.ofMsg (AskResolved(id, outcome))
    | Ask.Effect.ScheduleTick(id, epoch) ->
      Cmd.ofEffect (fun dispatch ->
        window.setTimeout ((fun () -> dispatch (AskPane(Ask.Msg.Tick(id, epoch)))), 1000)
        |> ignore)
    | Ask.Effect.Gate record ->
      Cmd.ofEffect (fun dispatch ->
        let id = record.Envelope.ElicitationId

        match Ask.gate record with
        | Ok outcome -> dispatch (AskResolved(id, outcome))
        | Error e -> dispatch (AskPane(Ask.Msg.Refused(id, e))))

  effects |> List.map run |> Cmd.batch

/// A KaTeX enhancement pass – upgrades the deterministic `Math` source fallback
/// to rendered math (idempotent, guarded). A macrotask (`setTimeout 0`) defers
/// past React's synchronous commit so the freshly-rendered tree is in the DOM;
/// unlike `requestAnimationFrame` it still fires in a backgrounded tab. Scheduled
/// after a tree change.
let private mathEnhanceCmd: Cmd<Msg> =
  Cmd.ofEffect (fun _ -> window.setTimeout ((fun () -> MathEnhance.enhanceDocument ()), 0) |> ignore)

// ─── client-only voice input (Phase 401) ─────────────────────────────────────
//
// The live recognition handle lives in a module-level ref (like `agentAbort`),
// so it never enters the model. Dictation streams transcripts back through
// `dispatch`; a committed transcript then runs the shipped Send loop unchanged.

let private voiceHandle: obj option ref = ref None

/// Start dictation, wiring the Web Speech callbacks to `dispatch`. The demo sends
/// audio nowhere itself; recognition is the browser's own.
let private startVoiceCmd: Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    let handle =
      Voice.start
        (System.Action<string, string>(fun final interim -> dispatch (VoiceUpdate(final, interim))))
        (System.Action<string>(fun err -> dispatch (VoiceError err)))
        (System.Action(fun () -> dispatch VoiceEnded))

    voiceHandle.Value <- Some handle)

/// Stop the live recognition (if any).
let private stopVoiceCmd: Cmd<Msg> =
  Cmd.ofEffect (fun _ ->
    match voiceHandle.Value with
    | Some h ->
      Voice.stop h
      voiceHandle.Value <- None
    | None -> ())

// ─── serverless live-drive (Phase 295) ───────────────────────────────────────
//
// The live channel lives in a module ref (like the voice handle / abort flag),
// so it never enters the model. On the presenting side it is opened by
// `TogglePresent`; on the audience side by `init` (which subscribes).

let private liveChannel: ILiveDriveChannel option ref = ref None

// Stage 2 (Phase 295) – the cross-device WebRTC transport. A separate channel ref
// so a presenter can drive a same-machine audience window (BroadcastChannel) AND a
// paired device (WebRTC) at once; a delta pushes to whichever channels are open.
// The offerer/answerer handles live here too (like the voice handle / abort flag),
// never in the model.
let private pairChannel: ILiveDriveChannel option ref = ref None
let private webrtcOfferer: WebRtc.IWebRtcOfferer option ref = ref None
let private webrtcAnswerer: WebRtc.IWebRtcAnswerer option ref = ref None

/// Push a computed present→audience delta over every open live-drive channel – the
/// same-machine `BroadcastChannel` and/or the cross-device WebRTC data channel
/// (no-op when there is nothing to send or no channel is open).
let private presentDeltaCmd (msgs: LiveDriveMessage list) : Cmd<Msg> =
  if List.isEmpty msgs then
    Cmd.none
  else
    Cmd.ofEffect (fun _ ->
      let send (r: ILiveDriveChannel option ref) =
        match r.Value with
        | Some ch -> msgs |> List.iter ch.Send
        | None -> ()

      send liveChannel
      send pairChannel)

/// Begin presenting: open the channel + an audience window, then (after the
/// audience has had a moment to subscribe) send the current full tree as the
/// initial sync. Subsequent changes ride `presentDeltaCmd` from the update loop.
let private startPresentCmd (session: Session.SessionState) : Cmd<Msg> =
  Cmd.ofEffect (fun _ ->
    let ch = Live.createBroadcastChannel ignore
    liveChannel.Value <- Some ch
    Live.openAudienceWindow ()

    Async.StartImmediate(
      async {
        do! Async.Sleep 600

        match session.Tree with
        | Some _ -> ch.Send(LiveDriveMessage.FullTree(Session.treeJson session))
        | None -> ()
      }
    ))

/// Stop presenting: close + drop the channel.
let private stopPresentCmd: Cmd<Msg> =
  Cmd.ofEffect (fun _ ->
    match liveChannel.Value with
    | Some ch ->
      ch.Close()
      liveChannel.Value <- None
    | None -> ())

/// Audience-side subscription: open the channel wired to dispatch each received
/// message into the loop. Registered once at boot when in audience mode.
let private audienceSubscribeCmd: Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    let ch = Live.createBroadcastChannel (fun m -> dispatch (LiveReceive m))
    liveChannel.Value <- Some ch)

// ─── Stage 2 pairing commands (WebRTC) ────────────────────────────────────────

/// Presenter side: create the offerer, keep its transport as the pair channel,
/// and generate the offer token (ICE-complete) to hand to the other device.
let private startOffererCmd: Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    let offerer = WebRtc.createOfferer ignore (fun s -> dispatch (PairStateChanged s))

    webrtcOfferer.Value <- Some offerer
    pairChannel.Value <- Some offerer.Channel

    Async.StartImmediate(
      async {
        let! token = offerer.GenerateOffer()
        dispatch (PairOfferReady token)
      }
    ))

/// Presenter side: apply the answer token pasted back from the joiner.
let private acceptAnswerCmd (token: string) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    match webrtcOfferer.Value with
    | Some offerer ->
      if not (offerer.AcceptAnswer token) then
        dispatch (PairError "That isn't a valid answer code.")
    | None -> ())

/// Joiner side: build the answerer from the pasted offer token and generate the
/// answer token to hand back. A malformed offer dispatches an error.
let private startAnswererCmd (offerToken: string) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    match
      WebRtc.createAnswerer offerToken (fun m -> dispatch (LiveReceive m)) (fun s -> dispatch (PairStateChanged s))
    with
    | Some answerer ->
      webrtcAnswerer.Value <- Some answerer
      pairChannel.Value <- Some answerer.Channel

      Async.StartImmediate(
        async {
          let! token = answerer.GenerateAnswer()
          dispatch (PairAnswerReady token)
        }
      )
    | None -> dispatch (PairError "That isn't a valid pairing code."))

/// Presenter side: once the data channel opens, push the current full tree as the
/// initial sync (subsequent edits ride `presentDeltaCmd`).
let private pairSyncCmd (session: Session.SessionState) : Cmd<Msg> =
  match session.Tree with
  | Some _ ->
    Cmd.ofEffect (fun _ ->
      match pairChannel.Value with
      | Some ch -> ch.Send(LiveDriveMessage.FullTree(Session.treeJson session))
      | None -> ())
  | None -> Cmd.none

/// Tear the pairing down on either side: close the transport + drop every handle.
let private stopPairCmd: Cmd<Msg> =
  Cmd.ofEffect (fun _ ->
    match pairChannel.Value with
    | Some ch -> ch.Close()
    | None -> ()

    pairChannel.Value <- None
    webrtcOfferer.Value <- None
    webrtcAnswerer.Value <- None)

/// The parity pane's current drive: the wire posted to both hosts + the
/// canonical bytes each host's re-encoding must equal. A selected corpus
/// fixture wins over the session tree; for the session tree the two coincide
/// (its wire is already canonical), while a §16 lenient fixture posts the
/// shorthand and expects the normalised form.
let private parityInput (model: Model) : (string * string) option =
  match model.ParityFixture with
  | Some f -> Some(f.wire, f.expected)
  | None -> Session.canonicalWire model.Session |> Option.map (fun wire -> wire, wire)

/// Post a wire to both host iframes (drives a parity re-check). No-op when
/// there is nothing to post or the host pages were not built.
let private parityPostCmd (wire: string option) : Cmd<Msg> =
  match wire with
  | Some w ->
    Cmd.ofEffect (fun _ ->
      postWireToFrame tsFrameId w
      postWireToFrame fsFrameId w)
  | None -> Cmd.none

/// Register the window `message` listener the host iframes post their `ready` /
/// `rendered` acknowledgements to (mirrors the fable-host's own init listener).
/// Only wired when the dual-host pages exist.
let private parityListenCmd: Cmd<Msg> =
  if not dualHostEnabled then
    Cmd.none
  else
    Cmd.ofEffect (fun dispatch ->
      window.addEventListener (
        "message",
        fun ev ->
          let data = ev?data

          if not (isNull (box data)) then
            match data?kind with
            | "fuaran:ready" -> dispatch (ParityReady(string data?host))
            | "fuaran:rendered" ->
              let host = string data?host
              let ok: bool = unbox data?ok

              let canonical =
                let c = data?canonical
                if isNull (box c) then None else Some(string c)

              dispatch (ParityRendered(host, ok, canonical))
            | _ -> ()
      ))

/// This tab's current URL fragment, used only to decide whether a deep link
/// asked for a particular surface. Read once at boot; no listener — arriving at
/// `#navigator` is a page load, not an in-app navigation.
[<Emit("(window.location.hash || '')")>]
let private locationHash () : string = jsNative

let private withSession (broadcast: bool) (nextSession: Session.SessionState) (model: Model) : Model * Cmd<Msg> =
  let delta =
    if
      broadcast
      && (model.Presenting || model.Pair.Status = WebRtc.PeerState.Connected)
    then
      Live.liveDriveDelta model.Session nextSession
    else
      []

  { model with
      Session = nextSession
      Run = None },
  Cmd.batch [ mathEnhanceCmd; presentDeltaCmd delta ]

let private beginRun (agentCmd: Cmd<Msg>) (model: Model) : Model * Cmd<Msg> =
  let epoch = model.RunEpoch + 1

  { model with
      AgentRunning = true
      RunEpoch = epoch
      Error = None
      RunTokensIn = 0
      RunTokensOut = 0
      RunIteration = 0
      Elapsed = 0
      WorkspaceTab = WorkspaceTab.Conversation
      ConvUnseen = false },
  Cmd.batch [ agentCmd; tickCmd epoch ]

let private init () : Model * Cmd<Msg> =
  // Restore a shared creation from the URL fragment on load (client-only – the
  // link IS the data). A fresh session otherwise, surfacing any permalink
  // decode/validator refusal in `Error`.
  let session, permalinkError =
    match Permalink.fromHash () with
    | Some(Ok tree) ->
      { Session.empty with
          Tree = Some tree
          Snapshots = [ tree ] },
      None
    | Some(Error msg) -> Session.empty, Some { Source = "permalink"; Message = msg }
    | None -> Session.empty, None

  let isAudience = Live.isAudience ()

  // A join link carries the presenter's offer in the `#offer=` fragment
  // (2026-07-30): scanning the presenter's QR opens this page on the phone and
  // the answer code is generated automatically — no paste step on the joiner.
  let joinOffer =
    if WebRtc.isPairJoinRequested () then
      WebRtc.pairOfferFromLink ()
    else
      ""

  { Session = session
    Prompt = ""
    VoiceSupported = Voice.isSupported ()
    Listening = false
    VoiceBase = ""
    IsAudience = isAudience
    Presenting = false
    ProviderId = Byok.defaultProviderId
    KeyPresent = false
    AgentRunning = false
    Error = permalinkError
    Model = (Byok.descriptorFor Byok.defaultProviderId).DefaultModel
    Dark = Brand.initialDark ()
    Comparing = false
    Compare = None
    AgentTimeline = []
    Panels = Panels.empty
    AgentMessages = []
    RunTokensIn = 0
    RunTokensOut = 0
    RunIteration = 0
    SessionTokens = 0
    SessionCostUsd = 0.0
    SessionCostKnown = true
    Elapsed = 0
    RunEpoch = 0
    OutputTab = Projection.Target.Json
    Nav = Navigator.init
    ParityTs = None
    ParityFs = None
    ParityFixture = None
    // A device that followed a `?live=pair` link lands straight in the joiner
    // panel — and one that followed a full join link starts answering at once.
    Pair =
      (if WebRtc.isPairJoinRequested () then
         { pairEmpty with
             Role = Some PairRole.Joiner
             OfferInput = joinOffer
             Status =
               (if joinOffer <> "" then
                  WebRtc.PeerState.Connecting
                else
                  WebRtc.PeerState.New) }
       else
         pairEmpty)
    Asks = Map.empty
    RefineBaseline = None
    Refine = Refine.init
    // The showcase's Navigator cross-door (`#navigator`) lands straight on the
    // Editor surface; everyone else starts in the Conversation.
    WorkspaceTab =
      (if locationHash () = "#navigator" then
         WorkspaceTab.Editor
       else
         WorkspaceTab.Conversation)
    ConvUnseen = false
    Site = None
    SiteUi = SiteView.init
    Run = None
    Console = Console.empty
    Contribute = Contribute.empty
    PatternBank = PatternBank.init
    Tools = Disclosure.init },
  // Register the client-only enhancers once; run an initial KaTeX pass in case a
  // permalink restored a tree carrying an equation. In audience mode also
  // subscribe to the live-drive channel.
  Cmd.batch
    [ parityListenCmd
      copyEnhanceCmd
      mathEnhanceCmd
      Cmd.ofEffect (fun _ -> Interop.applyDarkClass (Brand.initialDark ()))
      (if isAudience then audienceSubscribeCmd else Cmd.none)
      // The join-link auto-answer: the scanned offer starts the handshake
      // immediately, so the phone lands directly on its answer code.
      (if joinOffer <> "" then
         startAnswererCmd joinOffer
       else
         Cmd.none) ]

// ─── update – the unified loop ───────────────────────────────────────────────

let rec private update (msg: Msg) (model: Model) : Model * Cmd<Msg> =
  match msg with
  | SetPrompt p -> { model with Prompt = p }, Cmd.none
  // ── run mode ──────────────────────────────────────────────────────────────
  //
  // Entering Run starts a fresh program from the session's current tree;
  // leaving drops it. The denial sink is wired to the console as WELL as the
  // journal that renders it: the journal is what the visitor reads, the console
  // line is what someone debugging their own emission greps for.
  //
  // The running app's state scope is emptied as a run starts and as it stops,
  // so nothing a run's controls wrote reaches the next one.
  | ToggleRun ->
    match model.Run, model.Session.Tree with
    | Some _, _ -> { model with Run = None }, Cmd.ofEffect (fun _ -> RunMode.resetScope ())
    | None, None -> model, Cmd.none
    | None, Some tree ->
      { model with
          Run = Some(RunMode.start RunMode.consoleDenialSink tree) },
      Cmd.ofEffect (fun _ -> RunMode.resetScope ())
  | RunInteract nodeId ->
    match model.Run with
    | None -> model, Cmd.none
    | Some run ->
      { model with
          Run = Some(RunMode.step run nodeId "click") },
      Cmd.none
  | ToggleTheme ->
    let dark = not model.Dark

    { model with Dark = dark },
    Cmd.ofEffect (fun _ ->
      Brand.persistDark dark
      Interop.applyDarkClass dark)
  | ToggleMic ->
    if not model.VoiceSupported then
      model, Cmd.none
    elif model.Listening then
      { model with Listening = false }, stopVoiceCmd
    else
      // Capture what the visitor already typed so speech is appended to it.
      { model with
          Listening = true
          VoiceBase = model.Prompt
          Error = None },
      startVoiceCmd
  | VoiceUpdate(final, interim) ->
    { model with
        Prompt = Voice.composePrompt model.VoiceBase final interim },
    Cmd.none
  | VoiceError code ->
    // "aborted" (user stop) / "no-speech" are benign – end quietly; surface only
    // genuine failures (permission denied, no mic, service unreachable).
    let benign = code = "aborted" || code = "no-speech"

    { model with
        Listening = false
        Error =
          if benign then
            model.Error
          else
            Some
              { Source = "voice"
                Message = Voice.friendlyError code } },
    stopVoiceCmd
  | VoiceEnded -> { model with Listening = false }, Cmd.none
  | TogglePresent ->
    if model.IsAudience then
      model, Cmd.none
    elif model.Presenting then
      { model with Presenting = false }, stopPresentCmd
    else
      { model with Presenting = true }, startPresentCmd model.Session
  | LiveReceive m ->
    // Audience side: apply the received tree/op through the same engine the
    // authoring loop uses (surgical for ops, wholesale for a full tree).
    let payload =
      match m with
      | LiveDriveMessage.FullTree j -> j
      | LiveDriveMessage.Op j -> j

    match Session.ingest model.Session payload with
    | Session.Ingested(_, next) -> withSession false next model
    | Session.IngestFailed _ -> model, Cmd.none
  | StartPairing ->
    { model with
        Pair =
          { pairEmpty with
              Role = Some PairRole.Presenter
              Status = WebRtc.PeerState.Connecting } },
    startOffererCmd
  | JoinPairing ->
    { model with
        Pair =
          { pairEmpty with
              Role = Some PairRole.Joiner } },
    Cmd.none
  | PairOfferReady token ->
    { model with
        Pair = { model.Pair with Offer = token } },
    Cmd.none
  | SetPairOfferInput s ->
    { model with
        Pair = { model.Pair with OfferInput = s } },
    Cmd.none
  | SubmitPairOffer ->
    // The paste box takes a bare pairing code OR a full join link — the
    // presenter's share surface hands out links now.
    let token = WebRtc.offerTokenOf model.Pair.OfferInput

    if token = "" then
      model, Cmd.none
    else
      { model with
          Pair =
            { model.Pair with
                Status = WebRtc.PeerState.Connecting
                Error = None } },
      startAnswererCmd token
  | PairAnswerReady token ->
    { model with
        Pair = { model.Pair with Answer = token } },
    Cmd.none
  | SetPairAnswerInput s ->
    { model with
        Pair = { model.Pair with AnswerInput = s } },
    Cmd.none
  | SubmitPairAnswer ->
    let token = model.Pair.AnswerInput.Trim()

    if token = "" then
      model, Cmd.none
    else
      { model with
          Pair = { model.Pair with Error = None } },
      acceptAnswerCmd token
  | PairStateChanged st ->
    let model =
      { model with
          Pair = { model.Pair with Status = st } }

    // Presenter side: once the data channel connects, push the current tree as the
    // initial sync so the joiner starts from the live creation.
    match st, model.Pair.Role with
    | WebRtc.PeerState.Connected, Some PairRole.Presenter -> model, pairSyncCmd model.Session
    | _ -> model, Cmd.none
  | PairError msg ->
    { model with
        Pair =
          { model.Pair with
              Error = Some msg
              Status = WebRtc.PeerState.Failed } },
    Cmd.none
  | CancelPairing -> { model with Pair = pairEmpty }, stopPairCmd
  | LoadTree tree ->
    // Loading an example re-points the parity pane at the session tree (a
    // previously picked corpus fixture would otherwise keep overriding it).
    let nextSession = Session.rebase tree model.Session

    let cleared =
      { model with
          Error = None
          ParityTs = None
          ParityFs = None
          ParityFixture = None }

    let nextModel, sessionCmd = withSession true nextSession cleared
    nextModel, Cmd.batch [ parityPostCmd (parityInput nextModel |> Option.map fst); sessionCmd ]
  | Share ->
    match model.Session.Tree with
    | Some tree ->
      model,
      Cmd.ofEffect (fun _ ->
        effects.WriteToClipboard(Permalink.shareUrl tree)
        Permalink.writeToHash tree)
    | None -> model, Cmd.none
  | RunCompare ->
    if model.Comparing || model.Prompt.Trim() = "" || not model.KeyPresent then
      model, Cmd.none
    else
      { model with
          Comparing = true
          Error = None },
      Cmd.OfAsync.perform
        (fun () -> Compare.compareEmissions (providerFor model.ProviderId) model.Model model.Prompt)
        ()
        CompareDone
  | CompareDone result ->
    { model with
        Comparing = false
        Compare = Some result },
    Cmd.none
  | SetKey k ->
    let providerId = model.ProviderId

    { model with KeyPresent = (k <> "") }, Cmd.ofEffect (fun _ -> (keyStoreFor providerId).Set k)
  | SelectProvider id ->
    if id = model.ProviderId then
      model, Cmd.none
    else
      let desc = Byok.descriptorFor id

      { model with
          ProviderId = desc.Id
          Model = desc.DefaultModel
          KeyPresent = (keyStoreFor desc.Id).Has()
          Error = None },
      Cmd.none
  | ClearConversation ->
    let cleared =
      { model with
          Prompt = ""
          AgentTimeline = []
          Panels = Panels.empty
          Asks = Map.empty
          AgentMessages = []
          RunTokensIn = 0
          RunTokensOut = 0
          RunIteration = 0
          SessionTokens = 0
          SessionCostUsd = 0.0
          SessionCostKnown = true
          Elapsed = 0
          RunEpoch = model.RunEpoch + 1
          Error = None
          ConvUnseen = false
          Compare = None
          RefineBaseline = None
          Site = None
          ParityFixture = None
          ParityTs = None
          ParityFs = None }

    // A cleared conversation holds no asks, so nothing listens to their stores;
    // their clocks stop on the epoch the clear moved.
    let next, cmd = withSession true Session.empty cleared
    next, Cmd.batch [ cmd; Cmd.ofEffect (fun _ -> askUnwatchAll ()) ]
  | AgentEmit e ->
    // Accumulate the run + session tallies live as each model call reports its
    // usage; append the entry to the streamed transcript. Session cost is priced
    // per call at the model in effect for that call, so a provider switch
    // between runs never re-prices earlier spend.
    let model =
      match e with
      | Agent.TimelineEntry.ModelCall(_, iteration, usage) ->
        let tIn, tOut =
          match usage with
          | Some u -> u.InputTokens, u.OutputTokens
          | None -> 0, 0

        let callCost = Byok.estimateCostUsd model.Model tIn tOut

        { model with
            RunIteration = iteration
            RunTokensIn = model.RunTokensIn + tIn
            RunTokensOut = model.RunTokensOut + tOut
            SessionTokens = model.SessionTokens + tIn + tOut
            SessionCostUsd = model.SessionCostUsd + (callCost |> Option.defaultValue 0.0)
            SessionCostKnown = model.SessionCostKnown && callCost.IsSome }
      | _ -> model

    { model with
        AgentTimeline = model.AgentTimeline @ [ e ]
        // Streamed while the Editor tab was up (a background run, or a refine
        // the visitor tabbed away from) – light the Conversation tab's dot.
        ConvUnseen = model.ConvUnseen || model.WorkspaceTab = WorkspaceTab.Editor },
    Cmd.none
  | NavigatorEdit s
  | AgentSession s -> withSession true s model
  | SiteAction action ->
    // Fold the site action (pure — `SiteView.step` owns the semantics). When
    // the live session changed (a page-set load, a page switch, a cross-page
    // move's source leg, a paired undo), propagate it through `withSession`.
    let stepped = SiteView.step action model.Site model.Session

    if stepped.SessionChanged then
      withSession true stepped.Session { model with Site = stepped.Site }
    else
      { model with Site = stepped.Site }, Cmd.none
  | AgentPanels store ->
    // A panel-turn emission advanced the panel store – the transcript's live
    // panel rows re-render from it. A panel may carry Math; re-enhance.
    { model with Panels = store }, mathEnhanceCmd
  | DemoSend ->
    // The keyless scripted demo (Phase 466): a canned provider drives the REAL
    // loop, streaming a progress panel + a growing findings table into the
    // transcript. No key, no network – a fresh provider per run so the script
    // starts from its first turn every time.
    if model.AgentRunning then
      model, Cmd.none
    else
      beginRun
        (startAgentCmd (Demo.createProvider ()) model.Session model.Panels [] Demo.prompt "scripted-demo" "")
        model
  | AgentDone result ->
    { model with
        AgentRunning = false
        AgentMessages = result.FinalMessages
        RefineBaseline =
          (match result.ProviderError with
           | Some _ -> None
           | None -> model.RefineBaseline)
        Error =
          match result.ProviderError with
          | Some e ->
            Some
              { Source = "agent"
                Message = e.Message }
          | None -> model.Error },
    Cmd.none
  | AskOpened envelopeWire ->
    // The loop already decode-gated the envelope; a failure here is unreachable
    // in practice, but resolve-with-Declined keeps the loop suspension safe.
    (match Elc.decodeEnvelope envelopeWire with
     | Ok env ->
       let record = Ask.opened env envelopeWire

       { model with
           Asks = Map.add env.ElicitationId record model.Asks },
       Cmd.batch [ askOpenCmd record; askEffectsCmd (Ask.start model.RunEpoch record) ]
     | Error _ ->
       model,
       Cmd.ofEffect (fun _ ->
         match pendingAskResolve.Value with
         | Some resolve ->
           pendingAskResolve.Value <- None

           resolve (
             Elc.encodeOutcome
               { ElicitationId = "unknown"
                 Outcome = ElicitationOutcome.Declined }
           )
         | None -> ()))
  | AskResolved(elicitationId, outcome) ->
    match Map.tryFind elicitationId model.Asks with
    | Some record when record.Outcome.IsNone ->
      let wire =
        Elc.encodeOutcome
          { ElicitationId = elicitationId
            Outcome = outcome }

      { model with
          Asks =
            Map.add
              elicitationId
              { record with
                  Outcome = Some(Ask.outcomeKindName outcome, wire) }
              model.Asks },
      // Fire the stored continuation – the suspended loop resumes with the
      // typed outcome as the askUser tool result.
      Cmd.ofEffect (fun _ ->
        askUnwatch elicitationId

        match pendingAskResolve.Value with
        | Some resolve ->
          pendingAskResolve.Value <- None
          resolve wire
        | None -> ())
    | _ -> model, Cmd.none
  | StopAgent ->
    // A Stop while a question is pending resolves it as Declined, so the
    // suspended loop can wake, observe the abort flag, and halt cleanly.
    let pendingAsk =
      model.Asks
      |> Map.toList
      |> List.tryPick (fun (id, r) -> if r.Outcome.IsNone then Some id else None)

    model,
    Cmd.ofEffect (fun dispatch ->
      agentAbort.Value <- true

      match pendingAsk with
      | Some id when pendingAskResolve.Value.IsSome -> dispatch (AskResolved(id, ElicitationOutcome.Declined))
      | _ -> ())
  | AskPane msg ->
    let asks, effects = Ask.update model.RunEpoch msg model.Asks
    { model with Asks = asks }, askEffectsCmd effects
  | Tick epoch ->
    if model.AgentRunning && epoch = model.RunEpoch then
      { model with
          Elapsed = model.Elapsed + 1 },
      tickCmd epoch
    else
      model, Cmd.none
  | SourceCard(ProjectionSync.Msg.Select t) -> { model with OutputTab = t }, Cmd.none
  | SourceCard(ProjectionSync.Msg.Copy text) -> model, Cmd.ofEffect (fun _ -> effects.WriteToClipboard text)
  | Nav msg ->
    let next, effects = Navigator.update model.Session msg model.Nav

    let model, cmds =
      effects
      |> List.fold
        (fun (m, cmds) effect ->
          match effect with
          | Navigator.Effect.Edited session ->
            let m, cmd = update (NavigatorEdit session) m
            m, cmd :: cmds
          | Navigator.Effect.Site siteMsg ->
            let m, cmd = update (SiteUi siteMsg) m
            m, cmd :: cmds
          | Navigator.Effect.DownloadLog ->
            let session = m.Session
            m, Cmd.ofEffect (fun _ -> Navigator.downloadLog session) :: cmds)
        ({ model with Nav = next }, [])

    model, Cmd.batch (List.rev cmds)
  | SelectWorkspaceTab t ->
    { model with
        WorkspaceTab = t
        // Selecting the Conversation acknowledges whatever streamed in.
        ConvUnseen =
          (if t = WorkspaceTab.Conversation then
             false
           else
             model.ConvUnseen) },
    Cmd.none
  // ── the Console pane ──────────────────────────────────────────────────────
  //
  // `Console.run` is pure over the console state and returns the next SESSION
  // only when an op genuinely applied — so a query, a refusal and a failure all
  // leave the tree exactly as it was, and the one path that changes it is the
  // one the apply pipeline permitted.
  | ConsolePane msg ->
    let console, session = Console.update model.Session msg model.Console
    let nextModel = { model with Console = console }

    match session with
    | Some next -> withSession true next nextModel
    | None -> nextModel, Cmd.none
  // ── the opt-in corpus contribution ────────────────────────────────────────
  //
  // Three legs, and the shape of them is the consent model. The tick is state;
  // the send is a separate act that re-reads the tick and refuses without it,
  // so nothing contributes as a side-effect of anything else; and the outcome
  // clears the tick, so consent is spent by the contribution it was given for.
  | ContributePane(Contribute.Msg.Consent agreed) ->
    { model with
        Contribute =
          { model.Contribute with
              Consented = agreed
              Status = "" } },
    Cmd.none
  | ContributePane Contribute.Msg.Send ->
    // Guarded on the consent AND on a configured sink. Neither guard is the
    // only one — the button is disabled without consent and the whole section
    // is absent without a sink — but a message handler that trusted its view
    // would be one refactor away from being wrong.
    if
      not model.Contribute.Consented
      || not Contribute.configured
      || model.Contribute.Sending
    then
      model, Cmd.none
    else
      let meta: Contribute.Meta =
        { ProviderId = model.ProviderId
          ModelId = model.Model
          CapturedAt = Contribute.isoNowUtc () }

      { model with
          Contribute = { model.Contribute with Sending = true } },
      Cmd.OfAsync.perform
        (fun () ->
          async {
            match Contribute.prepare meta model.Session with
            | Error reason -> return ContributionOutcome.Refused reason
            | Ok bundle -> return! Contribute.browserSink.Post bundle
          })
        ()
        ContributeDone
  | ContributeDone outcome ->
    { model with
        Contribute = Contribute.recorded model.Contribute outcome },
    Cmd.none
  | PatternBankPane msg ->
    let bank, picked = PatternBank.update msg model.PatternBank
    let nextModel = { model with PatternBank = bank }

    match picked with
    | Some tree -> update (LoadTree tree) nextModel
    | None -> nextModel, Cmd.none
  | ToolToggled msg ->
    { model with
        Tools = Disclosure.update msg model.Tools },
    Cmd.none
  | RunParity ->
    match parityInput model with
    | Some(wire, _) ->
      { model with
          ParityTs = None
          ParityFs = None },
      parityPostCmd (Some wire)
    | None -> model, Cmd.none
  | ParityReady host ->
    // A host iframe just mounted – feed it the current wire so it renders + reports.
    let frameId = if host = "ts" then tsFrameId else fsFrameId

    match parityInput model with
    | Some(wire, _) -> model, Cmd.ofEffect (fun _ -> postWireToFrame frameId wire)
    | None -> model, Cmd.none
  | ParityRendered(host, ok, canonical) ->
    let report = Some { Ok = ok; Canonical = canonical }

    (if host = "ts" then
       { model with ParityTs = report }
     else
       { model with ParityFs = report }),
    Cmd.none
  | SelectParityFixture id ->
    // "" (the "Current tree" option) finds no fixture and falls back to the
    // session tree; both host reports reset so the verdict re-derives.
    let model =
      { model with
          ParityFixture = parityFixtures |> Array.tryFind (fun f -> f.id = id)
          ParityTs = None
          ParityFs = None }

    model, parityPostCmd (parityInput model |> Option.map fst)
  | Send ->
    if model.AgentRunning || model.Prompt.Trim() = "" then
      model, Cmd.none
    else
      match Map.tryFind model.ProviderId agenticById with
      | Some prov when model.KeyPresent ->
        let prompt = model.Prompt

        beginRun
          (startAgentCmd prov model.Session model.Panels model.AgentMessages prompt model.Model "")
          { model with
              Prompt = ""
              // An ordinary Send is not a refinement: retire any captured
              // baseline rather than leave the navigator comparing this run's
              // emission against a version nobody asked about.
              RefineBaseline = None }
      | _ ->
        { model with
            Error =
              Some
                { Source = "agent"
                  Message = "Set your API key to send." } },
        Cmd.none
  // Phase 715 — the navigator loop's re-prompt. Three differences from `Send`,
  // all of them the point of the feature:
  //
  //  1. `priorMessages` is `[]`. The accumulated conversation ends with the
  //     model's own last emission, which is precisely the baseline being
  //     replaced; resuming it would hand the model back the thing the human
  //     just corrected and invite it to restore it.
  //  2. The prompt is `Session.refinePrompt` — the CURRENT tree injected through
  //     the loop's existing seam, so the context demonstrably carries the edited
  //     version.
  //  3. The system prompt gains `Session.refineSystemSuffix` — the human's ops
  //     since the last emission, framed as decided constraints.
  //
  // The baseline is captured BEFORE the run starts, from the session the run is
  // about to be given, so the later comparison is against the exact bytes that
  // were sent.
  | SiteUi msg ->
    let next, action = SiteView.update msg model.SiteUi
    let model = { model with SiteUi = next }

    match action with
    | Some action -> update (SiteAction action) model
    | None -> model, Cmd.none
  | RefinePane msg ->
    let next, sent =
      Refine.update model.KeyPresent model.AgentRunning model.Session.Tree.IsSome msg model.Refine

    let model = { model with Refine = next }

    match sent with
    | Some prompt -> update (RefineFromHere prompt) model
    | None -> model, Cmd.none
  | RefineFromHere prompt ->
    if model.AgentRunning || prompt.Trim() = "" || Option.isNone model.Session.Tree then
      model, Cmd.none
    else
      match Map.tryFind model.ProviderId agenticById with
      | Some prov when model.KeyPresent ->
        beginRun
          (startAgentCmd
            prov
            model.Session
            model.Panels
            []
            (Session.refinePrompt model.Session prompt)
            model.Model
            (Session.refineSystemSuffix model.Session))
          { model with
              RefineBaseline = Refine.baselineOf model.Session prompt }
      | _ ->
        { model with
            Error =
              Some
                { Source = "agent"
                  Message = "Set your API key to send." } },
        Cmd.none

// The chrome header is now the branded `topbar` (Feliz) defined near the view –
// brand mark + BYOK badge + provider/key controls + theme toggle.

// A short project intro rendered as a Fuaran tree (exhibit zero – the playground
// chrome is Fuaran too). Mirrors the showcase landing's intro so a visitor who
// lands straight on the playground gets the same framing + the nine-host claim,
// plus a door across to the showcase (the reciprocal of the showcase's door here).
let private heroIntro: Node<unit> =
  Fuaran.dashboard
    "pg-hero-block"
    { Defaults.dashboard with
        Children =
          [ Fuaran.markdown
              "pg-hero-intro"
              "**Fuaran** is a language for generative UI – an interface is *data*, a typed tree with one canonical wire format rather than framework code. The same artefact renders across **nine host languages** (F#, C#, Visual Basic, TypeScript, Python, Go, Kotlin, Rust, and Swift), so what you build here is portable by construction."
            Fuaran.heading
              "pg-hero-title"
              { Level = 1
                Text = TextSource.Literal "See what UI-as-data can do." }
            // The cross-link triangle: each site's front page links the other
            // two, one sentence per destination (operator convention).
            Fuaran.markdown
              "pg-hero-showcase"
              (sprintf
                "New here? Browse the **[showcase of what UI-as-data can do →](%s)** – a gallery of live demos, no key needed."
                showcaseHref)
            Fuaran.markdown
              "pg-hero-docs"
              "Building something? **[Read the docs →](https://fuaran-ui.io)** – the language guide, wire-format specification, and per-host get-started tracks." ] }

// ─── panes (Feliz, dispatching Msg; preview uses the F# renderer) ─────────────

let private paneCard (title: string) (body: ReactElement) : ReactElement =
  Html.div
    [ prop.className "fl-card"
      prop.children [ Html.h2 [ prop.className "fl-card-heading"; prop.text title ]; body ] ]

// ─── the unified conversation pane (the streamed self-debug loop) ─────────────

let private tlRow (key: int) (cls: string) (tag: string) (body: string) : ReactElement =
  Html.li
    [ prop.key key
      prop.className cls
      prop.children
        [ Html.span [ prop.className "fl-tl-tag"; prop.text tag ]
          Html.span [ prop.className "fl-tl-body"; prop.text body ] ] ]

// ─── live panel rows (Phase 466) ─────────────────────────────────────────────
//
// A panel row renders the panel's CURRENT tree from the store – so later ops
// update it in place – inside the panel's own isolated renderer scope
// (`StateStore.forScope`), which keeps every panel's reactive `Binding.State`
// keys off the default store and off every other panel. The row subscribes to
// its scope so post-turn interaction (tabs, filters – the write-back default)
// re-renders it with no host glue: the panel stays ALIVE after the run ends.

/// The panels' write-back substrate, and their dispatch policy.
///
/// A panel tree is MODEL-EMITTED and therefore untrusted, so the browser host's
/// deny-by-default posture is the right starting point and this runtime states
/// its own policy rather than reaching for the permissive opt-in. What it grants
/// is exactly one thing: `Action.SetState`.
///
/// Why that one is safe HERE. A panel renders through `renderWithSourcesInScope`,
/// and under a scope the renderer routes a `SetState` into
/// `StateStore.forScope <panel>` — a separate store instance — without ever
/// reaching this runtime's own `SetState`. So the containment is structural and
/// upstream of the gate: the write cannot touch the default store, cannot touch
/// another panel, and cannot address the host-reserved `host.` namespace (which
/// is refused as a namespace, whatever a policy says). The blast radius is the
/// panel's own state, which is the panel's own business. Note the coupling: this
/// runtime is used at exactly one site and that site is always scoped. Rendering
/// it UNSCOPED would put model-emitted writes in the default store.
///
/// Why it is needed. The prompt pack teaches `SetState` as the way a tree drives
/// its own state — a form's `onSubmit` writing a key a `Switch` reads to show a
/// confirmation, a button opening a modal — so models emit it, and while it was
/// denied every such panel was silently inert. The write-back default (a control
/// bound to `Binding.State`) is NOT gated and always worked, which is why tabs
/// and filters stayed live and the breakage was invisible: the panel looked
/// interactive right up to the point a model-authored button did nothing.
///
/// Why nothing else is granted. The remaining descriptors all reach PAST the
/// panel into the host or the network, and a serverless BYOK page holding the
/// visitor's key is the host that can least afford them: `Call` fetches a
/// model-chosen endpoint (outbound egress — and the prompt pack teaches it as
/// the ordinary form submit, so it will be emitted and must be refused here,
/// where there is no backend for it to mean anything); `Notify` injects into the
/// host's own window-event plane; `Navigate` steers the page; `WriteToClipboard`
/// plants content the visitor may later paste somewhere with authority;
/// `AiTool`, `ReadFileBody` and `ApplyTreeOp` are host capabilities no rendered
/// panel is entitled to. A gap between what the prompt teaches and what this
/// host grants is expected rather than a defect — the pack teaches the language
/// to hosts that have a backend and a trust boundary; this page has neither.
///
/// `CommitLocal` is the one deny that is a judgement call rather than a clear
/// case, recorded so it can be revisited on evidence: it is renderer-internal
/// choreography for the taught `Local`-buffer "Apply" flow, but it dispatches a
/// window event keyed on a MODEL-CHOSEN node id, so it is the one grant whose
/// effect would not be confined to the emitting panel. It stays denied until a
/// panel that needs it can be exercised end to end.
let private panelRuntime: Runtime.IFuaranRuntime =
  // Effects delegate to the stock browser runtime; only the policy is ours. Its
  // own deny-by-default `CanDispatch` is never consulted — the renderer asks
  // THIS wrapper — so the page stays absent from a `grep permissive` sweep for
  // hosts running the pre-0.14.0 allow-everything posture.
  let effects = BrowserRuntime.create ()

  { new Runtime.IFuaranRuntime with
      member _.CanDispatch(action) =
        match action with
        | Runtime.ActionDescriptor.SetState _ -> true
        | _ -> false

      member _.Call(endpoint, onResult) = effects.Call(endpoint, onResult)
      member _.Notify(channel, payload) = effects.Notify(channel, payload)
      member _.Navigate(route) = effects.Navigate(route)
      member _.SetState(key, value) = effects.SetState(key, value)

      member _.InvokeAiTool(toolName, args) = effects.InvokeAiTool(toolName, args)

      member _.WriteToClipboard(text) = effects.WriteToClipboard(text)

      member _.ReadFileBody(file, encoding, onRead) =
        effects.ReadFileBody(file, encoding, onRead)

      member _.Warn(message) = effects.Warn(message)
      member _.LayoutObserver = effects.LayoutObserver

      member _.TryRenderCustom(moduleId, componentId, props) =
        effects.TryRenderCustom(moduleId, componentId, props)

      member _.TryGetCustomRenderer(moduleId, componentId) =
        effects.TryGetCustomRenderer(moduleId, componentId)

      member _.TryRenderCustomInScope(scope, moduleId, componentId, props) =
        effects.TryRenderCustomInScope(scope, moduleId, componentId, props)

      member _.TryGetCustomRendererInScope(scope, moduleId, componentId) =
        effects.TryGetCustomRendererInScope(scope, moduleId, componentId)

      member _.TryLoadGuest(scopeId) = effects.TryLoadGuest(scopeId) }

[<ReactComponent>]
let private PanelRow (panel: Panels.Panel) : ReactElement =
  let tick, setTick = React.useState 0

  let verified, setVerified = React.useState (None: Panels.VerifyReport option)

  // Re-render on any write within this panel's scope (interaction liveness);
  // re-subscribing per tick keeps the closure fresh, mirroring useStateKeys.
  React.useEffect (
    ((fun () -> (StateStore.forScope (Panels.scopeId panel.Id)).Subscribe(fun () -> setTick (tick + 1)))
    : unit -> unit -> unit),
    [| box panel.Id; box tick |]
  )

  let head =
    match List.tryLast panel.Chain with
    | Some entry -> entry.Hash.Substring(0, 8) + "…"
    | None -> panel.BaseHash.Substring(0, 8) + "…"

  Html.div
    [ prop.className "fl-panel"
      prop.children
        [ Html.div
            [ prop.className "fl-panel-head"
              prop.children
                [ Html.span
                    [ prop.className "fl-panel-title"
                      prop.text (panel.Title |> Option.defaultValue panel.Id) ]
                  Html.code [ prop.className "fl-panel-id"; prop.text ("#" + panel.Id) ]
                  Html.span
                    [ prop.className "fl-panel-chain"
                      prop.title
                        "This panel is its own hash-chained op stream: chain seed = the content hash of its first tree; every op links to its predecessor."
                      prop.text (sprintf "%d op(s) · head %s" (List.length panel.Chain) head) ]
                  Html.button
                    [ prop.className "fl-panel-verify"
                      prop.title
                        "Refold the panel from its recorded base tree + op stream through the real apply engine, and recompute its hash chain – proving the rendered panel is exactly its op-stream scope."
                      prop.text "⟲ verify replay"
                      prop.onClick (fun _ -> setVerified (Some(Panels.verify panel))) ]
                  (match verified with
                   | None -> Html.none
                   | Some report ->
                     let ok = report.ReplayOk && report.ChainOk

                     Html.span
                       [ prop.className (
                           if ok then
                             "fl-panel-badge fl-panel-ok"
                           else
                             "fl-panel-badge fl-panel-bad"
                         )
                         prop.text (
                           if ok then
                             sprintf "✓ replayed %d op(s) – tree + chain match" report.Steps
                           else
                             sprintf
                               "✗ replay diverged (tree %s, chain %s)"
                               (if report.ReplayOk then "ok" else "differs")
                               (if report.ChainOk then "ok" else "differs")
                         ) ]) ] ]
          Html.div
            [ prop.className "fl-panel-body"
              prop.children
                [ Render.renderWithSourcesInScope
                    (Panels.scopeId panel.Id)
                    BindingResolver.empty
                    panelRuntime
                    ignore
                    panel.Tree
                  |> Rendered.toReact ] ] ] ]

/// Run mode (Phase 2078): the posture and the run's records are `Node` views,
/// and the running app between them is the emission, drawn apart in its own
/// state scope (`RunMode.draw`). A click on it reaches the bounded loop through
/// this one listener, on the element that holds it.
let private runView (run: RunMode.State) (dispatch: Msg -> unit) : ReactElement =
  Html.div
    [ prop.className "fl-run"
      prop.children
        [ RunMode.posture |> drawNode ignore
          Html.div
            [ prop.className "fl-run-surface"
              prop.onClick (fun ev ->
                match RunMode.interaction (box ev) with
                | Some nodeId -> dispatch (RunInteract nodeId)
                | None -> ())
              prop.children [ RunMode.draw run |> Rendered.toReact ] ]
          RunMode.records run |> drawNode ignore ] ]

/// An ask row (Phase 465 §18): the head and the answer controls drawn as
/// `Node` views, the decoded question between them rendered in the ask's own
/// state scope under its deny-by-default runtime — see `Ask.runtime`.
let private askRow (record: Ask.AskRecord) (dispatch: Msg -> unit) : ReactElement =
  let id = record.Envelope.ElicitationId

  Html.div
    [ prop.className (
        if record.Outcome.IsSome then
          "fl-ask fl-ask-resolved"
        else
          "fl-ask"
      )
      prop.children
        [ Ask.head record |> drawNode (AskPane >> dispatch)
          Html.div
            [ prop.className "fl-ask-body"
              prop.children
                [ Render.renderWithSourcesInScope
                    (Ask.scopeId id)
                    BindingResolver.empty
                    Ask.runtime.Value
                    ignore
                    record.Envelope.Tree
                  |> Rendered.toReact ] ]
          Ask.foot record |> drawNode (AskPane >> dispatch) ] ]

let private timelineEntryView
  (panels: Panels.PanelStore)
  (asks: Map<string, Ask.AskRecord>)
  (dispatch: Msg -> unit)
  (entry: Agent.TimelineEntry)
  : ReactElement =
  let key = Agent.entryOrd entry

  match entry with
  | Agent.TimelineEntry.UserPrompt(_, text) -> tlRow key "fl-tl fl-tl-user" "you" text
  | Agent.TimelineEntry.ModelCall(_, iteration, usage) ->
    let body =
      match usage with
      | Some u -> sprintf "%d in / %d out tokens" u.InputTokens u.OutputTokens
      | None -> "model responded"

    tlRow key "fl-tl fl-tl-call" (sprintf "call #%d" iteration) body
  | Agent.TimelineEntry.ModelText(_, text) -> tlRow key "fl-tl fl-tl-text" "says" text
  | Agent.TimelineEntry.Emission(_, mode, ok, summary) ->
    tlRow
      key
      (if ok then
         "fl-tl fl-tl-emit"
       else
         "fl-tl fl-tl-emit fl-tl-bad")
      (if ok then "emit " + mode else "emit failed")
      summary
  | Agent.TimelineEntry.ToolCall(_, name, input, resultSummary, ok) ->
    Html.li
      [ prop.key key
        prop.className (
          if ok then
            "fl-tl fl-tl-tool"
          else
            "fl-tl fl-tl-tool fl-tl-bad"
        )
        prop.children
          [ Html.span [ prop.className "fl-tl-tag"; prop.text ("🔧 " + name) ]
            Html.details
              [ prop.className "fl-tl-details"
                prop.children
                  [ Html.summary [ prop.text resultSummary ]
                    Html.pre [ prop.className "fl-code"; prop.text (Agent.jsonPretty input) ] ] ] ] ]
  | Agent.TimelineEntry.PanelEmission(_, panelId, mode, ok, isNew, summary) ->
    if not ok then
      tlRow key "fl-tl fl-tl-emit fl-tl-bad" "panel failed" summary
    elif isNew then
      // The panel's first appearance mounts its LIVE row here: rendered from
      // the panel store, so every later op updates it in this same spot.
      match Map.tryFind panelId panels.Panels with
      | Some panel ->
        Html.li
          [ prop.key key
            prop.className "fl-tl fl-tl-panel"
            prop.children [ PanelRow panel ] ]
      | None -> tlRow key "fl-tl fl-tl-emit" ("panel " + panelId) summary
    else
      tlRow key "fl-tl fl-tl-emit" ("panel " + mode) summary
  | Agent.TimelineEntry.Ask(_, elicitationId, summary) ->
    // The ask's LIVE row mounts here (Phase 465 §18): the decoded question
    // tree rendered in its own state scope, with the host's answer gate –
    // exactly as a panel's first appearance mounts its live row.
    match Map.tryFind elicitationId asks with
    | Some record ->
      Html.li
        [ prop.key key
          prop.className "fl-tl fl-tl-ask"
          prop.children [ askRow record dispatch ] ]
    | None -> tlRow key "fl-tl fl-tl-ask" "ask" summary
  | Agent.TimelineEntry.Halt(_, reason, detail) ->
    let body =
      Agent.haltLabel reason
      + (match detail with
         | Some d -> " (" + d + ")"
         | None -> "")

    tlRow key "fl-tl fl-tl-halt" "halt" body

/// Compact token count for the status bar: 850 / 12.4k / 2.0M.
let private fmtTokens (n: int) : string =
  if n >= 1_000_000 then
    sprintf "%.1fM" (float n / 1_000_000.0)
  elif n >= 1_000 then
    sprintf "%.1fk" (float n / 1_000.0)
  else
    string n

/// An indicative dollar figure: "≈$0.12", or "<$0.01" for a nonzero sliver.
let private fmtUsd (c: float) : string =
  if c >= 0.005 then sprintf "≈$%.2f" c
  elif c > 0.0 then "<$0.01"
  else "≈$0.00"

/// The live telemetry status bar (Phase 328, budget-aware since Phase 115): the
/// current run's call count + token tally reported against the hard budget
/// backstop, an indicative run cost, the session total, the elapsed timer, and
/// the Stop button (visible only while a run is in flight). Rendered before the
/// first prompt too, so the caps are visible up front.
let private statusBar (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let budget = Agent.defaultBudget
  let runTokens = model.RunTokensIn + model.RunTokensOut

  let runCost =
    match Byok.estimateCostUsd model.Model model.RunTokensIn model.RunTokensOut with
    | Some c when runTokens > 0 -> " · " + fmtUsd c
    | _ -> ""

  let sessionCost =
    if model.SessionCostKnown && model.SessionTokens > 0 then
      " · " + fmtUsd model.SessionCostUsd
    else
      ""

  let item (text: string) =
    Html.span [ prop.className "fl-status-item"; prop.text text ]

  Html.div
    [ prop.className "fl-status"
      prop.children
        [ item (sprintf "call %d/%d" model.RunIteration budget.MaxIterations)
          item (sprintf "run %s / %s tokens%s" (fmtTokens runTokens) (fmtTokens budget.MaxTokens) runCost)
          item (sprintf "session %s tokens%s" (fmtTokens model.SessionTokens) sessionCost)
          item (sprintf "%ds" model.Elapsed)
          (if model.AgentRunning then
             Html.span [ prop.className "fl-status-item fl-status-live"; prop.text "● running" ]
           else
             Html.none)
          (if model.AgentRunning then
             Html.button
               [ prop.className "fl-btn ghost fl-status-stop"
                 prop.text "◼ Stop"
                 prop.onClick (fun _ -> dispatch StopAgent) ]
           else
             Html.none) ] ]

let private transcriptView (model: Model) (dispatch: Msg -> unit) : ReactElement =
  if List.isEmpty model.AgentTimeline then
    Html.div
      [ prop.className "fl-empty"
        prop.text
          "Send a prompt – the model emits a UI, then inspects what actually rendered and repairs it. The conversation, tool calls, emissions, live panels, and typed questions stream here." ]
  else
    Html.ol
      [ prop.className "fl-timeline"
        prop.children [ for entry in model.AgentTimeline -> timelineEntryView model.Panels model.Asks dispatch entry ] ]

// The transcript follows the conversation: whenever the timeline changes, the
// scroll container snaps to the newest row – unless the user has scrolled up
// to read, in which case it stays put until they return near the bottom.
[<ReactComponent>]
let private TranscriptPane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let container = React.useElementRef ()
  // True while the user is at (or near) the bottom – only then follow new rows.
  let pinned = React.useRef true

  React.useEffect (
    (fun () ->
      match container.current with
      | Some el when pinned.current -> el.scrollTop <- el.scrollHeight
      | _ -> ()),
    [| box model.AgentTimeline |]
  )

  Html.div
    [ prop.className "fl-transcript"
      prop.ref container
      prop.onScroll (fun _ ->
        match container.current with
        | Some el -> pinned.current <- el.scrollHeight - el.scrollTop - el.clientHeight < 48.0
        | None -> ())
      prop.children [ transcriptView model dispatch ] ]

let private conversationPane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let conversationEmpty =
    Option.isNone model.Session.Tree && List.isEmpty model.AgentTimeline

  Html.div
    [ prop.className "fl-chat"
      prop.children
        [ statusBar model dispatch
          TranscriptPane model dispatch
          Html.textarea
            [ prop.className "fl-prompt"
              prop.value model.Prompt
              prop.placeholder "Describe a UI to build (or an edit to make)…"
              prop.disabled model.AgentRunning
              prop.onChange (fun (v: string) -> dispatch (SetPrompt v)) ]
          Html.div
            [ prop.className "fl-send-row"
              prop.children
                [ Html.button
                    [ prop.className "fl-send"
                      prop.disabled (model.AgentRunning || not model.KeyPresent)
                      prop.text (if model.AgentRunning then "Running…" else "Send")
                      prop.onClick (fun _ -> dispatch Send) ]
                  // Client-only voice input (Phase 401) – shown only where the
                  // browser supports it; a graceful no-op otherwise.
                  (if model.VoiceSupported then
                     Html.button
                       [ prop.className (if model.Listening then "fl-mic fl-mic-live" else "fl-mic")
                         prop.disabled model.AgentRunning
                         prop.title
                           "Dictate your prompt – the demo sends audio nowhere; your browser does the speech recognition"
                         prop.text (
                           if model.Listening then
                             "● Listening… tap to stop"
                           else
                             "🎤 Speak"
                         )
                         prop.onClick (fun _ -> dispatch ToggleMic) ]
                   else
                     Html.none)
                  Html.button
                    [ prop.className "fl-btn ghost"
                      prop.disabled (model.AgentRunning || conversationEmpty)
                      prop.title
                        "Clear the conversation, the emitted UI, and the counters – start fresh. Your key and settings stay."
                      prop.text "Clear"
                      prop.onClick (fun _ -> dispatch ClearConversation) ]
                  (if model.AgentRunning then
                     Html.button
                       [ prop.className "fl-btn ghost"
                         prop.text "◼ Stop"
                         prop.onClick (fun _ -> dispatch StopAgent) ]
                   else
                     Html.none) ] ]
          (if model.VoiceSupported then
             Html.p
               [ prop.className "fl-voice-note"
                 prop.text (
                   if model.Listening then
                     "Listening… speak your prompt, then tap Send. Your audio never reaches our servers – there are none."
                   else
                     "Or tap Speak and say it – e.g. \"build me a dashboard with a revenue chart and a filter\". Audio stays in your browser."
                 ) ]
           else
             Html.none)
          // The keyless panel-turns demo (Phase 466): a scripted agent drives
          // the real loop, streaming live panels into this transcript.
          Html.div
            [ prop.className "fl-demo-row"
              prop.children
                [ Html.button
                    [ prop.className "fl-demo"
                      prop.disabled model.AgentRunning
                      prop.title
                        "A canned script drives the real agent loop – no key, no network – so you can watch panel turns stream: a live progress panel, a findings table growing row by row, a reach-back to an earlier panel by id, and a typed question you answer through a validated contract."
                      prop.text "▶ Watch a scripted agent stream live panels & ask you a typed question – no key needed"
                      prop.onClick (fun _ -> dispatch DemoSend) ] ] ] ] ]

/// The Inspect ⇄ Run switch (Phase 761). Inspect shows what the model emitted;
/// Run makes it work. The same decoded tree either way — the difference is
/// entirely in who is holding it, which is the claim the toggle exists to make
/// checkable rather than assertable.
let private runToggle (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let running = model.Run.IsSome

  Html.div
    [ prop.className "fl-run-toggle"
      prop.children
        [ Html.button
            [ prop.className (if running then "fl-run-tab" else "fl-run-tab is-active")
              prop.disabled (not running)
              prop.title "The static render — what the model emitted."
              prop.text "Inspect"
              prop.onClick (fun _ ->
                if running then
                  dispatch ToggleRun) ]
          Html.button
            [ prop.className (if running then "fl-run-tab is-active" else "fl-run-tab")
              prop.disabled running
              prop.title
                "Run the emission under the bounded program loop — state, bounded actions and closure-free effects, in this tab, with no server round-trip."
              prop.text "Run"
              prop.onClick (fun _ ->
                if not running then
                  dispatch ToggleRun) ] ] ]

/// `runControls` is `None` for a surface that must not offer Run at all — the
/// audience window, whose whole contract is that it mirrors the presenter and
/// authors nothing. Explicit rather than a dead toggle wired to `ignore`: a
/// control that is present and does nothing is worse than one that is absent.
let private previewPane (runControls: (Msg -> unit) option) (model: Model) : ReactElement =
  // The `.fl-preview-root` wrapper is the Navigator's highlight scope (Phase
  // 710): it is how "the rendered element carrying this node id" is resolved to
  // the SESSION tree rather than to a same-id node in some other tree rendered
  // elsewhere on the page (a transcript panel, an ask envelope). Purely a
  // scoping hook — it carries no layout of its own.
  match model.Session.Tree with
  | None -> Html.div [ prop.className "fl-empty"; prop.text "Your generated UI renders here." ]
  | Some tree ->
    let renderStatic () =
      Render.renderWithSources BindingResolver.empty ignore tree |> Rendered.toReact

    let children =
      match runControls with
      | None -> [ renderStatic () ]
      | Some dispatch ->
        let body =
          match model.Run with
          | None -> renderStatic ()
          | Some run -> runView run dispatch

        [ runToggle model dispatch; body ]

    Html.div [ prop.className "fl-preview-root"; prop.children children ]

// The former Inspector pane (the wire JSON in a `<pre>`) is superseded by the
// Source card's "Wire JSON" tab (2026-07-30 recomposition).

// ─── cross-device pairing panel (Phase 295 Stage 2) ──────────────────────────
//
// The serverless WebRTC handshake made visible: the presenter's offer and the
// joiner's answer are each shown as a QR code + a copy-paste token, carried
// across out-of-band (there is no signalling server). A single STUN server does
// NAT traversal; the UI data itself flows peer-to-peer over the data channel.

let private pairStatusText (s: WebRtc.PeerState) : string =
  match s with
  | WebRtc.PeerState.New -> ""
  | WebRtc.PeerState.Connecting -> "Connecting…"
  | WebRtc.PeerState.Connected -> "✓ Connected – driving live, peer-to-peer"
  | WebRtc.PeerState.Disconnected -> "Disconnected – the peer may have closed their tab"
  | WebRtc.PeerState.Failed -> "Connection failed – cancel and try again"
  | WebRtc.PeerState.Closed -> "Connection closed"

/// A generated handshake token shown as a scannable QR (when it fits one) plus a
/// read-only copy box – the thing the operator carries to the other device.
let private pairTokenShare (step: string) (token: string) : ReactElement =
  let qr = WebRtc.qrDataUrl token 4

  Html.div
    [ prop.className "fl-pair-token"
      prop.children
        [ Html.p [ prop.className "fl-pair-step"; prop.text step ]
          (if token = "" then
             Html.p [ prop.className "fl-pair-wait"; prop.text "Generating pairing code…" ]
           else
             Html.div
               [ prop.className "fl-pair-share"
                 prop.children
                   [ (if qr <> "" then
                        Html.img [ prop.className "fl-pair-qr"; prop.src qr; prop.alt "Pairing QR code" ]
                      else
                        Html.none)
                     Html.textarea
                       [ prop.className "fl-pair-code"
                         prop.readOnly true
                         prop.rows 3
                         prop.value token ]
                     Html.button
                       [ prop.className "fl-btn ghost"
                         prop.text "Copy code"
                         prop.onClick (fun _ -> effects.WriteToClipboard token) ] ] ]) ] ]

/// A paste box for the peer's token + the button that consumes it.
let private pairTokenPaste
  (step: string)
  (value: string)
  (placeholder: string)
  (btnLabel: string)
  (onInput: string -> unit)
  (onSubmit: unit -> unit)
  : ReactElement =
  Html.div
    [ prop.className "fl-pair-paste"
      prop.children
        [ Html.p [ prop.className "fl-pair-step"; prop.text step ]
          Html.textarea
            [ prop.className "fl-pair-code"
              prop.rows 3
              prop.placeholder placeholder
              prop.value value
              prop.onChange (fun (v: string) -> onInput v) ]
          Html.button
            [ prop.className "fl-btn"
              prop.disabled (value.Trim() = "")
              prop.text btnLabel
              prop.onClick (fun _ -> onSubmit ()) ] ] ]

let private pairPanel (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let p = model.Pair

  let statusLine =
    let text = pairStatusText p.Status

    if text = "" then
      Html.none
    else
      Html.p
        [ prop.className (
            if p.Status = WebRtc.PeerState.Connected then
              "fl-pair-status fl-pair-status-ok"
            elif p.Status = WebRtc.PeerState.Failed then
              "fl-pair-status fl-pair-status-bad"
            else
              "fl-pair-status"
          )
          prop.text text ]

  let errorLine =
    match p.Error with
    | Some e -> Html.p [ prop.className "fl-pair-status fl-pair-status-bad"; prop.text e ]
    | None -> Html.none

  let cancelBtn =
    Html.button
      [ prop.className "fl-btn ghost fl-pair-cancel"
        prop.text (
          if p.Status = WebRtc.PeerState.Connected then
            "◼ End session"
          else
            "Cancel"
        )
        prop.onClick (fun _ -> dispatch CancelPairing) ]

  match p.Role with
  | None ->
    Html.div
      [ prop.className "fl-pair-entry"
        prop.children
          [ Html.div
              [ prop.className "fl-pair-entry-head"
                prop.children
                  [ Html.span
                      [ prop.className "fl-pair-entry-title"
                        prop.text "📱 Live-drive across devices" ]
                    Html.button
                      [ prop.className "fl-present"
                        prop.text "🔗 Pair a device"
                        prop.onClick (fun _ -> dispatch StartPairing) ]
                    Html.button
                      [ prop.className "fl-btn ghost"
                        prop.text "Join a paired session →"
                        prop.onClick (fun _ -> dispatch JoinPairing) ] ] ]
            Html.p
              [ prop.className "fl-livedrive-note"
                prop.text
                  "Drive a second device's UI live over a peer-to-peer WebRTC link – scan a QR to connect, no server, no account. The UI travels as data; a STUN server only helps the two find each other, and your API key never crosses the link." ] ] ]
  | Some PairRole.Presenter ->
    Html.div
      [ prop.className "fl-pair"
        prop.children
          [ Html.h3
              [ prop.className "fl-pair-title"
                prop.text "Pair a device – you are presenting" ]
            pairTokenShare
              "1. Scan this QR with the other device's camera – it opens this site and starts joining automatically. \
(Or send that device the link below – pasting it into “Join a paired session” works too.)"
              (if p.Offer = "" then "" else WebRtc.joinLinkFor p.Offer)
            pairTokenPaste
              "2. Paste the answer code the other device shows back, then connect:"
              p.AnswerInput
              "Paste the answer code from the other device…"
              "Connect"
              (SetPairAnswerInput >> dispatch)
              (fun () -> dispatch SubmitPairAnswer)
            statusLine
            errorLine
            cancelBtn ] ]
  | Some PairRole.Joiner ->
    Html.div
      [ prop.className "fl-pair"
        prop.children
          [ Html.h3 [ prop.className "fl-pair-title"; prop.text "Join a paired session" ]
            pairTokenPaste
              "1. Paste the join link (or pairing code) from the presenting device:"
              p.OfferInput
              "Paste the join link or pairing code…"
              "Generate answer"
              (SetPairOfferInput >> dispatch)
              (fun () -> dispatch SubmitPairOffer)
            (if p.Answer <> "" then
               pairTokenShare
                 "2. Send this answer code back to the presenting device (copy it into a chat) and paste it there:"
                 p.Answer
             else
               Html.none)
            statusLine
            errorLine
            cancelBtn ] ]

let private galleryPane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  Html.div
    [ prop.className "fl-gallery"
      prop.children
        [ Html.p
            [ prop.className "fl-gallery-intro"
              prop.text
                "One cool simple app per feature. Load one – no key needed – read its source in the Output box, then edit it by prompt:" ]
          // Grouped by the entry's own `Feature` tag, in the display order of the
          // examples that lead each area — the grouping is derived from the list,
          // never a second list to keep in step with it.
          for feature in Gallery.features do
            Html.div
              [ prop.className "fl-gallery-group"
                prop.children
                  [ Html.p [ prop.className "fl-gallery-feature"; prop.text feature ]
                    Html.div
                      [ prop.className "fl-gallery-buttons"
                        prop.children
                          [ for ex in Gallery.examples |> List.filter (fun e -> e.Feature = feature) ->
                              Html.button
                                [ prop.className "fl-example"
                                  prop.text ex.Title
                                  // The blurb rides the native tooltip rather than a
                                  // second line of chrome — the pane is narrow, and a
                                  // title attribute is announced by screen readers too.
                                  prop.title ex.Blurb
                                  prop.onClick (fun _ -> dispatch (LoadTree ex.Tree)) ] ] ] ] ]
          // The Pattern Bank fast path – deterministic structural lookup (the real
          // Fuaran.Core findBySignature engine), no key, no model. Picking a match
          // loads it into the playground through the same LoadTree path as the
          // gallery, ready to edit by prompt.
          PatternBank.view model.PatternBank |> drawNode (PatternBankPane >> dispatch)
          Html.button
            [ prop.className "fl-share"
              prop.disabled model.Session.Tree.IsNone
              prop.text "Copy share link"
              prop.onClick (fun _ -> dispatch Share) ]
          // Serverless live-drive (Phase 295) – drive another window's UI live,
          // no server: the tree + each edit stream over a same-origin channel and
          // re-render there. Stage 1 opens a second window on this machine.
          Html.div
            [ prop.className "fl-livedrive"
              prop.children
                [ Html.button
                    [ prop.className (
                        if model.Presenting then
                          "fl-present fl-present-live"
                        else
                          "fl-present"
                      )
                      prop.disabled model.Session.Tree.IsNone
                      prop.text (
                        if model.Presenting then
                          "◼ Stop presenting"
                        else
                          "▶ Present live to another window"
                      )
                      prop.onClick (fun _ -> dispatch TogglePresent) ]
                  Html.p
                    [ prop.className "fl-livedrive-note"
                      prop.text (
                        if model.Presenting then
                          "Live – a second window is mirroring this UI. Every prompt/edit streams to it as data; no server, and your key stays here in this tab."
                        else
                          "Opens a second window and drives its UI live from here – the UI travels as data over a same-origin channel, not pixels. Your API key never crosses it. To drive another DEVICE, use “Live-drive across devices” near the top."
                      ) ] ] ] ] ]

let private armView (label: string) (arm: Compare.ArmResult) : ReactElement =
  Html.div
    [ prop.className "fl-arm"
      prop.children
        [ Html.h3 [ prop.className "fl-arm-title"; prop.text label ]
          Html.div
            [ prop.className (if arm.Valid then "fl-valid" else "fl-invalid")
              prop.text ((if arm.Valid then "✓ " else "✗ ") + arm.ValidityReason) ]
          Html.pre [ prop.className "fl-arm-text"; prop.text arm.Text ] ] ]

let private comparePane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  Html.div
    [ prop.className "fl-compare"
      prop.children
        [ Html.button
            [ prop.className "fl-compare-run"
              prop.disabled (model.Comparing || not model.KeyPresent)
              prop.text (
                if model.Comparing then
                  "Comparing…"
                else
                  "Compare on the current prompt"
              )
              prop.onClick (fun _ -> dispatch RunCompare) ]
          (match model.Compare with
           | Some r ->
             Html.div
               [ prop.className "fl-compare-results"
                 prop.children
                   [ armView "Fuaran (typed, verified)" r.Fuaran
                     armView "Conventional JS" r.Conventional ] ]
           | None ->
             Html.p
               [ prop.className "fl-compare-intro"
                 prop.text
                   "Runs the current prompt twice – typed Fuaran vs conventional HTML/JS – and checks each emission for validity. The typed arm is verifiably valid or rejected; the freeform arm only plausibly so." ]) ] ]

// The former Output box (Phase 329's tabbed `CodeBlock` projection) is
// superseded by the Source card (`ProjectionSync.SourceCard`), which renders
// the same `Projection` walk with the Navigator's cursor highlighted in it.

// ─── dual-host wire-parity pane (Phase 85 surfaced in-app) ────────────────────

let private parityPane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let input = parityInput model

  let verdict =
    match input with
    | None ->
      Html.div
        [ prop.className "fl-parity-verdict fl-parity-pending"
          prop.text
            "Load an example, generate a UI, or pick a corpus fixture – both hosts render it side by side below." ]
    | Some(wire, expected) ->
      match model.ParityTs, model.ParityFs with
      | Some ts, Some fs ->
        if
          ts.Ok
          && fs.Ok
          && ts.Canonical.IsSome
          && ts.Canonical = fs.Canonical
          && ts.Canonical = Some expected
        then
          // Two distinct green claims: a canonical input round-trips to its own
          // bytes; a §16 shorthand input is NORMALISED – both hosts accept it
          // and re-encode to the same verbose canonical form.
          if wire = expected then
            Html.div
              [ prop.className "fl-parity-verdict fl-parity-ok"
                prop.text "✓ Both hosts agree – byte-identical canonical re-encoding" ]
          else
            Html.div
              [ prop.className "fl-parity-verdict fl-parity-ok"
                prop.text "✓ Both hosts agree – §16 shorthand normalised to identical canonical bytes" ]
        elif not ts.Ok || not fs.Ok then
          Html.div
            [ prop.className "fl-parity-verdict fl-parity-bad"
              prop.text (sprintf "✗ Decode failed on %s" (if not ts.Ok then "the TypeScript host" else "the F# host")) ]
        elif ts.Canonical = fs.Canonical then
          Html.div
            [ prop.className "fl-parity-verdict fl-parity-bad"
              prop.text "✗ Hosts agree with each other but diverge from the expected canonical bytes" ]
        else
          Html.div
            [ prop.className "fl-parity-verdict fl-parity-bad"
              prop.text "✗ Hosts diverge – canonical re-encodings differ" ]
      | _ ->
        Html.div
          [ prop.className "fl-parity-verdict fl-parity-pending"
            prop.text "Rendering in both hosts…" ]

  // Input picker: the session's own tree, or a real wire-format-fixtures corpus
  // entry (canonical nodes + §16 lenient-accept shorthands).
  let picker =
    Html.div
      [ prop.className "fl-parity-picker"
        prop.children
          [ Html.label [ prop.className "fl-parity-picker-label"; prop.text "Input:" ]
            Html.select
              [ prop.className "fl-parity-select"
                prop.value (model.ParityFixture |> Option.map (fun f -> f.id) |> Option.defaultValue "")
                prop.onChange (fun (v: string) -> dispatch (SelectParityFixture v))
                prop.children
                  [ yield Html.option [ prop.value ""; prop.text "Current tree (session)" ]
                    for f in parityFixtures -> Html.option [ prop.key f.id; prop.value f.id; prop.text f.label ] ] ] ] ]

  let wireBlock (title: string) (bytes: string) : ReactElement =
    Html.div
      [ prop.className "fl-parity-wire"
        prop.children
          [ Html.h4 [ prop.className "fl-parity-wire-title"; prop.text title ]
            Html.pre [ prop.className "fl-code fl-parity-wire-bytes"; prop.text bytes ] ] ]

  let fixtureDetail =
    match model.ParityFixture with
    | None -> Html.none
    | Some f ->
      Html.div
        [ prop.className "fl-parity-fixture"
          prop.children
            [ Html.p
                [ prop.className "fl-parity-desc"
                  prop.text (sprintf "%s (corpus fixture %s)" f.description f.id) ]
              (if f.lenient then
                 // The §16 demo's before/after: the shorthand actually posted to
                 // both hosts, and the canonical form both must re-encode it to.
                 Html.div
                   [ prop.className "fl-parity-wire-pair"
                     prop.children
                       [ wireBlock "Shorthand input (posted to both hosts)" f.wire
                         wireBlock "Canonical form (both hosts re-encode to)" f.expected ] ]
               else
                 Html.none) ] ]

  let hostFrame (title: string) (frameId: string) (src: string) : ReactElement =
    Html.div
      [ prop.className "fl-parity-host"
        prop.children
          [ Html.h3 [ prop.className "fl-parity-host-title"; prop.text title ]
            Html.iframe
              [ prop.id frameId
                prop.className "fl-parity-frame"
                prop.src src
                prop.title title ] ] ]

  Html.div
    [ prop.className "fl-parity"
      prop.children
        [ Html.p
            [ prop.className "fl-parity-intro"
              prop.text
                "The same wire JSON, decoded and rendered by two independent conformant hosts – the F# (Fable) Fuaran.UI.Renderer and the @fuaran-ui TypeScript renderer. Each re-encodes what it decoded; byte-identical output proves the wire format is implementation-independent. The corpus inputs are real wire-format-fixtures conformance files, including §16 lenient shorthands both hosts must normalise identically." ]
          picker
          fixtureDetail
          verdict
          Html.button
            [ prop.className "fl-btn ghost fl-parity-recheck"
              prop.disabled input.IsNone
              prop.text "Re-check parity"
              prop.onClick (fun _ -> dispatch RunParity) ]
          Html.div
            [ prop.className "fl-parity-hosts"
              prop.children
                [ hostFrame "F# host – Fuaran.UI.Renderer (Fable)" fsFrameId "fable-host.html"
                  hostFrame "TypeScript host – @fuaran-ui/renderer" tsFrameId "ts-host.html" ] ] ] ]

// ─── view ────────────────────────────────────────────────────────────────────

let private topbar (model: Model) (dispatch: Msg -> unit) : ReactElement =
  // Identical to the showcase top line – same logo (word "fuaran"), same tagline,
  // same theme toggle (the .ds-* classes + their CSS are copied into app.css) –
  // so the two entries of the site read as one product.
  Html.header
    [ prop.className "ds-topbar"
      prop.children
        [ Html.div
            [ prop.className "ds-brand"
              prop.children
                [ Html.img
                    [ prop.className "ds-brand-mark ds-brand-mark-light"
                      prop.src "brand/fuaran-mark.svg"
                      prop.alt "Fuaran" ]
                  // The real Mist dark-mode mark; CSS display-toggles the pair
                  // off the shared dark selectors (retires the filter hack).
                  Html.img
                    [ prop.className "ds-brand-mark ds-brand-mark-dark"
                      prop.src "brand/fuaran-mark-mist.svg"
                      prop.alt ""
                      prop.ariaHidden true ]
                  Html.span [ prop.className "ds-brand-word"; prop.text "fuaran" ] ] ]
          Html.button
            [ prop.className "ds-theme-toggle"
              prop.title (
                if model.Dark then
                  "Switch to light theme"
                else
                  "Switch to dark theme"
              )
              prop.ariaLabel (
                if model.Dark then
                  "Switch to light theme"
                else
                  "Switch to dark theme"
              )
              prop.onClick (fun _ -> dispatch ToggleTheme)
              prop.text (if model.Dark then "☀" else "☾") ]
          // The tagline sits on its own line beneath the logo (wraps via
          // .ds-topbar flex-wrap) – mirrored from the docs-site masthead lockup;
          // a change to either side re-applies to the other.
          Html.p [ prop.className "ds-brand-tagline"; prop.text "The source for generative UI" ] ] ]

/// The BYOK connect row – provider + key + the in-tab-only badge. Lives beneath
/// the intro and above the workspace: pasting a key is a step you take before
/// building, not brand chrome, so it sits with the work rather than in the header.
let private connectRow (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let providerLabel = (Byok.descriptorFor model.ProviderId).Label

  Html.div
    [ prop.className "pg-connect"
      prop.children
        [ Html.span
            [ prop.className "pg-byok-badge"
              prop.title
                "Bring your own key. Your key is held in this tab's memory only and sent solely to your chosen provider – never persisted, never to any other origin. Expand \"Your key & what a run costs\" below for the full posture."
              prop.children
                [ Html.span [ prop.text "🔒" ]
                  Html.span [ prop.className "pg-byok-text"; prop.text "BYOK – key in-tab only" ] ] ]
          // ONE combined model picker (operator decision 2026-07-15): a single
          // curated model per provider – the one the evaluation measures as
          // the best default for wire emission (increasingly a high-capability
          // mid-tier model at a low reasoning setting, not the frontier
          // flagship) – so the only choice offered is WHOSE key you bring.
          // Selecting an entry selects its provider; the model follows
          // (SelectProvider sets Model = the provider's DefaultModel).
          Html.select
            [ prop.className "fl-provider"
              prop.value model.ProviderId
              prop.title
                "The model your key runs – one per provider, the one the evaluation measured best for emitting valid wire JSON."
              prop.onChange (fun (v: string) -> dispatch (SelectProvider v))
              prop.children
                [ for p in Byok.providers ->
                    let modelLabel =
                      p.Models |> List.tryHead |> Option.map _.Label |> Option.defaultValue p.Label

                    Html.option [ prop.value p.Id; prop.text (modelLabel + " · " + p.Label) ] ] ]
          // Masked, and opted out of form autofill / spellcheck: the value is a
          // credential, so it should not enter the browser's saved-form history
          // or be shipped to a spellcheck service. (A password manager may still
          // offer to store it — that is the user's own vault, and their call.)
          Html.input
            [ prop.className "fl-key"
              prop.type' "password"
              prop.autoComplete "off"
              prop.spellCheck false
              prop.placeholder (providerLabel + " key · in-tab only")
              prop.onChange (fun (v: string) -> dispatch (SetKey v)) ]
          // The recommended-settings explainer: WHY one model per provider, and
          // what each call already carries (measured posture + caching) so the
          // visitor knows the knobs are set, not unset. The numbers behind
          // every claim live on the published evaluation – link, don't quote.
          Html.p
            [ prop.className "pg-connect-note"
              prop.children
                [ Html.strong [ prop.text "Why one model per provider? " ]
                  Html.span
                    [ prop.text
                        "A Fuaran emission must be exactly-valid typed wire JSON – the decoder refuses anything malformed rather than guessing at it. For each provider we offer the single model the evaluation measures as the best default for that job – not necessarily the frontier flagship: high-capability mid-tier models at modest reasoning settings keep winning on correct wire per token. The choice is whose key you bring, not which tier." ] ] ]
          Html.p
            [ prop.className "pg-connect-note"
              prop.children
                [ Html.strong [ prop.text "Settings are pre-tuned. " ]
                  Html.span
                    [ prop.text
                        "Every call already carries the reasoning posture the evaluation measured as each model's best default for this task – low effort for Claude, GPT and Kimi (quality holds within a couple of points at a fraction of the deliberation cost and latency), the provider default for Gemini and Grok (reducing their thinking measurably hurts wire correctness). The ~15k-token system prompt is cached per provider – explicitly on Claude, automatically elsewhere – so steady-state turns bill a fraction of first-turn input. Nothing to configure; the receipts are on the " ]
                  Html.a
                    [ prop.href "https://fuaran-ui.io/evaluation"
                      prop.target "_blank"
                      prop.rel "noreferrer"
                      prop.text "evaluation" ]
                  Html.span [ prop.text " – measured, with provenance, per model." ] ] ] ] ]

// ─── trust + spend panel (Phase 115) ─────────────────────────────────────────
//
// The key-safety posture (memory-only key, single provider egress, CSP lock) is
// genuine but was invisible; and every prompt runs a multi-call loop on the
// visitor's own key. This panel makes both visible BEFORE the first prompt:
// where the key can and cannot go, and what a run can cost – with the hard
// budget backstop spelled out and the full threat model one click away.

[<Literal>]
let private SecurityDocUrl =
  "https://github.com/fuaran-ui/fuaran-live/blob/main/SECURITY.md"

let private trustPanel (model: Model) : ReactElement =
  let desc = Byok.descriptorFor model.ProviderId
  let budget = Agent.defaultBudget

  let li (text: string) = Html.li [ prop.text text ]

  let section (title: string) (items: string list) : ReactElement list =
    [ Html.h3 [ prop.text title ]
      Html.ul [ prop.children [ for text in items -> li text ] ] ]

  Html.details
    [ prop.className "fl-trust"
      prop.children
        [ Html.summary
            [ prop.className "fl-trust-summary"
              prop.text (
                sprintf
                  "🔒 Your key stays in this tab – memory only, sent solely to %s. Every run shows a live token/cost tally with hard caps."
                  desc.Label
              ) ]
          Html.div
            [ prop.className "fl-trust-body"
              prop.children
                [ yield!
                    section
                      "Where your key can go"
                      [ "Held in this tab's memory only – never written to localStorage, sessionStorage, IndexedDB, a cookie, or any other storage. Reloading or closing the tab forgets it."
                        sprintf
                          "Sent only as the auth header on the direct call to %s at %s – never in a URL, a request body, or a log."
                          desc.Label
                          desc.Origin
                        "The page's Content-Security-Policy allows network connections to the supported provider origins only – even a compromised dependency could not send your key anywhere else."
                        "No server, no account, no analytics: the app is static files, and your prompts and responses travel directly between your browser and the provider." ]
                  yield!
                    section
                      "What a run costs"
                      [ sprintf
                          "Each prompt runs a multi-call emit → observe → repair loop on your key – typically a handful of model calls, each capped at %s output tokens."
                          (fmtTokens AgentMaxTokensPerCall)
                        "The status bar shows a live call / token / approximate-cost tally while it runs; Stop halts the loop immediately, and a stopped run is resumable."
                        sprintf
                          "Hard backstop: the loop halts itself at %d calls, %s tokens, or %d minutes – whichever comes first."
                          budget.MaxIterations
                          (fmtTokens budget.MaxTokens)
                          (budget.MaxWallClockMs / 60_000) ]
                  Html.p
                    [ prop.className "fl-trust-note"
                      prop.text
                        "Cost figures are indicative, computed from published per-token prices for the default models – your provider's own billing is authoritative." ]
                  Html.a
                    [ prop.className "fl-trust-link"
                      prop.href SecurityDocUrl
                      prop.target "_blank"
                      prop.rel "noreferrer"
                      prop.text "Read the full threat model (SECURITY.md)" ] ] ] ] ]

/// The audience view (Phase 295) – a window booted with `?live=audience`. It
/// only renders the preview, live-driven from the presenting window over the
/// same-origin channel; there is no authoring chrome and no key input here.
let private audienceView (model: Model) : ReactElement =
  Html.div
    [ prop.className (
        if model.Dark then
          "fl-shell fl-dark fl-audience"
        else
          "fl-shell fl-audience"
      )
      prop.children
        [ Render.themeStyleElement (Brand.theme model.Dark) |> Rendered.toReact
          Html.div
            [ prop.className "fl-audience-banner"
              prop.text
                "🔴 Live audience – this screen is being driven from another window. No server: the UI arrives as data and re-renders live." ]
          paneCard "Live preview" (previewPane None model) ] ]

/// A collapsible "tool" panel – progressive disclosure for the secondary
/// features so the core prompt→preview workspace stays front-and-centre. The
/// body is built and mounted only while the panel is open (Phase 2047), so a
/// collapsed tool costs nothing on a keystroke — see `Disclosure.fs`.
let private toolDetails
  (model: Model)
  (dispatch: Msg -> unit)
  (title: string)
  (byDefault: bool)
  (body: unit -> ReactElement)
  : ReactElement =
  Disclosure.ToolDetails
    {| title = title
       isOpen = Disclosure.isOpen title byDefault model.Tools
       body = body
       onToggle = fun now -> dispatch (ToolToggled(Disclosure.Msg.Toggled(title, byDefault, now))) |}

// ─── the left-column workspace tabs (2026-07-30 recomposition) ────────────────

/// The Conversation | Editor tab strip. The Conversation tab carries an
/// activity dot when transcript entries arrived while the Editor was showing —
/// a run streams (and can ASK a typed question) regardless of which tab is up.
let private workspaceTabs (model: Model) (dispatch: Msg -> unit) : ReactElement =
  let tab (t: WorkspaceTab) (label: string) (dot: bool) : ReactElement =
    Html.button
      [ prop.className (
          if model.WorkspaceTab = t then
            "pg-ws-tab pg-ws-tab-active"
          else
            "pg-ws-tab"
        )
        prop.role "tab"
        prop.ariaSelected (model.WorkspaceTab = t)
        prop.onClick (fun _ -> dispatch (SelectWorkspaceTab t))
        prop.children
          [ Html.span [ prop.text label ]
            (if dot then
               Html.span [ prop.className "pg-ws-dot"; prop.title "New activity in the conversation" ]
             else
               Html.none) ] ]

  Html.div
    [ prop.className "pg-ws-tabs"
      prop.role "tablist"
      prop.ariaLabel "Workspace surface"
      prop.children
        [ tab WorkspaceTab.Conversation "Conversation" model.ConvUnseen
          tab WorkspaceTab.Editor "Editor" false ] ]

/// The Editor surface: the Navigator's walk + property/structural editing with
/// the refine loop beneath it (Phase 715). The source projections that used to
/// sit beside the walk now live in the right column's Source card, cursor-synced
/// across the columns by subscription. `#navigator` (the showcase's cross-door
/// deep link) selects this tab at boot — the id keeps the anchor resolvable.
let private editorPane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  Html.div
    [ prop.id "navigator"
      prop.children
        [ Html.div
            [ prop.className "fl-nav-loop"
              prop.children
                [ Navigator.view model.Nav model.Site model.SiteUi model.Session
                  |> drawNode (Nav >> dispatch)
                  Refine.view model.Refine model.Session model.RefineBaseline model.AgentRunning model.KeyPresent
                  |> drawNode (RefinePane >> dispatch) ] ]
          // Phase 718 — the other half of the cross-link. The showcase's
          // Navigator page is the same walk on a canned tree with no key,
          // which is the better first look.
          Html.p
            [ prop.className "pg-tool-crosslink"
              prop.children
                [ Html.a
                    [ prop.href (showcaseHref + "#/demo/navigator")
                      prop.text "See the Navigator explained step by step, on a canned tree (no key needed) →" ] ] ] ] ]

/// The right column's Source card: wire JSON + the nine language projections,
/// one tab at a time, cursor-synced to the Editor's walk. Supersedes the
/// Inspector and Output disclosures.
let private sourcePane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  ProjectionSync.view
    (Session.canonicalWire model.Session)
    model.OutputTab
    (Navigator.cursorPath model.Nav model.Session)
  |> drawNode (SourceCard >> dispatch)

/// The Console pane: the shipped in-page introspection surface, driven from the
/// page instead of from a DevTools global. It sits with the other developer
/// affordances under "More tools" rather than in the workspace columns — the
/// left column's tabs are the two AUTHOR surfaces (Conversation | Editor) and
/// the right column's Source card tabs are host LANGUAGES, so a console is a
/// member of neither set. See `Console.fs` for why it does not register
/// `window.__fuaran`.
let private consolePane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  Console.view model.Console |> drawNode (ConsolePane >> dispatch)

/// The contribution pane: the honest copy, then the consent tick and the send.
/// Rendered only when a sink is configured — see `contributeSection` below.
let private contributePane (model: Model) (dispatch: Msg -> unit) : ReactElement =
  Contribute.view model.Contribute (Option.isSome model.Session.Tree)
  |> drawNode (ContributePane >> dispatch)

/// The "More tools" entry for the contribution pane — or nothing at all.
///
/// `Contribute.configured` is false in the public build, and then this renders
/// `Html.none`: the shipped artefact carries no contribution affordance, not a
/// disabled one. A control that is present-but-disabled invites the question of
/// what disables it; an absent one answers it.
let private contributeSection (model: Model) (dispatch: Msg -> unit) : ReactElement =
  if Contribute.configured then
    toolDetails model dispatch "Contribute this session (anonymous)" false (fun () -> contributePane model dispatch)
  else
    Html.none

let private view (model: Model) (dispatch: Msg -> unit) : ReactElement =
  if model.IsAudience then
    audienceView model
  else
    let noTree = Option.isNone model.Session.Tree

    Html.div
      [ prop.className (
          if model.Dark then
            "fl-shell fl-dark pg-shell"
          else
            "fl-shell pg-shell"
        )
        prop.children
          [ Render.themeStyleElement (Brand.theme model.Dark) |> Rendered.toReact
            topbar model dispatch
            Html.div [ prop.className "pg-hero"; prop.children [ drawNode ignore heroIntro ] ]
            connectRow model dispatch
            trustPanel model
            // Cross-device live-drive (Phase 295 Stage 2) – lifted to the top so a
            // joiner arriving fresh (or via a ?live=pair link) finds it at once.
            Html.div [ prop.className "pg-pairing"; prop.children [ pairPanel model dispatch ] ]
            // Primary workspace (2026-07-30 recomposition) – the two author
            // surfaces tabbed on the left (Conversation | Editor), the two
            // artefact views stacked on the right (rendered preview + the
            // tabbed Source card); every secondary feature is
            // progressive-disclosure below.
            Html.div
              [ prop.className "pg-workspace"
                prop.children
                  [ Html.div
                      [ prop.className "pg-col"
                        prop.children
                          [ workspaceTabs model dispatch
                            (match model.WorkspaceTab with
                             | WorkspaceTab.Conversation -> paneCard "Conversation" (conversationPane model dispatch)
                             | WorkspaceTab.Editor ->
                               paneCard "Editor – walk and edit the tree" (editorPane model dispatch)) ] ]
                    Html.div
                      [ prop.className "pg-col"
                        prop.children
                          [ paneCard "Live preview" (previewPane (Some dispatch) model)
                            paneCard "Source – the tree as text" (sourcePane model dispatch) ] ] ] ]
            // Secondary tools – collapsed by default; Examples opens on first run.
            Html.section
              [ prop.className "pg-tools"
                prop.children
                  [ Html.h2 [ prop.className "pg-tools-title"; prop.text "More tools" ]
                    toolDetails model dispatch "Examples & pattern bank" noTree (fun () -> galleryPane model dispatch)
                    toolDetails model dispatch "Console: query and poke the live tree" false (fun () ->
                      consolePane model dispatch)
                    toolDetails model dispatch "Compare: Fuaran vs conventional JS" false (fun () ->
                      comparePane model dispatch)
                    toolDetails
                      model
                      dispatch
                      "Host fidelity: this tree per declared render tier and speech class"
                      false
                      (fun () -> HostPreview.HostPreviewPane model.Session.Tree)
                    (if dualHostEnabled then
                       toolDetails model dispatch "Dual-host wire parity" false (fun () -> parityPane model dispatch)
                     else
                       Html.none)
                    contributeSection model dispatch ] ]
            (match model.Error with
             | Some e -> Html.div [ prop.className "fl-error"; prop.text (e.Source + " error: " + e.Message) ]
             | None -> Html.none) ] ]

// ─── headless test probes (vitest) ───────────────────────────────────────────

let probeEmptyModel () : Model =
  { Session = Session.empty
    Prompt = ""
    VoiceSupported = false
    Listening = false
    VoiceBase = ""
    IsAudience = false
    Presenting = false
    ProviderId = Byok.defaultProviderId
    KeyPresent = false
    AgentRunning = false
    Error = None
    Model = (Byok.descriptorFor Byok.defaultProviderId).DefaultModel
    Dark = false
    Comparing = false
    Compare = None
    AgentTimeline = []
    Panels = Panels.empty
    AgentMessages = []
    RunTokensIn = 0
    RunTokensOut = 0
    RunIteration = 0
    SessionTokens = 0
    SessionCostUsd = 0.0
    SessionCostKnown = true
    Elapsed = 0
    RunEpoch = 0
    OutputTab = Projection.Target.Json
    Nav = Navigator.init
    ParityTs = None
    ParityFs = None
    ParityFixture = None
    Pair = pairEmpty
    Asks = Map.empty
    RefineBaseline = None
    Refine = Refine.init
    WorkspaceTab = WorkspaceTab.Conversation
    ConvUnseen = false
    Site = None
    SiteUi = SiteView.init
    Run = None
    Console = Console.empty
    Contribute = Contribute.empty
    PatternBank = PatternBank.init
    Tools = Disclosure.init }

let probeWithPresenting (presenting: bool) (model: Model) : Model = { model with Presenting = presenting }

let probeStepLoadTree (treeWire: string) (model: Model) : Model =
  match Fuaran.UI.Ops.JsonDecode.decodeNode treeWire with
  | Ok node -> update (Msg.LoadTree(Fuaran.UI.Ops.Types.WireTree.reify node)) model |> fst
  | Error e -> failwith e.Message

let probeStepToggleRun (model: Model) : Model = update Msg.ToggleRun model |> fst

let probeStepRunInteract (nodeId: string) (model: Model) : Model =
  update (Msg.RunInteract nodeId) model |> fst

let probeStepAgentSession (treeWire: string) (model: Model) : Model =
  match Session.ingest model.Session treeWire with
  | Session.Ingested(_, next) -> update (Msg.AgentSession next) model |> fst
  | Session.IngestFailed e -> failwith e.Message

let probeStepNavigatorEdit (opJson: string) (model: Model) : Model =
  match Fuaran.UI.Ops.JsonDecode.decodeOp opJson with
  | Error e -> failwith e.Message
  | Ok op ->
    match PropertyEditor.commitOp model.Session op with
    | PropertyEditor.Committed next -> update (Msg.NavigatorEdit next) model |> fst
    | PropertyEditor.Rejected msg -> failwith msg

let probeStepConsoleRun (line: string) (model: Model) : {| Model: Model; CmdCount: int |} =
  let nextModel, cmd =
    update
      (Msg.ConsolePane Console.Msg.Run)
      { model with
          Console = { model.Console with Input = line } }

  {| Model = nextModel
     CmdCount = List.length cmd |}

let probeStepLiveReceive (treeWire: string) (model: Model) : {| Model: Model; CmdCount: int |} =
  let nextModel, cmd =
    update (Msg.LiveReceive(LiveDriveMessage.FullTree treeWire)) model

  {| Model = nextModel
     CmdCount = List.length cmd |}

let probeStepSiteLoad (bundleJson: string) (model: Model) : Model =
  update (Msg.SiteAction(SiteView.Action.Load bundleJson)) model |> fst

let probeStepClear (model: Model) : Model =
  update Msg.ClearConversation model |> fst

let probeStepBeginRun
  (model: Model)
  : {| Model: Model
       Epoch: int
       CmdCount: int |}
  =
  let nextModel, cmd = update Msg.DemoSend model

  {| Model = nextModel
     Epoch = nextModel.RunEpoch
     CmdCount = List.length cmd |}

let probeStepAgentDone (errorMessage: string) (model: Model) : Model =
  let err =
    if errorMessage = "" then
      None
    else
      Some
        { Kind = ProviderErrorKind.Network
          Message = errorMessage
          Status = None }

  let res: Agent.AgentRunResult =
    { HaltReason =
        if err.IsSome then
          Agent.HaltReason.ProviderError
        else
          Agent.HaltReason.Completed
      Iterations = 1
      TotalTokens = 0
      RuntimeErrors = []
      ProviderError = err
      FinalMessages = model.AgentMessages }

  update (Msg.AgentDone res) model |> fst

let probeStepTick (epoch: int) (model: Model) : {| Model: Model; Reissued: bool |} =
  let nextModel, cmd = update (Msg.Tick epoch) model

  {| Model = nextModel
     Reissued = not (List.isEmpty cmd) |}

let probeStepSetKey (key: string) (model: Model) : {| Model: Model; HasCmd: bool |} =
  let nextModel, cmd = update (Msg.SetKey key) model

  {| Model = nextModel
     HasCmd = not (List.isEmpty cmd) |}

let probeStepShare (model: Model) : {| Model: Model; HasCmd: bool |} =
  let nextModel, cmd = update Msg.Share model

  {| Model = nextModel
     HasCmd = not (List.isEmpty cmd) |}

let probeStepStopAgent (model: Model) : {| Model: Model; HasCmd: bool |} =
  let nextModel, cmd = update Msg.StopAgent model

  {| Model = nextModel
     HasCmd = not (List.isEmpty cmd) |}

let probeKeyStoreHas (providerId: string) : bool = (keyStoreFor providerId).Has()
let probeAgentAbort () : bool = agentAbort.Value

let probeWithRefineBaseline (prompt: string) (model: Model) : Model =
  { model with
      RefineBaseline = Refine.baselineOf model.Session prompt }

let probeWithParityFixture (model: Model) : Model =
  { model with
      ParityFixture = Array.tryHead parityFixtures }

let probeSummary
  (model: Model)
  : {| HasTree: bool
       TreeJson: string
       RunActive: bool
       RunStateCount: int
       Elapsed: int
       RunEpoch: int
       AgentRunning: bool
       KeyPresent: bool
       HasRefineBaseline: bool
       HasSite: bool
       HasParityFixture: bool |}
  =
  {| HasTree = model.Session.Tree.IsSome
     TreeJson = Session.canonicalWire model.Session |> Option.defaultValue ""
     RunActive = model.Run.IsSome
     RunStateCount =
      model.Run
      |> Option.map (fun r -> r.Program.Store.State |> Map.count)
      |> Option.defaultValue 0
     Elapsed = model.Elapsed
     RunEpoch = model.RunEpoch
     AgentRunning = model.AgentRunning
     KeyPresent = model.KeyPresent
     HasRefineBaseline = model.RefineBaseline.IsSome
     HasSite = model.Site.IsSome
     HasParityFixture = model.ParityFixture.IsSome |}

// ─── boot ──────────────────────────────────────────────────────────────────

[<Emit("(typeof document !== 'undefined' && document.getElementById($0) !== null)")>]
let private hasMountRoot (_id: string) : bool = jsNative

// The proactive unload scrub promised by SECURITY.md's key-handling guarantees:
// every provider's key store drops its reference on `pagehide`, so a page put
// into the back/forward cache (where the heap survives and `unload` never fires)
// is restored holding no key. The heap-death guarantee stands on its own; this
// narrows the window.
Byok.scrubOnUnload (fun () -> keyStores |> Map.iter (fun _ store -> store.Clear()))

/// The navigator's two after-paint effects. The Source card keeps its
/// highlight in view after any frame that moved it (a new cursor path, a new
/// open tab or a new tree). The Editor re-applies the preview outline after
/// every frame it is shown in, because the preview re-creates its elements on
/// a tree change and an outline is a class on one of them.
let private updateRevealing (msg: Msg) (model: Model) : Model * Cmd<Msg> =
  let next, cmd = update msg model

  let moved =
    Navigator.cursorPath next.Nav next.Session
    <> Navigator.cursorPath model.Nav model.Session
    || next.OutputTab <> model.OutputTab
    || not (LanguagePrimitives.PhysicalEquality next.Session.Tree model.Session.Tree)

  let reveal =
    if moved then
      [ afterPaint ProjectionSync.revealHighlight ]
    else
      []

  let outline =
    if next.WorkspaceTab = WorkspaceTab.Editor then
      [ afterPaint (fun () -> Navigator.highlightFocus next.Nav next.Session) ]
    else
      []

  match reveal @ outline with
  | [] -> next, cmd
  | effects -> next, Cmd.batch (cmd :: effects)

if hasMountRoot "fuaran-live-fs-root" then
  Program.mkProgram init updateRevealing view
  |> Program.withReactSynchronous "fuaran-live-fs-root"
  |> Program.run
