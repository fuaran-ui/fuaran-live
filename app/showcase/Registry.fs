module Fuaran.Showcase.Registry

// ============================================================================
//  The page registry: one entry per showcase page, carrying the page itself.
//
//  Everything the shell knows about a page derives from its entry here — the
//  route (`#/demo/<Id>`), the pillar navigation, the index cards on each pillar
//  page, the landing page's featured tour, and the page body. Adding a showcase
//  page is one entry below and one page file; the project file compiles every
//  page file it does not name explicitly, so there is no third place to edit.
//
//  The registry sits AFTER the page modules because it references each page's
//  value, and F# compile order requires a definition before its use. It does
//  not import them statically: `Load` is a dynamic import, so each page is its
//  own chunk, fetched the first time a visitor opens it. The landing page pays
//  for none of them.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.MVU.Browser
open Fuaran.UI.MVU
open Fuaran.Showcase.Pillars

/// A pure-Fuaran MVU child whose manifest registers eagerly while its body
/// chunk is imported lazily on demand.
[<RequireQualifiedAccess>]
type PageTarget = Child of manifest: ChildManifest * loadBody: (unit -> JS.Promise<ChildBody<string, TreeView<obj>>>)

/// One page's entry. `Wow` is the one-line promise its index card makes;
/// `Group` optionally clusters related exhibits inside a pillar page;
/// `Featured` selects one flagship exhibit per pillar for the landing tour;
/// `Target` fetches the page's chunk on first visit.
type Page =
  { Id: string
    Title: string
    Pillar: Pillar
    Group: string option
    Featured: bool
    Wow: string
    Target: PageTarget }

let private page
  (id: string)
  (title: string)
  (pillar: Pillar)
  (group: string option)
  (featured: bool)
  (wow: string)
  (target: PageTarget)
  : Page =
  { Id = id
    Title = title
    Pillar = pillar
    Group = group
    Featured = featured
    Wow = wow
    Target = target }

let private child
  (manifest: ChildManifest)
  (loadBody: unit -> JS.Promise<ChildBody<string, TreeView<obj>>>)
  : PageTarget =
  PageTarget.Child(manifest, loadBody)

// Pure-metadata manifests registered eagerly so pilot module chunks remain
// 100% dynamically loaded (never pulled into the landing bundle).
let private briefingManifest: ChildManifest = ChildManifest.usingHost "briefing" []
let private handoverManifest: ChildManifest = ChildManifest.usingHost "handover" []
let private attesorManifest: ChildManifest = ChildManifest.usingHost "attesor" []
let private attachManifest: ChildManifest = ChildManifest.usingHost "attach" []

let private geometryManifest: ChildManifest =
  { Id = "geometry"
    Kinds =
      [ { Id = "geometry/handles"
          Shape = Stream
          Classes = Set.empty
          Determinism = Set.empty
          Answers = FirstParty
          Replies = [ "handles" ] } ]
    Uses = [] }

let private rosettaCallKind (id: string) : EffectKind =
  { Id = id
    Shape = Call
    Classes = Set.empty
    Determinism = Set.singleton Clock
    Answers = FirstParty
    Replies = [ "ok"; "err" ] }

let private rosettaManifest: ChildManifest =
  { Id = "rosetta"
    Kinds =
      [ rosettaCallKind "rosetta/hash-ts"
        rosettaCallKind "rosetta/hash-naive"
        rosettaCallKind "rosetta/ensure-rust"
        rosettaCallKind "rosetta/compute-rust"
        rosettaCallKind "rosetta/ensure-python"
        rosettaCallKind "rosetta/compute-python"
        rosettaCallKind "rosetta/ensure-go"
        rosettaCallKind "rosetta/compute-go" ]
    Uses = [] }

/// One first-party effect kind a page child declares in its manifest.
let private pageKind (id: string) (shape: Shape) (clock: bool) (replies: string list) : EffectKind =
  { Id = id
    Shape = shape
    Classes = Set.empty
    Determinism = (if clock then Set.singleton Clock else Set.empty)
    Answers = FirstParty
    Replies = replies }

let private pageManifest (id: string) (kinds: EffectKind list) : ChildManifest = { Id = id; Kinds = kinds; Uses = [] }

let private designIndependenceManifest: ChildManifest =
  pageManifest
    "design-independence"
    [ pageKind "design-independence/audit" Shape.Call false [ "audited" ]
      pageKind "design-independence/handles" Shape.Stream false [ "handles" ]
      pageKind "design-independence/design" Shape.Stream false [ "design" ] ]

let private degradationManifest: ChildManifest =
  pageManifest
    "degradation"
    [ pageKind "degradation/arm-source" Shape.Call false [ "armed" ]
      pageKind "degradation/read-source" Shape.Call false [ "read" ]
      pageKind "degradation/rich-layer" Shape.Call false [ "applied" ] ]

let private everyScreenManifest: ChildManifest =
  pageManifest "every-screen" [ pageKind "every-screen/read-shipped" Shape.Call false [ "read" ] ]

let private sendManifest: ChildManifest =
  pageManifest "send-me" [ pageKind "send/read-document" Shape.Call false [ "read" ] ]

