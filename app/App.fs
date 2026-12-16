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
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.Renderer.Feliz
open Fuaran.UI.OpStream.Abstractions
open Fuaran.Live.Ports

module UiNode = Fuaran.UI.Node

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

// ─── Model + Msg ─────────────────────────────────────────────────────────────

type ChatError = { Source: string; Message: string }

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
    /// Client-only voice input (Phase 401): the `Voice` child component.
    Voice: Voice.Model
    /// Serverless live-drive to another window (Phase 295): the `Live` child
    /// component.
    Live: Live.Model
    ProviderId: string
    KeyPresent: bool
    AgentRunning: bool
    Error: ChatError option
    Model: string
    Dark: bool
    /// The Fuaran-vs-conventional comparison: the `Compare` child component.
    Compare: Compare.Model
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
    /// The run counters and the elapsed clock (Phase 2078): the `RunStats`
    /// child component.
    Stats: RunStats.Model
    /// The selected tab of the source-projection Output box (Phase 329).
    OutputTab: Projection.Target
    /// The Navigator tab's own state: its cursor and the state keyed to the
    /// focused node (Phase 3185). The Source card highlights its id-path.
    Nav: Navigator.Model
    /// Dual-host wire parity (Phase 85 surfaced in-app): the `Parity` child.
    Parity: HostPreview.Parity.Model
    /// The host-fidelity preview's chosen tier: the `HostPreview` child.
    HostView: HostPreview.Model
    /// Each live panel's last replay check, by panel id (Phase 2078: was the
    /// panel row's own React state).
    PanelChecks: Map<string, Panels.VerifyReport>
    /// Cross-device WebRTC pairing (Phase 295 Stage 2): the `Pair` child
    /// component.
    Pair: Pair.Model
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
  // The comparison's own messages.
  | ComparePane of Compare.Msg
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
  // The run counters' own messages (Phase 2078).
  | Stats of RunStats.Msg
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
  // Client-only voice input (Phase 401): the voice child's own messages.
  | VoicePane of Voice.Msg
  // The page's error line set, or cleared, on a child's behalf.
  | ReportError of ChatError option
  // Serverless live-drive (Phase 295).
  // Live-drive to another window: the live child's own messages.
  | LivePane of Live.Msg
  /// A live-drive message received from either transport, for the page to apply.
  | LiveReceive of LiveDriveMessage
  // Cross-device WebRTC pairing (Phase 295 Stage 2): the pair child's own messages.
  | PairPane of Pair.Msg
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
  // The dual-host parity pane's and the host-fidelity preview's own messages.
  | ParityPane of HostPreview.Parity.Msg
  | HostViewPane of HostPreview.Msg
  // A live panel's replay check was asked for (Phase 2078).
  | VerifyPanel of panelId: string
  // A write landed in a live panel's scope: redraw, nothing to fold.
  | PanelWritten of panelId: string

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
// over the drawn session tree, the scope the Navigator highlights in) + the polled abort flag the Stop button sets. The
// loop depends only on the `DomReader` interface + the flag getter, so the same
// loop runs headlessly in tests against `Agent.nullDomReader` + a never-abort flag.
let private domReader = Agent.createBrowserDomReader Navigator.previewScope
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

/// Where the PAGE's own trees may link (Phase 2078): the docs site, this
/// repository's SECURITY.md on its forge, and the
/// gallery's origin when the build names one, for hyperlinks only — exactly the
/// allowance the gallery's shell makes for the docs site and the playground.
/// Every other destination stays refused. A model's tree never reads this:
/// the preview, Run mode, a panel, an ask and the audience window render under
/// the renderer's own default-deny, so an emitted link to these hosts is
/// refused exactly as before.
let private pageEgress: Sanitize.EgressPolicy =
  let link host policy =
    Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost host) [ Sanitize.EgressClass.Hyperlink ] policy

  // The trust panel's threat model is the repository's SECURITY.md.
  let docs = Sanitize.denyNonLocalEgress |> link "fuaran-ui.io" |> link "github.com"

  match absoluteHost showcaseHref with
  | Some host -> link host docs
  | None -> docs

/// Draw one of the page's own views inside this Feliz shell, its messages going
/// to `dispatch`, under the page's link policy. Never a model's tree.
let private drawNode (dispatch: 'Msg -> unit) (node: Node<'Msg>) : ReactElement =
  ModelTree.draw pageEgress dispatch node |> Rendered.toReact

/// Run a navigator DOM effect after React's synchronous commit (a macrotask,
/// for the reason `mathEnhanceCmd` gives below), so it sees the frame it
/// follows.
let private afterPaint (effect: unit -> unit) : Cmd<'Msg> =
  Cmd.ofEffect (fun _ -> window.setTimeout (effect, 0) |> ignore)

// ─── the child-component host seam (Phase 2078) ──────────────────────────────
//
// The playground's features are `Fuaran.MVU` components: each child module has
// its own model, messages, a pure `update` returning steps, a `handle` that
// interprets its effects, and resources for its long-lived subscriptions. This
// Elmish shell hosts them the way the MVU runtime does, so the shell that
// replaces it takes each child unchanged: a child's message is wrapped, its
// effect is either an up-call the page binds to a page message (`Then`) or the
// child's own interpreted effect (`Do`), a follow-up is processed in the same
// update, and its resources run while its model lists them.

/// Every effect performed here is handed the same placement: this shell keeps
/// no step log, so nothing keys on it.
let private placement: Placement = { Sequence = 0L; Position = 0 }

/// Perform one interpreted effect as a command.
let private perform (handled: Handled<Msg>) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    match handled.Perform placement with
    | Reply run -> run (fun _ msg -> dispatch msg)
    | Signal run -> run ())

/// A child's steps in the page's terms: `up` binds the child's up-calls to page
/// messages, and every other effect is the child's own, interpreted by `handle`.
let private lift
  (wrap: 'cmsg -> Msg)
  (handle: 'ceffect -> Handled<'cmsg>)
  (up: 'ceffect -> Msg option)
  (steps: Step<'cmsg, 'ceffect> list)
  : Step<Msg, Handled<Msg>> list =
  steps
  |> List.map (
    Step.bind wrap (fun effect ->
      match up effect with
      | Some msg -> Then msg
      | None -> Do(Handled.mapMsg wrap (handle effect)))
  )

/// A child that binds no up-call.
let private noUp (_: 'ceffect) : Msg option = None

/// One child's resources in the page's terms, each keyed under the child's own
/// key and started on demand.
let private childResources
  (key: string)
  (wrap: 'cmsg -> Msg)
  (start: 'resource -> Started<'cmsg>)
  (resources: Map<ResourceKey, 'resource>)
  : (ResourceKey * (unit -> Started<Msg>)) list =
  resources
  |> Map.toList
  |> List.map (fun (k, r) -> ResourceKey.prefix key k, (fun () -> Started.mapMsg wrap (start r)))

/// Every resource the children list now.
let private resourcesOf (model: Model) : Map<ResourceKey, unit -> Started<Msg>> =
  [ yield! childResources "voice" VoicePane Voice.startResource (Voice.resources model.Voice)
    yield! childResources "live" LivePane Live.startResource (Live.resources model.Live)
    yield! childResources "pair" PairPane Pair.startResource (Pair.resources model.Pair)
    yield!
      childResources "parity" ParityPane HostPreview.Parity.startResource (HostPreview.Parity.resources model.Parity)
    // Each live panel's scope: a write there redraws the page, so the panel
    // shows it (Phase 2078: was the panel row's own subscription).
    for panelId in model.Panels.Order ->
      ResourceKey.named "panel" panelId,
      fun () ->
        { Invocation =
            { Kind = "panel/watch"
              Args = None
              Destination = Local }
          Start =
            fun emit ->
              let stop =
                (StateStore.forScope (Panels.scopeId panelId))
                  .Subscribe(fun () -> emit "written" (PanelWritten panelId))

              { new System.IDisposable with
                  member _.Dispose() = stop () } } ]
  |> Map.ofList

/// Push a present→audience delta over every open live-drive channel – the
/// same-machine audience window's and the paired device's – by asking each
/// child to send it (a no-op for a child whose channel is closed). One command,
/// and none when there is nothing to send.
let private presentDeltaCmd (msgs: LiveDriveMessage list) : Cmd<Msg> =
  if List.isEmpty msgs then
    Cmd.none
  else
    Cmd.ofEffect (fun dispatch ->
      [ Handled.mapMsg LivePane (Live.handle (Live.Effect.Send msgs))
        Handled.mapMsg PairPane (Pair.handle (Pair.Effect.Send msgs)) ]
      |> List.iter (fun handled ->
        match handled.Perform placement with
        | Reply run -> run (fun _ msg -> dispatch msg)
        | Signal run -> run ()))

/// The resources running now, and what stops each: effect state, held here
/// because a running subscription is something the page must be able to stop.
let private runningResources: Map<ResourceKey, System.IDisposable> ref =
  ref Map.empty

/// Bring the running resources in line with what the children list: stop each
/// one no longer listed, start each one newly listed.
let private reconcileCmd (wanted: Map<ResourceKey, unit -> Started<Msg>>) : Cmd<Msg> =
  Cmd.ofEffect (fun dispatch ->
    let running = runningResources.Value

    for KeyValue(key, stop) in running do
      if not (wanted.ContainsKey key) then
        stop.Dispose()

    let kept = running |> Map.filter (fun key _ -> wanted.ContainsKey key)

    runningResources.Value <-
      wanted
      |> Map.fold
        (fun acc key start ->
          if Map.containsKey key acc then
            acc
          else
            Map.add key ((start ()).Start(fun _ msg -> dispatch msg)) acc)
        kept)

/// The keys of the resources a model lists.
let private resourceKeys (model: Model) : Set<ResourceKey> =
  resourcesOf model |> Map.keys |> Set.ofSeq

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

/// This tab's current URL fragment, used only to decide whether a deep link
/// asked for a particular surface. Read once at boot; no listener — arriving at
/// `#navigator` is a page load, not an in-app navigation.
[<Emit("(window.location.hash || '')")>]
let private locationHash () : string = jsNative

/// The current tree as a live-drive first sync, or nothing when there is none.
let private fullTree (session: Session.SessionState) : LiveDriveMessage list =
  match session.Tree with
  | Some _ -> [ LiveDriveMessage.FullTree(Session.treeJson session) ]
  | None -> []

let private withSession (broadcast: bool) (nextSession: Session.SessionState) (model: Model) : Model * Cmd<Msg> =
  let delta =
    if broadcast && (model.Live.Presenting || Pair.connected model.Pair) then
      Live.liveDriveDelta model.Session nextSession
    else
      []

  { model with
      Session = nextSession
      Run = None },
  Cmd.batch [ mathEnhanceCmd; presentDeltaCmd delta ]

let private initial () : Model * Cmd<Msg> =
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
    Voice = Voice.init (Voice.isSupported ())
    Live = Live.init (Live.isAudience ())
    ProviderId = Byok.defaultProviderId
    KeyPresent = false
    AgentRunning = false
    Error = permalinkError
    Model = (Byok.descriptorFor Byok.defaultProviderId).DefaultModel
    Dark = Brand.initialDark ()
    Compare = Compare.Idle
    AgentTimeline = []
    Panels = Panels.empty
    AgentMessages = []
    Stats = RunStats.init
    OutputTab = Projection.Target.Json
    Nav = Navigator.init
    Parity = HostPreview.Parity.init
    HostView = HostPreview.init
    PanelChecks = Map.empty
    // A device that followed a `?live=pair` link lands straight in the joiner
    // panel — and one that followed a full join link starts answering at once.
    Pair = Pair.init (WebRtc.isPairJoinRequested ()) joinOffer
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
  // permalink restored a tree carrying an equation. (An audience window's
  // subscription and a join link's answerer are resources `init` starts.)
  Cmd.batch
    [ copyEnhanceCmd
      mathEnhanceCmd
      Cmd.ofEffect (fun _ ->
        let dark = Brand.initialDark ()
        ThemeMount.applyTheme dark (Brand.theme dark)) ]

/// The first model, with the resources it already lists running (an audience
/// window's subscription, a join link's answerer).
let private init () : Model * Cmd<Msg> =
  let model, cmd = initial ()
  model, Cmd.batch [ reconcileCmd (resourcesOf model); cmd ]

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
      ThemeMount.applyTheme dark (Brand.theme dark))
  | VoicePane msg ->
    let voice, steps = Voice.update msg model.Voice

    follow
      { model with Voice = voice }
      (lift
        VoicePane
        Voice.handle
        (function
        | Voice.Effect.Prompt prompt -> Some(SetPrompt prompt)
        | Voice.Effect.Error error ->
          Some(ReportError(error |> Option.map (fun message -> { Source = "voice"; Message = message }))))
        steps)
  | ReportError error -> { model with Error = error }, Cmd.none
  | LivePane msg ->
    let live, steps = Live.update msg model.Live

    follow
      { model with Live = live }
      (lift
        LivePane
        Live.handle
        (function
        | Live.Effect.Received m -> Some(LiveReceive m)
        | Live.Effect.Sync -> Some(LivePane(Live.Msg.Send(fullTree model.Session)))
        | _ -> None)
        steps)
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
  | PairPane msg ->
    let pair, steps = Pair.update msg model.Pair

    follow
      { model with Pair = pair }
      (lift
        PairPane
        Pair.handle
        (function
        | Pair.Effect.Received m -> Some(LiveReceive m)
        | Pair.Effect.Sync -> Some(PairPane(Pair.Msg.Send(fullTree model.Session)))
        | _ -> None)
        steps)
  | LoadTree tree ->
    // Loading an example re-points the parity pane at the session tree (a
    // previously picked corpus fixture would otherwise keep overriding it).
    let nextSession = Session.rebase tree model.Session
    let nextModel, sessionCmd = withSession true nextSession { model with Error = None }

    let nextModel, parityCmd =
      update (ParityPane HostPreview.Parity.Msg.Reset) nextModel

    nextModel, Cmd.batch [ parityCmd; sessionCmd ]
  | Share ->
    match model.Session.Tree with
    | Some tree ->
      model,
      Cmd.ofEffect (fun _ ->
        effects.WriteToClipboard(Permalink.shareUrl tree)
        Permalink.writeToHash tree)
    | None -> model, Cmd.none
  | ComparePane msg ->
    let compare, steps = Compare.update msg model.Compare

    // A comparison needs a prompt and a key; asked without both, it stays put.
    follow
      { model with
          Compare = compare
          Error =
            match msg with
            | Compare.Msg.Start _ -> None
            | _ -> model.Error }
      (lift
        ComparePane
        Compare.handle
        (function
        | Compare.Effect.Requested when model.Prompt.Trim() <> "" && model.KeyPresent ->
          Some(ComparePane(Compare.Msg.Start(providerFor model.ProviderId, model.Model, model.Prompt)))
        | _ -> None)
        steps)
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
          Stats = RunStats.update false RunStats.Msg.Clear model.Stats |> fst
          Error = None
          ConvUnseen = false
          Compare = Compare.Idle
          RefineBaseline = None
          Site = None
          Parity = HostPreview.Parity.init
          PanelChecks = Map.empty }

    // A cleared conversation holds no asks, so nothing listens to their stores;
    // their clocks stop on the epoch the clear moved.
    let next, cmd = withSession true Session.empty cleared
    next, Cmd.batch [ cmd; Cmd.ofEffect (fun _ -> askUnwatchAll ()) ]
  | AgentEmit e ->
    // Append the entry to the streamed transcript; a model call's usage feeds
    // the run counters, priced at the model in effect for that call, so a
    // provider switch between runs never re-prices earlier spend.
    let model =
      match e with
      | Agent.TimelineEntry.ModelCall(_, iteration, usage) ->
        let tIn, tOut =
          match usage with
          | Some u -> u.InputTokens, u.OutputTokens
          | None -> 0, 0

        { model with
            Stats =
              RunStats.update model.AgentRunning (RunStats.Msg.Called(iteration, tIn, tOut, model.Model)) model.Stats
              |> fst }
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
       Cmd.batch [ askOpenCmd record; askEffectsCmd (Ask.start model.Stats.RunEpoch record) ]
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
    let asks, effects = Ask.update model.Stats.RunEpoch msg model.Asks
    { model with Asks = asks }, askEffectsCmd effects
  | Stats msg ->
    let stats, steps = RunStats.update model.AgentRunning msg model.Stats

    follow
      { model with Stats = stats }
      (lift
        Stats
        RunStats.handle
        (function
        | RunStats.Effect.Stop -> Some StopAgent
        | _ -> None)
        steps)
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
  | ParityPane msg ->
    let parity, steps =
      HostPreview.Parity.update (Session.canonicalWire model.Session) msg model.Parity

    follow { model with Parity = parity } (lift ParityPane HostPreview.Parity.handle noUp steps)
  | HostViewPane msg ->
    let hostView, steps = HostPreview.update msg model.HostView
    follow { model with HostView = hostView } (lift HostViewPane HostPreview.handle noUp steps)
  | VerifyPanel panelId ->
    match Map.tryFind panelId model.Panels.Panels with
    | Some panel ->
      { model with
          PanelChecks = Map.add panelId (Panels.verify panel) model.PanelChecks },
      Cmd.none
    | None -> model, Cmd.none
  // The redraw that follows this message is the point of it.
  | PanelWritten _ -> model, Cmd.none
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

/// Fold a child's steps: a follow-up message is processed now, in this same
/// update, as the MVU runtime processes one; an effect becomes a command.
and private follow (model: Model) (steps: Step<Msg, Handled<Msg>> list) : Model * Cmd<Msg> =
  let model, cmds =
    steps
    |> List.fold
      (fun (m, cmds) step ->
        match step with
        | Then msg ->
          let m, cmd = update msg m
          m, cmd :: cmds
        | Do handled -> m, perform handled :: cmds)
      (model, [])

  model, Cmd.batch (List.rev cmds)

/// A run begins: the loop starts, the counters move to a new epoch and the
/// clock starts, and the Conversation comes to the front.
and private beginRun (agentCmd: Cmd<Msg>) (model: Model) : Model * Cmd<Msg> =
  let started, statsCmd =
    update
      (Stats RunStats.Msg.Begin)
      { model with
          AgentRunning = true
          Error = None
          WorkspaceTab = WorkspaceTab.Conversation
          ConvUnseen = false }

  started, Cmd.batch [ agentCmd; statsCmd ]


// A short project intro rendered as a Fuaran tree (exhibit zero – the playground
// chrome is Fuaran too). Mirrors the showcase landing's intro so a visitor who
// lands straight on the playground gets the same framing + the nine-host claim,
// plus a door across to the showcase (the reciprocal of the showcase's door here).
let private heroIntro: Node<Msg> =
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

// ─── panes (Node views, dispatching Msg; a model's tree is drawn apart) ─────

/// A workspace card: a titled section of the page. The title is the section's
/// level-2 heading, which also names it.
let private paneCard (id: string) (title: string) (body: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Role = BoxRole.Section
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          Fuaran.heading
            (id + "-title")
            { Level = 2
              Text = TextSource.Literal title }
          :: body }
  |> UiNode.withExtraAttribute "data-pg-card" "true"

// ─── the unified conversation pane (the streamed self-debug loop) ─────────────

/// One transcript row: its kind (the page styles each), whether it went wrong,
/// and its content. The row's id is the entry's ordinal, so a row keeps its
/// place as later rows arrive.
let private tlRow (key: int) (kind: string) (bad: bool) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    (sprintf "fl-tl-%d" key)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children = children }
  |> UiNode.withAccessibility (
    Some
      { Defaults.Accessibility.empty with
          Role = Some(Fuaran.UI.HostPrelude.AriaRole.Custom "listitem") }
  )
  |> UiNode.withExtraAttribute "data-fl-tl" kind
  |> (if bad then
        UiNode.withExtraAttribute "data-fl-tl-bad" "true"
      else
        id)

/// A row of a tag and a line of text.
let private tlText (key: int) (kind: string) (bad: bool) (tag: string) (body: string) : Node<Msg> =
  tlRow
    key
    kind
    bad
    [ Fuaran.text (sprintf "fl-tl-%d-tag" key) tag
      Fuaran.text (sprintf "fl-tl-%d-body" key) body ]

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

/// A live panel's row (Phase 2078: a `Node` view; its replay check is model
/// state, and a write in its scope redraws the page through the panel's watch
/// resource). The panel's own tree is drawn apart, in the panel's scope under
/// `panelRuntime`, so its allow-list is the panel's and nothing else's.
let private panelRow (panel: Panels.Panel) (check: Panels.VerifyReport option) : Node<Msg> =
  let head =
    match List.tryLast panel.Chain with
    | Some entry -> entry.Hash.Substring(0, 8) + "…"
    | None -> panel.BaseHash.Substring(0, 8) + "…"

  let checked =
    match check with
    | None -> []
    | Some report ->
      let ok = report.ReplayOk && report.ChainOk

      [ Fuaran.text
          ("fl-prk-" + panel.Id)
          (if ok then
             sprintf "✓ replayed %d op(s) – tree + chain match" report.Steps
           else
             sprintf
               "✗ replay diverged (tree %s, chain %s)"
               (if report.ReplayOk then "ok" else "differs")
               (if report.ChainOk then "ok" else "differs"))
        |> UiNode.withTone (if ok then ToneVariant.Success else ToneVariant.Critical) ]

  Fuaran.box
    ("fl-pr-" + panel.Id)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ Fuaran.box
              ("fl-prh-" + panel.Id)
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
                  Children =
                    [ yield Fuaran.text ("fl-prt-" + panel.Id) (panel.Title |> Option.defaultValue panel.Id)
                      yield Fuaran.text ("fl-pri-" + panel.Id) ("#" + panel.Id)
                      yield
                        Fuaran.text ("fl-prc-" + panel.Id) (sprintf "%d op(s) · head %s" (List.length panel.Chain) head)
                        |> UiNode.withTooltip (
                          TextSource.Literal
                            "This panel is its own hash-chained op stream: chain seed = the content hash of its first tree; every op links to its predecessor."
                        )
                      yield
                        Fuaran.button
                          ("fl-prv-" + panel.Id)
                          { Defaults.button<Msg> with
                              Label = TextSource.Literal "⟲ verify replay"
                              Tooltip =
                                Some(
                                  TextSource.Literal
                                    "Refold the panel from its recorded base tree + op stream through the real apply engine, and recompute its hash chain – proving the rendered panel is exactly its op-stream scope."
                                )
                              OnClick = Action.dispatch (VerifyPanel panel.Id) }
                      yield! checked ] }
            ModelTree.slot ("fl-prb-" + panel.Id) (fun () ->
              Html.div
                [ prop.className "fl-panel-body"
                  prop.children
                    [ Render.renderWithSourcesInScope
                        (Panels.scopeId panel.Id)
                        BindingResolver.empty
                        panelRuntime
                        ignore
                        panel.Tree
                      |> Rendered.toReact ] ]
              |> Rendered.ofReact) ] }