let private relayManifest: ChildManifest =
  pageManifest
    "relay"
    [ pageKind "relay/hand-off" Shape.Call true [ "elapsed" ]
      pageKind "relay/hash-web" Shape.Call false [ "ok" ]
      pageKind "relay/ensure-python" Shape.Call true [ "ok"; "err" ]
      pageKind "relay/hash-python" Shape.Call false [ "ok"; "err" ] ]

let private kintsugiManifest: ChildManifest =
  pageManifest
    "kintsugi"
    [ pageKind "kintsugi/read-senses" Shape.Call false [ "read" ]
      pageKind "kintsugi/heal-beat" Shape.Call true [ "beat" ] ]

let private notarisedManifest: ChildManifest =
  pageManifest "notarised" [ pageKind "notarised/node-clicks" Shape.Stream false [ "clicked" ] ]

let private goSessionsManifest: ChildManifest =
  pageManifest
    "go-sessions"
    [ pageKind "go-sessions/fetch-replay" Shape.Call true [ "ok"; "err" ]
      pageKind "go-sessions/byos" Shape.Call true [ "answer" ]
      pageKind "go-sessions/autoplay" Shape.Stream true [ "tick" ] ]

let private typedQuestionManifest: ChildManifest =
  pageManifest "typed-question" [ pageKind "typed-question/clock" Shape.Stream true [ "tick" ] ]

let private blindSurveyorManifest: ChildManifest =
  pageManifest "blind-surveyor" [ pageKind "blind-surveyor/measure" Shape.Call false [ "measured" ] ]

let private storedPageManifest: ChildManifest =
  pageManifest "stored-page" [ pageKind "stored-page/verify" Shape.Call false [ "verified" ] ]

let private bouncerManifest: ChildManifest =
  pageManifest "bouncer" [ pageKind "bouncer/read-sandbox" Shape.Call false [ "read" ] ]

let private unitTestManifest: ChildManifest =
  pageManifest "unit-test" [ pageKind "unit-test/run-suite" Shape.Call true [ "ran" ] ]

let private agentReadableManifest: ChildManifest =
  pageManifest
    "agent-readable"
    [ pageKind "agent-readable/annotate" Shape.Signal false []
      pageKind "agent-readable/read-page" Shape.Call false [ "read" ]
      pageKind "agent-readable/registration" Shape.Stream false [ "registered" ] ]

let private catalogManifest: ChildManifest =
  pageManifest "catalog" [ pageKind "catalog/read-stage" Shape.Stream true [ "read" ] ]

let private situationManifest: ChildManifest =
  pageManifest "situation-room" [ pageKind "situation-room/read-described" Shape.Call false [ "read" ] ]

/// Contact is a shell destination, registered beside the gallery's manifests
/// the way Evaluation is.
let private contactManifest: ChildManifest =
  pageManifest "contact" [ pageKind "contact/open-mail" Shape.Signal false [] ]

let private localeLensManifest: ChildManifest =
  pageManifest "locale-lens" [ pageKind "locale-lens/read-clock" Shape.Call true [ "now" ] ]

let private skinsManifest: ChildManifest =
  pageManifest "infinite-skins" [ pageKind "infinite-skins/audit" Shape.Call false [ "flags" ] ]

let private colourDesignerManifest: ChildManifest =
  pageManifest "colour-designer" [ pageKind "colour-designer/download" Shape.Signal false [] ]

let private byotManifest: ChildManifest =
  pageManifest "bring-your-own-tokens" [ pageKind "byot/audit" Shape.Call false [ "flags" ] ]

/// A 3D page's camera: the channels its drawing writes to its own scope store.
let private cameraManifest (id: string) : ChildManifest =
  pageManifest id [ pageKind (id + "/camera") Shape.Stream false [ "camera" ] ]

let private viewport3dManifest: ChildManifest =
  pageManifest "viewport-3d" [ pageKind "viewport-3d/live" Shape.Stream false [ "live" ] ]

let private linkedBrushingManifest: ChildManifest =
  pageManifest
    "linked-brushing"
    [ pageKind "linked-brushing/clear" Shape.Signal false []
      pageKind "linked-brushing/selections" Shape.Stream false [ "published" ] ]

let private undoGridManifest: ChildManifest =
  pageManifest
    "undo-grid"
    [ pageKind "undo-grid/publish" Shape.Signal false []
      pageKind "undo-grid/records" Shape.Stream false [ "record" ] ]

let private scenarioDeskManifest: ChildManifest =
  pageManifest
    "scenario-desk"
    [ pageKind "scenario-desk/copy" Shape.Signal false []
      pageKind "scenario-desk/stores" Shape.Stream false [ "read" ] ]

let private pandasManifest: ChildManifest =
  pageManifest "pandas" [ pageKind "pandas/run-cell" Shape.Stream false [ "progress"; "ok"; "err" ] ]

let private dragTheCurveManifest: ChildManifest =
  pageManifest
    "drag-the-curve"
    [ pageKind "drag-the-curve/write-knots" Shape.Signal false []
      pageKind "drag-the-curve/knots" Shape.Stream false [ "read" ] ]