/// Run mode (Phase 2078): the posture and the run's records are `Node` views,
/// and the running app between them is the emission, drawn apart in its own
/// state scope (`RunMode.draw`) through the page's one model-tree seam. A click
/// on it reaches the bounded loop through this one listener, on the element
/// that holds it, which is also the Navigator's highlight scope.
let private runView (run: RunMode.State) (dispatch: Msg -> unit) : Node<Msg> =
  Fuaran.box
    "fl-run"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ RunMode.posture
            ModelTree.slot "fl-run-app" (fun () ->
              Html.div
                [ prop.className "fl-preview-root fl-run-surface"
                  prop.onClick (fun ev ->
                    match RunMode.interaction (box ev) with
                    | Some nodeId -> dispatch (RunInteract nodeId)
                    | None -> ())
                  prop.children [ RunMode.draw run |> Rendered.toReact ] ]
              |> Rendered.ofReact)
            RunMode.records run ] }

/// An ask row (Phase 465 §18): the head and the answer controls are `Node`
/// views, and the decoded question between them is drawn apart, in the ask's
/// own state scope under its deny-by-default runtime (see `Ask.runtime`),
/// through the page's one model-tree seam.
let private askRow (record: Ask.AskRecord) : Node<Msg> =
  let id = record.Envelope.ElicitationId

  Fuaran.box
    ("fl-ask-row-" + id)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ Ask.head record |> UiNode.mapMsg AskPane
            ModelTree.slot ("fl-ask-body-" + id) (fun () ->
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
              |> Rendered.ofReact)
            Ask.foot record |> UiNode.mapMsg AskPane ] }
  |> UiNode.withExtraAttribute "data-fl-ask" (if record.Outcome.IsSome then "resolved" else "open")

let private timelineEntryView
  (panels: Panels.PanelStore)
  (checks: Map<string, Panels.VerifyReport>)
  (asks: Map<string, Ask.AskRecord>)
  (entry: Agent.TimelineEntry)
  : Node<Msg> =
  let key = Agent.entryOrd entry

  match entry with
  | Agent.TimelineEntry.UserPrompt(_, text) -> tlText key "user" false "you" text
  | Agent.TimelineEntry.ModelCall(_, iteration, usage) ->
    let body =
      match usage with
      | Some u -> sprintf "%d in / %d out tokens" u.InputTokens u.OutputTokens
      | None -> "model responded"

    tlText key "call" false (sprintf "call #%d" iteration) body
  | Agent.TimelineEntry.ModelText(_, text) -> tlText key "text" false "says" text
  | Agent.TimelineEntry.Emission(_, mode, ok, summary) ->
    tlText key "emit" (not ok) (if ok then "emit " + mode else "emit failed") summary
  | Agent.TimelineEntry.ToolCall(_, name, input, resultSummary, ok) ->
    tlRow
      key
      "tool"
      (not ok)
      [ Fuaran.text (sprintf "fl-tl-%d-tag" key) ("🔧 " + name)
        // The browser holds the call's open flag: nothing on the page reads it.
        Fuaran.disclosure
          (sprintf "fl-tl-%d-call" key)
          { Defaults.disclosure<Msg> with
              Open = Binding.Static None
              Heading = TextSource.Literal resultSummary
              Children =
                [ Fuaran.codeBlockSpec
                    (sprintf "fl-tl-%d-input" key)
                    { Defaults.codeBlock with
                        Language = "json"
                        Code = Agent.jsonPretty input
                        // The call's input is read here, not taken away.
                        Copyable = false } ] } ]
  | Agent.TimelineEntry.PanelEmission(_, panelId, mode, ok, isNew, summary) ->
    if not ok then
      tlText key "emit" true "panel failed" summary
    elif isNew then
      // The panel's first appearance mounts its LIVE row here: rendered from
      // the panel store, so every later op updates it in this same spot.
      match Map.tryFind panelId panels.Panels with
      | Some panel -> tlRow key "panel" false [ panelRow panel (Map.tryFind panelId checks) ]
      | None -> tlText key "emit" false ("panel " + panelId) summary
    else
      tlText key "emit" false ("panel " + mode) summary
  | Agent.TimelineEntry.Ask(_, elicitationId, summary) ->
    // The ask's LIVE row mounts here (Phase 465 §18): the decoded question
    // tree rendered in its own state scope, with the host's answer gate –
    // exactly as a panel's first appearance mounts its live row.
    match Map.tryFind elicitationId asks with
    | Some record -> tlRow key "ask" false [ askRow record ]
    | None -> tlText key "ask" false "ask" summary
  | Agent.TimelineEntry.Halt(_, reason, detail) ->
    let body =
      Agent.haltLabel reason
      + (match detail with
         | Some d -> " (" + d + ")"
         | None -> "")

    tlText key "halt" false "halt" body

/// The transcript follows the conversation: the renderer's follow-the-end
/// scroll area keeps the newest row in view after every frame — unless the
/// reader has scrolled up to read, when it stays put until they return to the
/// end.
let private transcriptView (model: Model) : Node<Msg> =
  if List.isEmpty model.AgentTimeline then
    Fuaran.text
      "fl-transcript-empty"
      "Send a prompt – the model emits a UI, then inspects what actually rendered and repairs it. The conversation, tool calls, emissions, live panels, and typed questions stream here."
  else
    Fuaran.scrollArea
      "fl-transcript"
      { Orientation = ScrollOrientation.Vertical
        MaxHeight = Some 288
        MaxWidth = None
        FollowEnd = true
        Children =
          [ Fuaran.box
              "fl-timeline"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                  Children =
                    [ for entry in model.AgentTimeline ->
                        timelineEntryView model.Panels model.PanelChecks model.Asks entry ] }
            |> UiNode.withAccessibility (
              Some
                { Defaults.Accessibility.empty with
                    Role = Some(Fuaran.UI.HostPrelude.AriaRole.Custom "list") }
            ) ] }