let private navigatorManifest: ChildManifest =
  pageManifest "navigator" [ pageKind "navigator/outline" Shape.Signal false [] ]

/// Evaluation is a shell destination, not a gallery page, so its manifest is
/// registered beside the gallery's (`childManifests`) rather than in `pages`.
let private evaluationManifest: ChildManifest =
  pageManifest
    "evaluation"
    [ pageKind "evaluation/read-feed" Shape.Call true [ "read"; "failed" ]
      pageKind "evaluation/poll" Shape.Stream true [ "tick" ] ]

let private teleportManifest: ChildManifest =
  { Id = "teleport"
    Kinds =
      [ { Id = "fuaran-teleport/replace-hash"
          Shape = Shape.Signal
          Classes = Set.singleton Standard.Navigation
          Determinism = Set.empty
          Answers = FirstParty
          Replies = [] }
        { Id = "fuaran-teleport/open-window"
          Shape = Shape.Signal
          Classes = Set.singleton Standard.Navigation
          Determinism = Set.empty
          Answers = FirstParty
          Replies = [] }
        { Id = "fuaran-teleport/hop-back"
          Shape = Shape.Call
          Classes = Set.singleton Standard.Writes
          Determinism = Set.empty
          Answers = FirstParty
          Replies = [ "done" ] }
        { Id = "fuaran-teleport/close-self"
          Shape = Shape.Signal
          Classes = Set.singleton Standard.Navigation
          Determinism = Set.empty
          Answers = FirstParty
          Replies = [] }
        { Id = "fuaran-teleport/window-message"
          Shape = Shape.Stream
          Classes = Set.singleton Standard.Reads
          Determinism = Set.empty
          Answers = Untrusted "window.postMessage"
          Replies = [ "bundle" ] } ]
    Uses = Standard.kinds |> List.map _.Id }

let private gTheme = Some "Theming, layout & locale"
let private gControls = Some "Declarative controls"
let private gCharts = Some "Charts & interactive curves"
let private gGeo3d = Some "2D/3D geometry & physics"

/// The registry, in index order within each pillar.
let pages: Page list =
  [ // ── 1. The app is a value (10) ───────────────────────────────────────────
    page
      "teleport"
      "Teleport"
      Pillar.Value
      None
      false
      "Fill in an app on your laptop, scan a QR, keep going on your phone – mid-interaction."
      (child teleportManifest (fun () -> importValueDynamic Teleport.childBody))
    page
      "time-machine"
      "The Time Machine"
      Pillar.Value
      None
      true
      "Scrub the app's life like video, and fork any frame."
      (child (ChildManifest.usingHost "time-machine" []) (fun () -> importValueDynamic TimeMachine.childBody))
    page
      "notarised"
      "The Notarised Dashboard"
      Pillar.Value
      None
      false
      "Click any element for its provenance; try to tamper with history and watch the hash chain catch you."
      (child notarisedManifest (fun () -> importValueDynamic Notarised.childBody))
    page
      "git-for-interfaces"
      "Git for Interfaces"
      Pillar.Value
      None
      false
      "Two assistants edit one app on separate branches; a real three-way merge lands both – and you win the conflict."
      (child (ChildManifest.usingHost "git-for-interfaces" []) (fun () -> importValueDynamic GitForInterfaces.childBody))
    page
      "grep-apps"
      "Grep Your Apps"
      Pillar.Value
      None
      false
      "SQL a database of applications – the search results are the running apps, matched nodes glowing."
      (child (ChildManifest.usingHost "grep-apps" []) (fun () -> importValueDynamic GrepApps.childBody))
    page
      "what-if"
      "The What-If Machine"
      Pillar.Value
      None
      false
      "Branch a revenue plan with three-op deltas via TreeOpDiff: compare live assumption columns side by side and adopt a winner as the new baseline."
      (child (ChildManifest.usingHost "what-if" []) (fun () -> importValueDynamic WhatIf.childBody))
    page
      "counterfactual"
      "The Counterfactual Corner"
      Pillar.Value
      None
      false
      "Run isolated app variants side by side and fold adoptions back through the shipped DagReconcile merge engine – composing disjoint edits, deduplicating agreement, and surfacing real conflicts."
      (child (ChildManifest.usingHost "counterfactual" []) (fun () -> importValueDynamic Counterfactual.childBody))
    page
      "bazaar"
      "The Bazaar"
      Pillar.Value
      None
      false
      "Mount apps into a workspace out of a marketplace – each sandboxed, capability-gated, live; the composition is itself an app."
      (child (ChildManifest.usingHost "bazaar" []) (fun () -> importValueDynamic Bazaar.childBody))
    page
      "invoice"
      "The Invoice"
      Pillar.Value
      None
      false
      "A document that says which of its own parts are indivisible — and nothing at all about paper. Press print and four declarations take effect that were invisible a moment before."
      (child (ChildManifest.usingHost "invoice" []) (fun () -> importValueDynamic Invoice.childBody))
    page
      "roster"
      "The Roster Board"
      Pillar.Value
      None
      false
      "Two grids exchange rows because they name the same channel; a third, identical and adjacent, cannot — because adjacency is layout and the permission is a name. And the rows are yours to take away."
      (child (ChildManifest.usingHost "roster" []) (fun () -> importValueDynamic Roster.childBody))
    page
      "stored-page"
      "The Stored Page"
      Pillar.Value
      None
      false
      "A stored PageDocument rendered from a synthetic in-browser resolver: change selectors to re-resolve only the dependents, read the recomputed demanded document and refusal block, and verify the ECDSA P-256 signature in the browser."
      (child storedPageManifest (fun () -> importValueDynamic StoredPage.childBody))

    // ── 2. One wire, many worlds (7) ─────────────────────────────────────────
    page
      "rosetta"
      "Rosetta"
      Pillar.Wire
      None
      true
      "Nine host languages side by side – F#, C#, Visual Basic, TypeScript, Python, Go, Rust, Swift and Kotlin – the same bytes on the wire. See also: Attesor, the reverse direction."
      (child rosettaManifest (fun () -> importValueDynamic Rosetta.childBody))
    page
      "attesor"
      "Attesor"
      Pillar.Wire
      None
      false
      "The reverse of Rosetta: paste one wire and read it back as idiomatic source in all nine host languages – plus the app it renders. See also: Rosetta, the forward direction."
      (child attesorManifest (fun () -> importValueDynamic Attesor.childBody))
    page
      "versioning"
      "The Versioning Envelope"
      Pillar.Wire
      None
      false
      "One artefact, three schema versions – the old host degrades and preserves; a breaking version is refused, never mis-read."
      (child (ChildManifest.usingHost "versioning" []) (fun () -> importValueDynamic WireVersioning.childBody))
    page
      "degradation"
      "The Degradation Ladder"
      Pillar.Wire
      None
      false
      "Turn JavaScript off – nothing white-screens; the same tree degrades tier by tier, deterministic on the wire."
      (child degradationManifest (fun () -> importValueDynamic Degradation.childBody))
    page
      "send-me"
      "Send Me That App"
      Pillar.Wire
      None
      false
      "One artefact, three ways: a crawlable document, an email-safe digest, and the live app – zero forks."
      (child sendManifest (fun () -> importValueDynamic Send.childBody))
    page
      "relay"
      "The Relay"
      Pillar.Wire
      None
      false
      "One app crosses four runtimes – Python, TypeScript, .NET, server – and arrives with a verified, unbroken hash chain."
      (child relayManifest (fun () -> importValueDynamic Relay.childBody))
    page
      "go-sessions"
      "Go Sessions – bring your own server"
      Pillar.Wire
      None
      false
      "The same page, a new key: BYOK becomes BYOS. Play a recorded Go-server session with zero setup, or run one Go binary and drive the live session from the browser – validator reject and last-good-tree included."
      (child goSessionsManifest (fun () -> importValueDynamic GoSessions.childBody))

    // ── 3. The machine can see the UI (10) ───────────────────────────────────
    page
      "kintsugi"
      "Kintsugi"
      Pillar.Machine
      None
      true
      "Sabotage the interface; watch it get healed – from structure, not screenshots."
      (child kintsugiManifest (fun () -> importValueDynamic Kintsugi.childBody))
    page
      "blind-surveyor"
      "The Blind Surveyor"
      Pillar.Machine
      None
      false
      "Black out the screen; the machine still knows what overflows on a phone – layout is read, not looked at."
      (child blindSurveyorManifest (fun () -> importValueDynamic BlindSurveyor.childBody))
    page
      "unit-test"
      "Unit-Test Your UI"
      Pillar.Machine
      None
      false
      "Assertions run against the living UI in microseconds; restyle the whole app and they stay green – they test structure, not pixels."
      (child unitTestManifest (fun () -> importValueDynamic UnitTest.childBody))
    page
      "bouncer"
      "The Bouncer"
      Pillar.Machine
      None
      false
      "Try to make the interface do something malicious; watch every attempt bounce off the structural gate, with the reason shown."
      (child bouncerManifest (fun () -> importValueDynamic Bouncer.childBody))
    page
      "pattern-bank"
      "The Pattern Bank"
      Pillar.Machine
      None
      false
      "Describe the shape you want and a known-good app pattern resolves instantly – a real structural search, no model call, no server, zero latency."
      (child (ChildManifest.usingHost "pattern-bank" []) (fun () -> importValueDynamic PatternBank.childBody))
    page
      "typed-question"
      "The Typed Question"
      Pillar.Machine
      None
      false
      "An agent asks you a question as a live form – and gets back a typed, contract-checked answer, never prose. Try to cheat the contract; every trick is refused, with the reason."
      (child typedQuestionManifest (fun () -> importValueDynamic TypedQuestion.childBody))
    page
      "hand-on-the-wheel"
      "Hand on the Wheel"
      Pillar.Machine
      None
      false
      "A module declares which of its fields an agent may set – by name, each with a typed space – and the agent turns the knobs directly, never guessing at pixels. Out-of-range and undeclared names bounce, with the reason."
      (child (ChildManifest.usingHost "hand-on-the-wheel" []) (fun () -> importValueDynamic HandOnTheWheel.childBody))
    page
      "navigator"
      "The Navigator"
      Pillar.Machine
      None
      false
      "Edit a running app through its own wire format: walk it with a cursor, retitle a button, resize a heading, undo — and watch each action turn into the operation it actually is, in canonical bytes."
      (child navigatorManifest (fun () -> importValueDynamic Navigator.childBody))
    page
      "agent-readable"
      "The Agent-Readable Page"
      Pillar.Machine
      None
      false
      "A page that advertises its own natural-language affordances – the phrases it understands, the synonyms it resolves, the values it accepts – and a live pane showing exactly what a machine reading it gets back."
      (child agentReadableManifest (fun () -> importValueDynamic AgentReadable.childBody))
    page
      "embedded"
      "Embedded"
      Pillar.Machine
      None
      false
      "One guest document framed three times with three different relaxations, reporting on itself — watch the sandbox bite. An embed that asks for nothing gets nothing: the wire-cheapest document is the safest one."
      (child (ChildManifest.usingHost "embedded" []) (fun () -> importValueDynamic Embedded.childBody))
    page
      "bounded-programs"
      "Bounded Programs as Data"
      Pillar.Machine
      None
      false
      "Run a closure-free reactive program decoded straight from canonical wire JSON: step forward across Janus reversible branches, spend a finite 3-effect budget until Action.Require halts cleanly, hit InteractionBudget.MaxActions before a runaway cascade runs, and undo via Bennett traces."
      (child (ChildManifest.usingHost "bounded-programs" []) (fun () -> importValueDynamic BoundedPrograms.childBody))
    page
      "repair-bench"
      "The Repair Bench"
      Pillar.Machine
      None
      false
      "Strict decoding refuses malformed LLM JSON by default (Recovery.Off); deliberate JsonDecode.repair fixes bounded bracket defects with named RepairIds, renders the recovered tree live, and refuses ambiguous or out-of-catalogue inputs by name."
      (child (ChildManifest.usingHost "repair-bench" []) (fun () -> importValueDynamic RepairBench.childBody))
    page
      "egress-firewall"
      "The Egress Firewall"
      Pillar.Machine
      None
      false
      "Switch Fuaran's ambient default-deny EgressPolicy live and watch undeclared origins and mailto: links rewrite to about:blank#fuaran-egress-refused with host-only markers, while javascript: and protocol-relative payloads fail the scheme floor under every policy."
      (child (ChildManifest.usingHost "egress-firewall" []) (fun () -> importValueDynamic EgressFirewall.childBody))

    // ── 4. Intent, not implementation (14) ───────────────────────────────────
    page
      "infinite-skins"
      "Infinite Skins"
      Pillar.Intent
      gTheme
      false
      "One tree across five design systems, with a live contrast auditor."
      (child skinsManifest (fun () -> importValueDynamic Skins.childBody))
    page
      "design-independence"
      "Design Independence, Measured"
      Pillar.Intent
      gTheme
      false
      "Restyle the gallery from the Design Studio and watch four projections: the trees and the state hash the same, the design's own hashes move, and the painted page stays readable with nothing fetched."
      (child designIndependenceManifest (fun () -> importValueDynamic DesignIndependence.childBody))
    page
      "bring-your-own-tokens"
      "Bring Your Own Tokens"
      Pillar.Intent
      gTheme
      true
      "Paste the design tokens you already ship, bind them to roles, and see the bridge stylesheet, its coverage report and a sample app in your brand, contrast-audited live."
      (child byotManifest (fun () -> importValueDynamic BringYourOwnTokens.childBody))
    page
      "colour-designer"
      "Colour Designer Studio"
      Pillar.Intent
      gTheme
      false
      "Compile a ChromaticBrief against pure-data DesignLanguageSpec grammars into WCAG-solved CSS variables and DTCG ThemeManifest JSON in your browser — with Machado CVD simulation and 8! chart palette optimisation."
      (child colourDesignerManifest (fun () -> importValueDynamic ColourDesignerPage.childBody))
    page
      "every-screen"
      "Every Screen"
      Pillar.Intent
      gTheme
      false
      "One tree at phone, tablet, and desktop – reflowing itself, with zero media queries written."
      (child everyScreenManifest (fun () -> importValueDynamic Responsive.childBody))
    page
      "locale-lens"
      "The Locale Lens"
      Pillar.Intent
      gTheme
      false
      "One instant – a single epoch number on the wire – rendered in New York, Cairo, Tokyo and Bangkok at once: different words, orders, digits, even different years. The data never changes; the renderer owns the locale."
      (child localeLensManifest (fun () -> importValueDynamic LocaleLens.childBody))
    page
      "bidi"
      "Right to Left"
      Pillar.Intent
      gTheme
      false
      "An Arabic invoice with an English reference on it. The bidirectional algorithm gets almost all of it right unaided — and exactly one thing wrong, every time, which one slot on one node fixes."
      (child (ChildManifest.usingHost "bidi" []) (fun () -> importValueDynamic Bidi.childBody))
    page
      "briefing"
      "The Briefing"
      Pillar.Intent
      gControls
      false
      "Play it or read it — it is one node either way. Captions, subtitles, chapter marks and the full transcript all ride the same media element, so the words are on the wire whether or not anyone presses play."
      (child briefingManifest (fun () -> importValueDynamic Briefing.childBody))
    page
      "catalog"
      "The Catalogue"
      Pillar.Intent
      gControls
      false
      "A carousel from one number on the wire. Swipe, arrow keys, pause on hover and a one-way stop the moment you take control — none of which the document says, and all of which it gets."
      (child catalogManifest (fun () -> importValueDynamic Catalog.childBody))
    page
      "outline"
      "The Outline"
      Pillar.Intent
      gControls
      false
      "A hierarchy that is ONE tab stop and six keys — beside the disclosure composition it is not, so you can feel the difference that made it a kind rather than read about it."
      (child (ChildManifest.usingHost "outline" []) (fun () -> importValueDynamic Outline.childBody))
    page
      "situation-room"
      "The Situation Room"
      Pillar.Intent
      gControls
      false
      "Eleven payment numbers, eleven definitions two teams have argued about, none of which fits in a label — so each one carries its own hint, on the node, on the wire, and in the accessibility tree."
      (child situationManifest (fun () -> importValueDynamic Situation.childBody))
    page
      "handover"
      "The Handover"
      Pillar.Intent
      gControls
      false
      "Edit a field, press copy, and get what you are LOOKING at — because the payload is a binding that resolves when you press it. Beside it, the literal that hands you yesterday's value."
      (child handoverManifest (fun () -> importValueDynamic Handover.childBody))
    page
      "attach"
      "The Attachment"
      Pillar.Intent
      gControls
      false
      "One file control four ways — drop, paste, camera, microphone — each an independent declaration, all off by default. Plus one that names a destination this host cannot serve, and refuses rather than pretends."
      (child attachManifest (fun () -> importValueDynamic Attach.childBody))
    page
      "intake"
      "The Intake Form"
      Pillar.Intent
      gControls
      false
      "A closed list you can type into, an open one you can add to, several values in one control, a bounded rating and a colour — the ordinary form a model reaches for, which until this release it had to fake four times over."
      (child (ChildManifest.usingHost "intake" []) (fun () -> importValueDynamic Intake.childBody))

    // ── 5. Compute as data (8) ───────────────────────────────────────────────
    page
      "living-sheet"
      "The Living Sheet"
      Pillar.Compute
      None
      false
      "Every number is computed live by a transform pipeline that is itself data on the wire – edit an input, watch it recompute; open the wire, the formulas are right there."
      (child (ChildManifest.usingHost "living-sheet" []) (fun () -> importValueDynamic LivingSheet.childBody))
    page
      "show-your-working"
      "Show Your Working"
      Pillar.Compute
      None
      true
      "Click any number on a dashboard and step through how it was computed: each step by name, the columns it leaves and the table after it, ending on the number you clicked. The computation travelled with the view."
      (child (ChildManifest.usingHost "show-your-working" []) (fun () -> importValueDynamic ShowYourWorking.childBody))
    page
      "scenario-desk"
      "The Scenario Desk"
      Pillar.Compute
      None
      false
      "Move a parameter and watch two scenarios of one plan diverge line by line, with the sites that read it named. Then sort and filter the table and copy the view as one pipeline: pasted back, it gives the same rows, byte for byte."
      (child scenarioDeskManifest (fun () -> importValueDynamic ScenarioDesk.childBody))
    page
      "pivot-sandbox"
      "The Pivot Sandbox"
      Pillar.Compute
      None
      false
      "Build a pivot, a derived column or a running total out of steps that are data, watch it compute in your browser, then add a runaway and watch the renderer refuse it before it runs."
      (child (ChildManifest.usingHost "pivot-sandbox" []) (fun () -> importValueDynamic PivotSandbox.childBody))
    page
      "linked-brushing"
      "Linked Brushing"
      Pillar.Compute
      None
      false
      "Click a bar and every view filters. No view is told about another: each declares a filter on what the other chart publishes, and the renderer does the rest."
      (child linkedBrushingManifest (fun () -> importValueDynamic LinkedBrushing.childBody))
    page
      "undo-grid"
      "The Undo Grid"
      Pillar.Compute
      None
      false
      "Edit a grid, undo it and replay the history. The page has no undo code: every edit is an op, and undo, redo and the replayable record come from the published edit log."
      (child undoGridManifest (fun () -> importValueDynamic UndoGrid.childBody))
    page
      "typed-refusal"
      "The Typed Refusal"
      Pillar.Compute
      None
      false
      "Break a chart's binding and get a refusal naming the slot, the code and the columns that do exist, instead of a blank chart."
      (child (ChildManifest.usingHost "typed-refusal" []) (fun () -> importValueDynamic TypedRefusal.childBody))
    page
      "pandas"
      "The Pandas Dashboard"
      Pillar.Compute
      None
      false
      "Four lines of Python in the browser – real pandas – and a serverless interactive dashboard appears, patched by ops on re-run."
      (child pandasManifest (fun () -> importValueDynamic Pandas.childBody))
    page
      "seeded-reproducibility"
      "Seeded Reproducibility Lab"
      Pillar.Compute
      None
      false
      "K-means++ clustering, bootstrap percentile intervals, SplitMix64 streams, and Normal/Chi-Square/Fisher-F quantiles — all replayed byte for byte from one declared integer seed, with a live SHA-256 fingerprint and typed k > rows refusal."
      (child (ChildManifest.usingHost "seeded-reproducibility" []) (fun () ->
        importValueDynamic SeededReproducibility.childBody))
    page
      "solver-and-units-bench"
      "The Solver & Units Bench"
      Pillar.Compute
      None
      false
      "Watch Root.bisect, Root.bracketedNewton and Minimise.goldenSection narrow brackets live on a pure Drawing with explicit StoppingRule attribution and typed refusals — beside DataFrame dimensional unit checking and exact base-10 Decimal arithmetic."
      (child (ChildManifest.usingHost "solver-and-units-bench" []) (fun () ->
        importValueDynamic SolverAndUnitsBench.childBody))
    page
      "git-for-pipelines"
      "Git for Pipelines"
      Pillar.Compute
      None
      false
      "Lift a dataframe pipeline into an id-addressed PipelineTree: edit steps by structural ops, watch the static schema walk refuse a broken reorder as UnknownColumn before evaluation, diff branches with PipelineTree.derive, and replay the SHA-256 OpStream from empty."
      (child (ChildManifest.usingHost "git-for-pipelines" []) (fun () -> importValueDynamic GitForPipelines.childBody))

    // ── 6. Visualisation, geometry & 3D (11) ─────────────────────────────────
    page
      "chart-as-data"
      "Chart-as-data"
      Pillar.Visual
      gCharts
      false
      "A chart is usually an opaque PNG. Here an editable DataFrame drives composed dual-axis Actual/Comparison/Forecast bars + a Secondary margin-% line, 100%-share stacks, and FactField provenance on a SHA-256 op-stream."
      (child (ChildManifest.usingHost "chart-as-data" []) (fun () -> importValueDynamic Charts.childBody))
    page
      "drag-the-curve"
      "The Curve You Can Drag"
      Pillar.Visual
      gCharts
      false
      "Drag the points of a response curve and watch a table, a chart and a total re-score as they move. The knots are one value the pipeline reads by name, exact at every knot and shown as the bytes the control wrote."
      (child dragTheCurveManifest (fun () -> importValueDynamic DragTheCurve.childBody))
    page
      "chart-atlas"
      "The Chart Atlas"
      Pillar.Visual
      gCharts
      false
      "All thirteen pure-SVG ChartKinds — Bar, Line, Area, Scatter, Pie, Donut, Histogram, BoxPlot, RangeBar, Treemap, Sankey, Choropleth, and Heatmap — with FitData/Log10 scales, EndsWithSeries labels, and live ChartLayoutDiagnostics."
      (child (ChildManifest.usingHost "chart-atlas" []) (fun () -> importValueDynamic ChartAtlas.childBody))
    page
      "chart-handles"
      "Draggable Chart Handles"
      Pillar.Visual
      gCharts
      false
      "Drag Forecast bar caps, logarithmic SLA threshold lines, and dated cutover markers directly on the chart: ChartSpec.Handles writes plain numbers and ISO dates to StateStore in lockstep with paired sliders and Transform tables."
      (child (ChildManifest.usingHost "chart-handles" []) (fun () -> importValueDynamic ChartHandles.childBody))
    page
      "chart-explorer"
      "Zoom, Brush & High-Density Canvas"
      Pillar.Visual
      gCharts
      false
      "Share one '{ from, to }' key across a DateTimeRange picker and a ShowNavigator chart, cross-filter tables from BrushStateKey via paramField, and compare a 5,400-point Instant <canvas> stream against Lttb and EnvelopeBin."
      (child (ChildManifest.usingHost "chart-explorer" []) (fun () -> importValueDynamic ChartExplorer.childBody))
    page
      "geometry"
      "Drag the Points"
      Pillar.Visual
      gGeo3d
      false
      "Conformal geometric algebra in your browser: drag the points – the circle through three is one outer product, the inside-or-outside sign for a fourth one more, and the Voronoi cells of all seven that same test over every triple, bit for bit the published answers."
      (child geometryManifest (fun () -> importValueDynamic Geometry.childBody))
    page
      "viewport-3d"
      "3D Viewport & Handles"
      Pillar.Visual
      gGeo3d
      false
      "Domain-neutral 3D CAD preview rendered as typed data: orbit, Shift+drag pan, zoom, and switch Perspective/Orthographic on a braced portal frame in Fuaran.UI.Drawing3D while dragging linked 2D elevation handles reshapes the 3D structure live."
      (child viewport3dManifest (fun () -> importValueDynamic Viewport3D.childBody))
    page
      "magnetic-bivector"
      "The Magnetic Bivector"
      Pillar.Visual
      gGeo3d
      false
      "A 3D magnetic field is an oriented plane, not an arrow: Lorentz force is one left contraction (v ⌋ B), helical motion is a conformal Motor, mirror parity needs no pseudovector hack, and twelve screw steps compact to one on a SHA-256 op stream."
      (child (cameraManifest "magnetic-bivector") (fun () -> importValueDynamic MagneticBivector.childBody))
    page
      "method-of-images"
      "Method of Images"
      Pillar.Visual
      gGeo3d
      true
      "Kelvin's electrostatic image charge in a grounded conducting sphere as one conformal sandwich product s X̂ s⁻¹: points map to image charges, lines to circles through the centre, and planes to tangent spheres, over a hash-chained GeometricAlgebraOps stream."
      (child (cameraManifest "method-of-images") (fun () -> importValueDynamic MethodOfImages.childBody))
    page
      "wavefront-trilateration"
      "Wavefront Trilateration"
      Pillar.Visual
      gGeo3d
      false
      "Three 3D expanding spherical wavefronts: Sphere.meet yields the pairwise circle, Blade.meet yields the three-way point pair, and out-of-range signals classify cleanly as Imaginary with zero NaNs — dilated and rewound on a hash-chained GeometricAlgebraOps stream."
      (child (cameraManifest "wavefront-trilateration") (fun () -> importValueDynamic WavefrontTrilateration.childBody))
    page
      "charts-3d"
      "Three-Axis Charts"
      Pillar.Visual
      gGeo3d
      false
      "Response surfaces, 4D point clouds with floor stems, and signed-distance cross-sections with marched d = 0 zero-contours — lowered by Fuaran.UI.Charts3D into pure inline SVG Drawing nodes with orbit turning and zero WebGL."
      (child (cameraManifest "charts-3d") (fun () -> importValueDynamic Charts3DPage.childBody)) ]