let private conversationPane (model: Model) : Node<Msg> list =
  let conversationEmpty =
    Option.isNone model.Session.Tree && List.isEmpty model.AgentTimeline

  let ghost (id: string) (label: string) (disabled: bool) (msg: Msg) =
    Fuaran.button
      id
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          Disabled = Some(Binding.Static(Some disabled))
          OnClick = Action.dispatch msg }

  [ RunStats.statusBar model.AgentRunning model.Model model.Stats
    |> UiNode.mapMsg Stats
    transcriptView model
    // The prompt is the form's one field; Send is its own button beside it,
    // because Send also waits for a key and the box does not.
    Fuaran.form
      "fl-prompt"
      { Defaults.form with
          SubmitLabel = TextSource.Literal "Send"
          OnSubmit = Action.dispatch Send
          Disabled = Some(Binding.Static(Some model.AgentRunning))
          Fields =
            [ { Id = "fl-prompt-text"
                Label = TextSource.Literal "Describe a UI to build (or an edit to make)"
                Kind =
                  FormFieldKind.textAreaControl (Binding.Static(Some model.Prompt), 3, SetPrompt >> Action.dispatch)
                Required = false
                Help = None
                Rule = None
                Affordance = None } ] }
    Fuaran.box
      "fl-send-row"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
          Children =
            [ Fuaran.button
                "fl-send"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal(if model.AgentRunning then "Running…" else "Send")
                    Disabled = Some(Binding.Static(Some(model.AgentRunning || not model.KeyPresent)))
                    OnClick = Action.dispatch Send }
              // Client-only voice input (Phase 401) – shown only where the
              // browser supports it.
              match Voice.micButton model.Prompt model.AgentRunning model.Voice with
              | Some mic -> UiNode.mapMsg VoicePane mic
              | None -> ()
              ghost "fl-clear" "Clear" (model.AgentRunning || conversationEmpty) ClearConversation
              |> UiNode.withTooltip (
                TextSource.Literal
                  "Clear the conversation, the emitted UI, and the counters – start fresh. Your key and settings stay."
              )
              if model.AgentRunning then
                ghost "fl-stop" "◼ Stop" false StopAgent ] }
    match Voice.note model.Voice with
    | Some note -> UiNode.mapMsg VoicePane note
    | None -> ()
    // The keyless panel-turns demo (Phase 466): a scripted agent drives
    // the real loop, streaming live panels into this transcript.
    ghost
      "fl-demo"
      "▶ Watch a scripted agent stream live panels & ask you a typed question – no key needed"
      model.AgentRunning
      DemoSend
    |> UiNode.withTooltip (
      TextSource.Literal
        "A canned script drives the real agent loop – no key, no network – so you can watch panel turns stream: a live progress panel, a findings table growing row by row, a reach-back to an earlier panel by id, and a typed question you answer through a validated contract."
    ) ]

/// The Inspect ⇄ Run switch (Phase 761). Inspect shows what the model emitted;
/// Run makes it work. The same decoded tree either way — the difference is
/// entirely in who is holding it, which is the claim the toggle exists to make
/// checkable rather than assertable.
let private runToggle (model: Model) : Node<Msg> =
  let running = model.Run.IsSome

  let tab (id: string) (label: string) (tooltip: string) (active: bool) =
    Fuaran.button
      id
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          Tooltip = Some(TextSource.Literal tooltip)
          Disabled = Some(Binding.Static(Some active))
          OnClick = Action.dispatch ToggleRun }
    |> UiNode.withExtraAttribute "data-fl-active" (if active then "true" else "false")

  Fuaran.box
    "fl-run-toggle"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, false, None)
        Children =
          [ tab "fl-run-tab-inspect" "Inspect" "The static render — what the model emitted." (not running)
            tab
              "fl-run-tab-run"
              "Run"
              "Run the emission under the bounded program loop — state, bounded actions and closure-free effects, in this tab, with no server round-trip."
              running ] }

/// The session's tree as the model emitted it, drawn apart by the renderer's
/// own default runtime through the page's one model-tree seam. Its wrapper is
/// the Navigator's highlight scope (Phase 710): it is how "the rendered element
/// carrying this node id" is resolved to the SESSION tree rather than to a
/// same-id node in some other tree on the page (a transcript panel, an ask).
let private previewTree (tree: Node<obj>) : Node<Msg> =
  // Drawn only when the slot is: never while Run mode holds the preview.
  let renderStatic () =
    Html.div
      [ prop.className "fl-preview-root"
        prop.children [ Render.renderWithSources BindingResolver.empty ignore tree |> Rendered.toReact ] ]
    |> Rendered.ofReact

  ModelTree.slot "fl-preview-tree" renderStatic

/// `runControls` is `None` for a surface that must not offer Run at all — the
/// audience window, whose whole contract is that it mirrors the presenter and
/// authors nothing. Explicit rather than a dead toggle wired to `ignore`: a
/// control that is present and does nothing is worse than one that is absent.
let private previewPane (runControls: (Msg -> unit) option) (model: Model) : Node<Msg> =
  match model.Session.Tree, runControls with
  | None, _ -> Fuaran.text "fl-preview-empty" "Your generated UI renders here."
  | Some tree, None -> previewTree tree
  | Some tree, Some dispatch ->
    Fuaran.box
      "fl-preview"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Children =
            [ runToggle model
              match model.Run with
              | None -> previewTree tree
              | Some run -> runView run dispatch ] }

// The former Inspector pane (the wire JSON in a `<pre>`) is superseded by the
// Source card's "Wire JSON" tab (2026-07-30 recomposition).

// ─── cross-device pairing panel (Phase 295 Stage 2) ──────────────────────────
//
// The serverless WebRTC handshake made visible: the presenter's offer and the
// joiner's answer are each shown as a QR code + a copy-paste token, carried
// across out-of-band (there is no signalling server). A single STUN server does
// NAT traversal; the UI data itself flows peer-to-peer over the data channel.

let private galleryPane (model: Model) : Node<Msg> list =
  [ Fuaran.text
      "fl-gallery-intro"
      "One cool simple app per feature. Load one – no key needed – read its source in the Output box, then edit it by prompt:"
    // Grouped by the entry's own `Feature` tag, in the display order of the
    // examples that lead each area — the grouping is derived from the list,
    // never a second list to keep in step with it.
    for (g, feature) in List.indexed Gallery.features do
      Fuaran.box
        (sprintf "fl-gallery-group-%d" g)
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
            Children =
              [ Fuaran.text (sprintf "fl-gallery-feature-%d" g) feature
                Fuaran.box
                  (sprintf "fl-gallery-buttons-%d" g)
                  { Defaults.box with
                      Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
                      Children =
                        [ for (i, ex) in Gallery.examples |> List.filter (fun e -> e.Feature = feature) |> List.indexed ->
                            // The blurb rides the tooltip rather than a second
                            // line of chrome — the pane is narrow.
                            Fuaran.button
                              (sprintf "fl-example-%d-%d" g i)
                              { Defaults.button<Msg> with
                                  Label = TextSource.Literal ex.Title
                                  Tooltip = Some(TextSource.Literal ex.Blurb)
                                  OnClick = Action.dispatch (LoadTree ex.Tree) } ] } ] }
    // The Pattern Bank fast path – deterministic structural lookup (the real
    // Fuaran.Core findBySignature engine), no key, no model. Picking a match
    // loads it into the playground through the same LoadTree path as the
    // gallery, ready to edit by prompt.
    PatternBank.view model.PatternBank |> UiNode.mapMsg PatternBankPane
    Fuaran.button
      "fl-share"
      { Defaults.button<Msg> with
          Label = TextSource.Literal "Copy share link"
          Disabled = Some(Binding.Static(Some model.Session.Tree.IsNone))
          OnClick = Action.dispatch Share }
    // Serverless live-drive (Phase 295) – drive another window's UI live,
    // no server: the tree + each edit stream over a same-origin channel and
    // re-render there. Stage 1 opens a second window on this machine.
    Live.presentPanel model.Session.Tree.IsSome model.Live |> UiNode.mapMsg LivePane ]

// The former Output box (Phase 329's tabbed `CodeBlock` projection) is
// superseded by the Source card (`ProjectionSync.SourceCard`), which renders
// the same `Projection` walk with the Navigator's cursor highlighted in it.

// ─── view ────────────────────────────────────────────────────────────────────