let pagesInPillar (p: Pillar) : Page list =
  pages |> List.filter (fun d -> d.Pillar = p)

let pageCountInPillar (p: Pillar) : int = pagesInPillar p |> List.length

/// Group pages within a pillar by their optional `Group` heading while
/// preserving first-seen group order and per-group exhibit order.
let groupedPagesInPillar (p: Pillar) : (string option * Page list) list =
  let list = pagesInPillar p

  let groupOrder = list |> List.map _.Group |> List.distinct

  groupOrder
  |> List.map (fun grp -> grp, list |> List.filter (fun d -> d.Group = grp))

/// One flagship exhibit per pillar in canonical pillar order for the landing tour.
let featuredPages: Page list =
  allPillars |> List.choose (fun p -> pagesInPillar p |> List.tryFind _.Featured)

let pageById (id: string) : Page option =
  pages |> List.tryFind (fun d -> d.Id = id)

/// Manifests for all pure-Fuaran MVU child exhibits registered in `pages`.
let childManifests: ChildManifest list =
  (pages
   |> List.map (fun d ->
     match d.Target with
     | PageTarget.Child(m, _) -> m))
  @ [ evaluationManifest; contactManifest ]

/// A page's own egress declaration, laid by the shell over its render policy
/// only while that page is the route (see `Exhibit.sameHostEmbed`): a child is
/// drawn under its host's policy and cannot widen it itself.
let pageEgress
  (id: string)
  : (Fuaran.UI.Renderer.Sanitize.EgressPolicy -> Fuaran.UI.Renderer.Sanitize.EgressPolicy) option =
  match id with
  | "embedded" -> Some Exhibit.sameHostEmbed
  // The mailing-list provider Contact's subscribe link names (its `subscribeUrl`),
  // for hyperlinks only. Named here rather than read from the page so the page's
  // chunk stays out of the landing bundle.
  | "contact" ->
    Some(
      Fuaran.UI.Renderer.Sanitize.allowOrigin
        (Fuaran.UI.Renderer.Sanitize.EgressOrigin.ExactHost "buttondown.com")
        [ Fuaran.UI.Renderer.Sanitize.EgressClass.Hyperlink ]
    )
  | _ -> None

/// A page's own derivation disclosure, laid by the shell over its render policy
/// only while that page is the route: Show Your Working's headline figures carry
/// the renderer's "How this was computed" (`RenderPolicy.DerivationTrace`).
let pageDerivationTrace (id: string) : Fuaran.UI.Renderer.DerivationTracePolicy option =
  match id with
  | "show-your-working" -> Some(Fuaran.UI.Renderer.DerivationTracePolicy.Show Exhibit.derivationRowLimit)
  | _ -> None

/// The evaluation destination, a pure-Fuaran MVU child outside the pillar index.
let loadEvaluation () : JS.Promise<ChildBody<string, TreeView<obj>>> = importValueDynamic Evaluation.childBody

/// The evaluation destination's routing target.
let evaluationTarget: PageTarget =
  PageTarget.Child(evaluationManifest, loadEvaluation)

/// The contact destination, a pure-Fuaran MVU child outside the pillar index.
let private loadContact () : JS.Promise<ChildBody<string, TreeView<obj>>> = importValueDynamic Contact.childBody

/// The contact destination's routing target.
let contactTarget: PageTarget = PageTarget.Child(contactManifest, loadContact)

/// Lazy `ChildBody` loader for a pure-Fuaran MVU child exhibit by id.
let tryChildLoader (id: string) : (unit -> JS.Promise<ChildBody<string, TreeView<obj>>>) option =
  match id with
  | "evaluation" -> Some loadEvaluation
  | "contact" -> Some loadContact
  | _ ->
    pageById id
    |> Option.map (fun d ->
      match d.Target with
      | PageTarget.Child(_, loadBody) -> loadBody)