/// The top line (Phase 2078): the gallery's lockup, node for node – the same
/// ids, styled once in the shared brand layer – so the two entries of the site
/// read as one product. The mark is the Mist asset in the dark theme.
let private topbar (dark: bool) : Node<Msg> =
  let toggleLabel =
    if dark then
      "Switch to light theme"
    else
      "Switch to dark theme"

  Fuaran.box
    "ds-topbar"
    { Defaults.box with
        // The gaps are the brand layer's (`.55rem .75rem`, and `.8rem` in the
        // lockup), so the boxes declare none of their own.
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
        Role = BoxRole.Header
        Children =
          [ Fuaran.box
              "ds-brand"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, false, None)
                  Children =
                    [ Fuaran.image
                        "ds-brand-mark"
                        (if dark then
                           "brand/fuaran-mark-mist.svg"
                         else
                           "brand/fuaran-mark.svg")
                        "Fuaran"
                      Fuaran.text "ds-brand-word" "fuaran" ] }
            Fuaran.secondaryButton
              "ds-theme-toggle"
              { Defaults.button<Msg> with
                  Label = TextSource.Literal(if dark then "\u2600" else "\u263E")
                  OnClick = Action.dispatch ToggleTheme }
            |> UiNode.withAccessibility (
              Some
                { Defaults.Accessibility.empty with
                    Role = Some AriaRole.Button
                    Label = Some(Binding.Static(Some toggleLabel)) }
            )
            |> UiNode.withTooltip (TextSource.Literal toggleLabel)
            // The tagline sits on its own line beneath the logo – mirrored from
            // the docs-site masthead lockup.
            Fuaran.markdown "ds-brand-tagline" "The source for generative UI" ] }

/// The key field: the one control the page draws outside `Node`, in a page
/// control slot of its own (Phase 2078). The renderer's text control is
/// controlled, and a controlled input carries what was typed as its `value`
/// attribute, so a key typed into it would sit in the DOM. This input is
/// uncontrolled: the browser holds what was typed, the page never reads it
/// back, and each keystroke goes to the provider's in-tab key store.
///
/// Masked, and opted out of form autofill / spellcheck: the value is a
/// credential, so it should not enter the browser's saved-form history or be
/// shipped to a spellcheck service. (A password manager may still offer to
/// store it — that is the user's own vault, and their call.)
let private keyField (providerLabel: string) (dispatch: Msg -> unit) : Node<Msg> =
  ModelTree.control "fl-key" (fun () ->
    Html.input
      [ prop.className "fl-key"
        prop.type' "password"
        prop.autoComplete "off"
        prop.spellCheck false
        prop.placeholder (providerLabel + " key · in-tab only")
        prop.onChange (fun (v: string) -> dispatch (SetKey v)) ]
    |> Rendered.ofReact)

/// The BYOK connect row – provider + key + the in-tab-only badge. Lives beneath
/// the intro and above the workspace: pasting a key is a step you take before
/// building, not brand chrome, so it sits with the work rather than in the header.
let private connectRow (model: Model) (dispatch: Msg -> unit) : Node<Msg> =
  let providerLabel = (Byok.descriptorFor model.ProviderId).Label

  Fuaran.box
    "pg-connect"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
        Children =
          [ Fuaran.box
              "pg-byok-badge"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, false, None)
                  Children =
                    [ Fuaran.text "pg-byok-lock" "🔒"
                      Fuaran.text "pg-byok-text" "BYOK – key in-tab only" ] }
            |> UiNode.withTooltip (
              TextSource.Literal
                "Bring your own key. Your key is held in this tab's memory only and sent solely to your chosen provider – never persisted, never to any other origin. Expand \"Your key & what a run costs\" below for the full posture."
            )
            // ONE combined model picker (operator decision 2026-07-15): a single
            // curated model per provider – the one the evaluation measures as
            // the best default for wire emission (increasingly a high-capability
            // mid-tier model at a low reasoning setting, not the frontier
            // flagship) – so the only choice offered is WHOSE key you bring.
            // Selecting an entry selects its provider; the model follows
            // (SelectProvider sets Model = the provider's DefaultModel).
            Fuaran.select
              "fl-provider"
              { Defaults.select<Msg> with
                  Label = TextSource.Literal "Model"
                  Source =
                    Binding.Static(
                      Some
                        [ for p in Byok.providers ->
                            let modelLabel =
                              p.Models |> List.tryHead |> Option.map _.Label |> Option.defaultValue p.Label

                            { Value = p.Id
                              Label = TextSource.Literal(modelLabel + " · " + p.Label) } ]
                    )
                  Value = Some(Binding.Static(Some model.ProviderId))
                  OnChange =
                    Some(fun chosen ->
                      match chosen with
                      | Some id -> Action.dispatch (SelectProvider id)
                      | None -> Action.dispatch (SelectProvider model.ProviderId)) }
            |> UiNode.withTooltip (
              TextSource.Literal
                "The model your key runs – one per provider, the one the evaluation measured best for emitting valid wire JSON."
            )
            keyField providerLabel dispatch
            // The recommended-settings explainer: WHY one model per provider, and
            // what each call already carries (measured posture + caching) so the
            // visitor knows the knobs are set, not unset. The numbers behind
            // every claim live on the published evaluation – link, don't quote.
            Fuaran.markdown
              "pg-connect-why"
              "**Why one model per provider?** A Fuaran emission must be exactly-valid typed wire JSON – the decoder refuses anything malformed rather than guessing at it. For each provider we offer the single model the evaluation measures as the best default for that job – not necessarily the frontier flagship: high-capability mid-tier models at modest reasoning settings keep winning on correct wire per token. The choice is whose key you bring, not which tier."
            // One paragraph, its link a node of its own so it opens beside the
            // page that holds the key rather than in its place.
            Fuaran.box
              "pg-connect-tuned"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                  Children =
                    [ Fuaran.markdown
                        "pg-connect-tuned-text"
                        "**Settings are pre-tuned.** Every call already carries the reasoning posture the evaluation measured as each model's best default for this task – low effort for Claude, GPT and Kimi (quality holds within a couple of points at a fraction of the deliberation cost and latency), the provider default for Gemini and Grok (reducing their thinking measurably hurts wire correctness). The ~15k-token system prompt is cached per provider – explicitly on Claude, automatically elsewhere – so steady-state turns bill a fraction of first-turn input. Nothing to configure; the receipts are on the"
                      Fuaran.linkSpec
                        "pg-connect-eval"
                        { Defaults.link with
                            Href = Binding.Static(Some "https://fuaran-ui.io/evaluation")
                            Label = TextSource.Literal "evaluation"
                            Target = Some "_blank"
                            Rel = Some "noreferrer" }
                      Fuaran.text "pg-connect-tuned-tail" " – measured, with provenance, per model." ] } ] }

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

/// The trust panel: a disclosure whose open flag the browser holds, as it
/// always has — nothing on the page reads it.
let private trustPanel (model: Model) : Node<Msg> =
  let desc = Byok.descriptorFor model.ProviderId
  let budget = Agent.defaultBudget

  let section (id: string) (title: string) (items: string list) : Node<Msg> list =
    [ Fuaran.heading
        ("fl-trust-" + id + "-title")
        { Level = 3
          Text = TextSource.Literal title }
      Fuaran.list ("fl-trust-" + id) items ]

  Fuaran.disclosure
    "fl-trust"
    { Defaults.disclosure<Msg> with
        Open = Binding.Static None
        Heading =
          TextSource.Literal(
            sprintf
              "🔒 Your key stays in this tab – memory only, sent solely to %s. Every run shows a live token/cost tally with hard caps."
              desc.Label
          )
        Children =
          [ yield!
              section
                "where"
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
                "cost"
                "What a run costs"
                [ sprintf
                    "Each prompt runs a multi-call emit → observe → repair loop on your key – typically a handful of model calls, each capped at %s output tokens."
                    (RunStats.fmtTokens AgentMaxTokensPerCall)
                  "The status bar shows a live call / token / approximate-cost tally while it runs; Stop halts the loop immediately, and a stopped run is resumable."
                  sprintf
                    "Hard backstop: the loop halts itself at %d calls, %s tokens, or %d minutes – whichever comes first."
                    budget.MaxIterations
                    (RunStats.fmtTokens budget.MaxTokens)
                    (budget.MaxWallClockMs / 60_000) ]
            Fuaran.text
              "fl-trust-note"
              "Cost figures are indicative, computed from published per-token prices for the default models – your provider's own billing is authoritative."
            Fuaran.linkSpec
              "fl-trust-link"
              { Defaults.link with
                  Href = Binding.Static(Some SecurityDocUrl)
                  Label = TextSource.Literal "Read the full threat model (SECURITY.md)"
                  Target = Some "_blank"
                  Rel = Some "noreferrer" } ] }

/// The audience view (Phase 295) – a window booted with `?live=audience`. It
/// only renders the preview, live-driven from the presenting window over the
/// same-origin channel; there is no authoring chrome and no key input here.
let private audienceView (model: Model) : Node<Msg> =
  Fuaran.box
    "pg-audience"
    { Defaults.box with
        Role = BoxRole.Main
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ Fuaran.text
              "fl-audience-banner"
              "🔴 Live audience – this screen is being driven from another window. No server: the UI arrives as data and re-renders live."
            paneCard "pg-card-preview" "Live preview" [ previewPane None model ] ] }

/// A collapsible "tool" panel – progressive disclosure for the secondary
/// features so the core prompt→preview workspace stays front-and-centre. The
/// body is built only while the panel is open (Phase 2047), so a collapsed tool
/// costs nothing on a keystroke — see `Disclosure.fs`.
let private toolDetails
  (model: Model)
  (id: string)
  (title: string)
  (byDefault: bool)
  (body: unit -> Node<Msg> list)
  : Node<Msg> =
  Disclosure.view id title (Disclosure.isOpen title byDefault model.Tools) body (fun now ->
    ToolToggled(Disclosure.Msg.Toggled(title, byDefault, now)))

// ─── the left-column workspace tabs (2026-07-30 recomposition) ────────────────

/// The Conversation | Editor tab strip. The Conversation tab carries an
/// activity dot when transcript entries arrived while the Editor was showing —
/// a run streams (and can ASK a typed question) regardless of which tab is up.
let private workspaceTabs (model: Model) : Node<Msg> =
  let tab (id: string) (t: WorkspaceTab) (label: string) (dot: bool) : Node<Msg> =
    let selected = model.WorkspaceTab = t

    Fuaran.button
      id
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          Tooltip =
            if dot then
              Some(TextSource.Literal "New activity in the conversation")
            else
              None
          OnClick = Action.dispatch (SelectWorkspaceTab t) }
    |> UiNode.withAccessibility (
      Some
        { Defaults.Accessibility.empty with
            Role = Some Fuaran.UI.HostPrelude.AriaRole.Tab }
    )
    |> UiNode.withExtraAttribute "aria-selected" (if selected then "true" else "false")
    |> UiNode.withExtraAttribute "data-pg-unseen" (if dot then "true" else "false")

  Fuaran.box
    "pg-ws-tabs"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, false, None)
        Children =
          [ tab "pg-ws-tab-conversation" WorkspaceTab.Conversation "Conversation" model.ConvUnseen
            tab "pg-ws-tab-editor" WorkspaceTab.Editor "Editor" false ] }
  |> UiNode.withAccessibility (
    Some
      { Defaults.Accessibility.empty with
          Role = Some Fuaran.UI.HostPrelude.AriaRole.Tablist
          Label = Some(Binding.Static(Some "Workspace surface")) }
  )

/// The Editor surface: the Navigator's walk + property/structural editing with
/// the refine loop beneath it (Phase 715). The source projections that used to
/// sit beside the walk now live in the right column's Source card, cursor-synced
/// across the columns by subscription. `#navigator` (the showcase's cross-door
/// deep link) selects this tab at boot — the box's id keeps the anchor
/// resolvable.
let private editorPane (model: Model) : Node<Msg> =
  Fuaran.box
    "navigator"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ Fuaran.box
              "fl-nav-loop"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                  Children =
                    [ Navigator.view model.Nav model.Site model.SiteUi model.Session
                      |> UiNode.mapMsg Nav
                      Refine.view model.Refine model.Session model.RefineBaseline model.AgentRunning model.KeyPresent
                      |> UiNode.mapMsg RefinePane ] }
            // Phase 718 — the other half of the cross-link. The showcase's
            // Navigator page is the same walk on a canned tree with no key,
            // which is the better first look.
            Fuaran.link
              "pg-tool-crosslink"
              (showcaseHref + "#/demo/navigator")
              "See the Navigator explained step by step, on a canned tree (no key needed) →" ] }

/// The right column's Source card: wire JSON + the nine language projections,
/// one tab at a time, cursor-synced to the Editor's walk. Supersedes the
/// Inspector and Output disclosures.
let private sourcePane (model: Model) : Node<Msg> =
  ProjectionSync.view
    (Session.canonicalWire model.Session)
    model.OutputTab
    (Navigator.cursorPath model.Nav model.Session)
  |> UiNode.mapMsg SourceCard

/// The secondary tools – collapsed by default; Examples opens on first run.
///
/// The Console is the shipped in-page introspection surface, driven from the
/// page instead of from a DevTools global. It sits with the other developer
/// affordances here rather than in the workspace columns — the left column's
/// tabs are the two AUTHOR surfaces (Conversation | Editor) and the right
/// column's Source card tabs are host LANGUAGES, so a console is a member of
/// neither set. See `Console.fs` for why it does not register `window.__fuaran`.
let private toolsSection (model: Model) : Node<Msg> =
  let noTree = Option.isNone model.Session.Tree

  Fuaran.box
    "pg-tools"
    { Defaults.box with
        Role = BoxRole.Section
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Children =
          [ Fuaran.heading
              "pg-tools-title"
              { Level = 2
                Text = TextSource.Literal "More tools" }
            toolDetails model "pg-tool-examples" "Examples & pattern bank" noTree (fun () -> galleryPane model)
            toolDetails model "pg-tool-console" "Console: query and poke the live tree" false (fun () ->
              [ Console.view model.Console |> UiNode.mapMsg ConsolePane ])
            toolDetails model "pg-tool-compare" "Compare: Fuaran vs conventional JS" false (fun () ->
              [ Compare.comparePane model.KeyPresent model.Compare |> UiNode.mapMsg ComparePane ])
            toolDetails
              model
              "pg-tool-host"
              "Host fidelity: this tree per declared render tier and speech class"
              false
              (fun () -> [ HostPreview.view model.HostView model.Session.Tree |> UiNode.mapMsg HostViewPane ])
            if HostPreview.Parity.enabled then
              toolDetails model "pg-tool-parity" "Dual-host wire parity" false (fun () ->
                [ HostPreview.Parity.view (Session.canonicalWire model.Session) model.Parity
                  |> UiNode.mapMsg ParityPane ])
            // The contribution pane — or nothing at all. `Contribute.configured`
            // is false in the public build, and then there is no entry: the
            // shipped artefact carries no contribution affordance, not a
            // disabled one. A control that is present-but-disabled invites the
            // question of what disables it; an absent one answers it.
            if Contribute.configured then
              toolDetails model "pg-tool-contribute" "Contribute this session (anonymous)" false (fun () ->
                [ Contribute.view model.Contribute (Option.isSome model.Session.Tree)
                  |> UiNode.mapMsg ContributePane ]) ] }

/// The page, one tree (Phase 2078): the top line, then the main landmark — the
/// intro, the key, the pairing panel, the two-column workspace and the tools.
let private pageTree (model: Model) (dispatch: Msg -> unit) : Node<Msg> =
  if model.Live.IsAudience then
    audienceView model
  else
    let column (id: string) (children: Node<Msg> list) =
      Fuaran.box
        id
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
            Children = children }

    Fuaran.box
      "pg-shell"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Children =
            [ topbar model.Dark
              Fuaran.box
                "pg-main"
                { Defaults.box with
                    Role = BoxRole.Main
                    Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                    Children =
                      [ heroIntro
                        connectRow model dispatch
                        trustPanel model
                        // Cross-device live-drive (Phase 295 Stage 2) – lifted to the
                        // top so a joiner arriving fresh (or via a ?live=pair link)
                        // finds it at once.
                        column "pg-pairing" [ Pair.pairPanel model.Pair |> UiNode.mapMsg PairPane ]
                        // Primary workspace (2026-07-30 recomposition) – the two
                        // author surfaces tabbed on the left (Conversation | Editor),
                        // the two artefact views stacked on the right (rendered
                        // preview + the tabbed Source card); every secondary feature
                        // is progressive-disclosure below.
                        Fuaran.box
                          "pg-workspace"
                          { Defaults.box with
                              Layout = BoxLayout.Flex(Orientation.Horizontal, false, None)
                              Children =
                                [ column
                                    "pg-col-author"
                                    [ workspaceTabs model
                                      match model.WorkspaceTab with
                                      | WorkspaceTab.Conversation ->
                                        paneCard
                                          "pg-card-conversation"
                                          "Conversation"
                                          [ column "fl-chat" (conversationPane model) ]
                                      | WorkspaceTab.Editor ->
                                        paneCard "pg-card-editor" "Editor – walk and edit the tree" [ editorPane model ] ]
                                  column
                                    "pg-col-artefact"
                                    [ paneCard "pg-card-preview" "Live preview" [ previewPane (Some dispatch) model ]
                                      paneCard "pg-card-source" "Source – the tree as text" [ sourcePane model ] ] ] }
                        toolsSection model
                        match model.Error with
                        | Some e -> Fuaran.text "fl-error" (e.Source + " error: " + e.Message)
                        | None -> () ] } ] }

let private view (model: Model) (dispatch: Msg -> unit) : ReactElement =
  drawNode dispatch (pageTree model dispatch)

// ─── headless test probes (vitest) ───────────────────────────────────────────

let probeEmptyModel () : Model =
  { Session = Session.empty
    Prompt = ""
    Voice = Voice.init false
    Live = Live.init false
    ProviderId = Byok.defaultProviderId
    KeyPresent = false
    AgentRunning = false
    Error = None
    Model = (Byok.descriptorFor Byok.defaultProviderId).DefaultModel
    Dark = false
    Compare = Compare.Idle
    AgentTimeline = []
    Panels = Panels.empty
    AgentMessages = []
    Stats = RunStats.init
    OutputTab = Projection.Target.Json
    Nav = Navigator.init
    Parity = HostPreview.Parity.init
    HostView = HostPreview.init
    PanelChecks = Map.empty
    Pair = Pair.empty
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

let probeWithPresenting (presenting: bool) (model: Model) : Model =
  { model with
      Live =
        { model.Live with
            Presenting = presenting } }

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
     Epoch = nextModel.Stats.RunEpoch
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
  let nextModel, cmd = update (Msg.Stats(RunStats.Msg.Tick epoch)) model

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
      Parity =
        { model.Parity with
            Fixture = Array.tryHead HostPreview.Parity.fixtures } }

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
     Elapsed = model.Stats.Elapsed
     RunEpoch = model.Stats.RunEpoch
     AgentRunning = model.AgentRunning
     KeyPresent = model.KeyPresent
     HasRefineBaseline = model.RefineBaseline.IsSome
     HasSite = model.Site.IsSome
     HasParityFixture = model.Parity.Fixture.IsSome |}

// ─── boot ──────────────────────────────────────────────────────────────────

[<Emit("(typeof document !== 'undefined' && document.getElementById($0) !== null)")>]
let private hasMountRoot (_id: string) : bool = jsNative

// The proactive unload scrub promised by SECURITY.md's key-handling guarantees:
// every provider's key store drops its reference on `pagehide`, so a page put
// into the back/forward cache (where the heap survives and `unload` never fires)
// is restored holding no key. The heap-death guarantee stands on its own; this
// narrows the window.
Byok.scrubOnUnload (fun () -> keyStores |> Map.iter (fun _ store -> store.Clear()))

/// The transcript's catch-up after paint. The scroll area follows the end
/// itself, but it hears its own scroll as the reader's: a row that lands in
/// the frame between its scroll and that scroll's event reads as "the reader
/// scrolled away", and it stops following. So the page follows too, and only
/// the reader's own input — a wheel, a touch, a key or a press on the area —
/// says where the reader is. A reader who scrolled up is left where they are
/// until they come back to the end. A row that grows after its frame (a live
/// panel drawing its own tree) is followed as it grows.
[<Emit("""(function(){
  var w = document.getElementById('fl-transcript');
  var a = w && w.querySelector('.fuaran-scrollarea');
  if (!a) return;
  var f = a.__flFollow;
  if (!f) {
    f = a.__flFollow = { pinned: true, input: 0 };
    var heard = function(){ f.input = Date.now(); };
    ['wheel', 'touchmove', 'keydown', 'pointerdown'].forEach(function(e){ a.addEventListener(e, heard, { passive: true }); });
    a.addEventListener('scroll', function(){
      if (Date.now() - f.input < 1000) { f.pinned = a.scrollHeight - a.scrollTop - a.clientHeight <= 24; }
    }, { passive: true });
    if (typeof ResizeObserver !== 'undefined' && a.firstElementChild) {
      new ResizeObserver(function(){ if (f.pinned) { a.scrollTop = a.scrollHeight; } }).observe(a.firstElementChild);
    }
  }
  if (f.pinned) { a.scrollTop = a.scrollHeight; }
})()""")>]
let private followTranscript () : unit = jsNative

/// The page's after-paint effects. The Source card keeps its
/// highlight in view after any frame that moved it (a new cursor path, a new
/// open tab or a new tree). The Editor re-applies the preview outline after
/// every frame it is shown in, because the preview re-creates its elements on
/// a tree change and an outline is a class on one of them. The transcript
/// catches up with its newest row after any frame that added one.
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

  let follow =
    if
      next.WorkspaceTab = WorkspaceTab.Conversation
      && not (
        LanguagePrimitives.PhysicalEquality next.AgentTimeline model.AgentTimeline
        && LanguagePrimitives.PhysicalEquality next.Panels model.Panels
        && LanguagePrimitives.PhysicalEquality next.Asks model.Asks
      )
    then
      [ afterPaint followTranscript ]
    else
      []

  // A child's resources start before its effects run, and stop as soon as its
  // model stops listing them.
  let resources =
    if resourceKeys next <> resourceKeys model then
      [ reconcileCmd (resourcesOf next) ]
    else
      []

  match resources, reveal @ outline @ follow with
  | [], [] -> next, cmd
  | resources, effects -> next, Cmd.batch (resources @ cmd :: effects)

if hasMountRoot "fuaran-live-fs-root" then
  Program.mkProgram init updateRevealing view
  |> Program.withReactSynchronous "fuaran-live-fs-root"
  |> Program.run
