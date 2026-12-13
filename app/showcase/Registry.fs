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
open Feliz
open Fuaran.Showcase.Pillars

/// One page's entry. `Wow` is the one-line promise its index card makes;
/// `Group` optionally clusters related exhibits inside a pillar page;
/// `Featured` selects one flagship exhibit per pillar for the landing tour;
/// `Load` fetches the page's chunk and yields the page.
type Page =
  { Id: string
    Title: string
    Pillar: Pillar
    Group: string option
    Featured: bool
    Wow: string
    Load: unit -> JS.Promise<ReactElement> }

let private page
  (id: string)
  (title: string)
  (pillar: Pillar)
  (group: string option)
  (featured: bool)
  (wow: string)
  (load: unit -> JS.Promise<ReactElement>)
  : Page =
  { Id = id
    Title = title
    Pillar = pillar
    Group = group
    Featured = featured
    Wow = wow
    Load = load }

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
      (fun () -> importValueDynamic Teleport.page)
    page
      "time-machine"
      "The Time Machine"
      Pillar.Value
      None
      true
      "Scrub the app's life like video, and fork any frame."
      (fun () -> importValueDynamic TimeMachine.page)
    page
      "notarised"
      "The Notarised Dashboard"
      Pillar.Value
      None
      false
      "Click any element for its provenance; try to tamper with history and watch the hash chain catch you."
      (fun () -> importValueDynamic Notarised.page)
    page
      "git-for-interfaces"
      "Git for Interfaces"
      Pillar.Value
      None
      false
      "Two assistants edit one app on separate branches; a real three-way merge lands both – and you win the conflict."
      (fun () -> importValueDynamic GitForInterfaces.page)
    page
      "grep-apps"
      "Grep Your Apps"
      Pillar.Value
      None
      false
      "SQL a database of applications – the search results are the running apps, matched nodes glowing."
      (fun () -> importValueDynamic GrepApps.page)
    page
      "what-if"
      "The What-If Machine"
      Pillar.Value
      None
      false
      "Branch a revenue plan with three-op deltas via TreeOpDiff: compare live assumption columns side by side and adopt a winner as the new baseline."
      (fun () -> importValueDynamic WhatIf.page)
    page
      "counterfactual"
      "The Counterfactual Corner"
      Pillar.Value
      None
      false
      "Run isolated app variants side by side and fold adoptions back through the shipped DagReconcile merge engine – composing disjoint edits, deduplicating agreement, and surfacing real conflicts."
      (fun () -> importValueDynamic Counterfactual.page)
    page
      "bazaar"
      "The Bazaar"
      Pillar.Value
      None
      false
      "Mount apps into a workspace out of a marketplace – each sandboxed, capability-gated, live; the composition is itself an app."
      (fun () -> importValueDynamic Bazaar.page)
    page
      "invoice"
      "The Invoice"
      Pillar.Value
      None
      false
      "A document that says which of its own parts are indivisible — and nothing at all about paper. Press print and four declarations take effect that were invisible a moment before."
      (fun () -> importValueDynamic Invoice.page)
    page
      "roster"
      "The Roster Board"
      Pillar.Value
      None
      false
      "Two grids exchange rows because they name the same channel; a third, identical and adjacent, cannot — because adjacency is layout and the permission is a name. And the rows are yours to take away."
      (fun () -> importValueDynamic Roster.page)

    // ── 2. One wire, many worlds (7) ─────────────────────────────────────────
    page
      "rosetta"
      "Rosetta"
      Pillar.Wire
      None
      true
      "Nine host languages side by side – F#, C#, Visual Basic, TypeScript, Python, Go, Rust, Swift and Kotlin – the same bytes on the wire. See also: Attesor, the reverse direction."
      (fun () -> importValueDynamic Rosetta.page)
    page
      "attesor"
      "Attesor"
      Pillar.Wire
      None
      false
      "The reverse of Rosetta: paste one wire and read it back as idiomatic source in all nine host languages – plus the app it renders. See also: Rosetta, the forward direction."
      (fun () -> importValueDynamic Attesor.page)
    page
      "versioning"
      "The Versioning Envelope"
      Pillar.Wire
      None
      false
      "One artefact, three schema versions – the old host degrades and preserves; a breaking version is refused, never mis-read."
      (fun () -> importValueDynamic WireVersioning.page)
    page
      "degradation"
      "The Degradation Ladder"
      Pillar.Wire
      None
      false
      "Turn JavaScript off – nothing white-screens; the same tree degrades tier by tier, deterministic on the wire."
      (fun () -> importValueDynamic Degradation.page)
    page
      "send-me"
      "Send Me That App"
      Pillar.Wire
      None
      false
      "One artefact, three ways: a crawlable document, an email-safe digest, and the live app – zero forks."
      (fun () -> importValueDynamic Send.page)
    page
      "relay"
      "The Relay"
      Pillar.Wire
      None
      false
      "One app crosses four runtimes – Python, TypeScript, .NET, server – and arrives with a verified, unbroken hash chain."
      (fun () -> importValueDynamic Relay.page)
    page
      "go-sessions"
      "Go Sessions – bring your own server"
      Pillar.Wire
      None
      false
      "The same page, a new key: BYOK becomes BYOS. Play a recorded Go-server session with zero setup, or run one Go binary and drive the live session from the browser – validator reject and last-good-tree included."
      (fun () -> importValueDynamic GoSessions.page)

    // ── 3. The machine can see the UI (10) ───────────────────────────────────
    page
      "kintsugi"
      "Kintsugi"
      Pillar.Machine
      None
      true
      "Sabotage the interface; watch it get healed – from structure, not screenshots."
      (fun () -> importValueDynamic Kintsugi.page)
    page
      "blind-surveyor"
      "The Blind Surveyor"
      Pillar.Machine
      None
      false
      "Black out the screen; the machine still knows what overflows on a phone – layout is read, not looked at."
      (fun () -> importValueDynamic BlindSurveyor.page)
    page
      "unit-test"
      "Unit-Test Your UI"
      Pillar.Machine
      None
      false
      "Assertions run against the living UI in microseconds; restyle the whole app and they stay green – they test structure, not pixels."
      (fun () -> importValueDynamic UnitTest.page)
    page
      "bouncer"
      "The Bouncer"
      Pillar.Machine
      None
      false
      "Try to make the interface do something malicious; watch every attempt bounce off the structural gate, with the reason shown."
      (fun () -> importValueDynamic Bouncer.page)
    page
      "pattern-bank"
      "The Pattern Bank"
      Pillar.Machine
      None
      false
      "Describe the shape you want and a known-good app pattern resolves instantly – a real structural search, no model call, no server, zero latency."
      (fun () -> importValueDynamic PatternBank.page)
    page
      "typed-question"
      "The Typed Question"
      Pillar.Machine
      None
      false
      "An agent asks you a question as a live form – and gets back a typed, contract-checked answer, never prose. Try to cheat the contract; every trick is refused, with the reason."
      (fun () -> importValueDynamic TypedQuestion.page)
    page
      "hand-on-the-wheel"
      "Hand on the Wheel"
      Pillar.Machine
      None
      false
      "A module declares which of its fields an agent may set – by name, each with a typed space – and the agent turns the knobs directly, never guessing at pixels. Out-of-range and undeclared names bounce, with the reason."
      (fun () -> importValueDynamic HandOnTheWheel.page)
    page
      "navigator"
      "The Navigator"
      Pillar.Machine
      None
      false
      "Edit a running app through its own wire format: walk it with a cursor, retitle a button, resize a heading, undo — and watch each action turn into the operation it actually is, in canonical bytes."
      (fun () -> importValueDynamic Navigator.page)
    page
      "agent-readable"
      "The Agent-Readable Page"
      Pillar.Machine
      None
      false
      "A page that advertises its own natural-language affordances – the phrases it understands, the synonyms it resolves, the values it accepts – and a live pane showing exactly what a machine reading it gets back."
      (fun () -> importValueDynamic AgentReadable.page)
    page
      "embedded"
      "Embedded"
      Pillar.Machine
      None
      false
      "One guest document framed three times with three different relaxations, reporting on itself — watch the sandbox bite. An embed that asks for nothing gets nothing: the wire-cheapest document is the safest one."
      (fun () -> importValueDynamic Embedded.page)
    page
      "bounded-programs"
      "Bounded Programs as Data"
      Pillar.Machine
      None
      false
      "Run a closure-free reactive program decoded straight from canonical wire JSON: step forward across Janus reversible branches, spend a finite 3-effect budget until Action.Require halts cleanly, hit InteractionBudget.MaxActions before a runaway cascade runs, and undo via Bennett traces."
      (fun () -> importValueDynamic BoundedPrograms.page)
    page
      "repair-bench"
      "The Repair Bench"
      Pillar.Machine
      None
      false
      "Strict decoding refuses malformed LLM JSON by default (Recovery.Off); deliberate JsonDecode.repair fixes bounded bracket defects with named RepairIds, renders the recovered tree live, and refuses ambiguous or out-of-catalogue inputs by name."
      (fun () -> importValueDynamic RepairBench.page)
    page
      "egress-firewall"
      "The Egress Firewall"
      Pillar.Machine
      None
      false
      "Switch Fuaran's ambient default-deny EgressPolicy live and watch undeclared origins and mailto: links rewrite to about:blank#fuaran-egress-refused with host-only markers, while javascript: and protocol-relative payloads fail the scheme floor under every policy."
      (fun () -> importValueDynamic EgressFirewall.page)

    // ── 4. Intent, not implementation (13) ───────────────────────────────────
    page
      "infinite-skins"
      "Infinite Skins"
      Pillar.Intent
      gTheme
      false
      "One tree across five design systems, with a live contrast auditor."
      (fun () -> importValueDynamic Skins.page)
    page
      "bring-your-own-tokens"
      "Bring Your Own Tokens"
      Pillar.Intent
      gTheme
      true
      "Paste the design tokens you already ship, bind them to roles, and see the bridge stylesheet, its coverage report and a sample app in your brand, contrast-audited live."
      (fun () -> importValueDynamic BringYourOwnTokens.page)
    page
      "colour-designer"
      "Colour Designer Studio"
      Pillar.Intent
      gTheme
      false
      "Compile a ChromaticBrief against pure-data DesignLanguageSpec grammars into WCAG-solved CSS variables and DTCG ThemeManifest JSON in your browser — with Machado CVD simulation and 8! chart palette optimisation."
      (fun () -> importValueDynamic ColourDesignerPage.page)
    page
      "every-screen"
      "Every Screen"
      Pillar.Intent
      gTheme
      false
      "One tree at phone, tablet, and desktop – reflowing itself, with zero media queries written."
      (fun () -> importValueDynamic Responsive.page)
    page
      "locale-lens"
      "The Locale Lens"
      Pillar.Intent
      gTheme
      false
      "One instant – a single epoch number on the wire – rendered in New York, Cairo, Tokyo and Bangkok at once: different words, orders, digits, even different years. The data never changes; the renderer owns the locale."
      (fun () -> importValueDynamic LocaleLens.page)
    page
      "bidi"
      "Right to Left"
      Pillar.Intent
      gTheme
      false
      "An Arabic invoice with an English reference on it. The bidirectional algorithm gets almost all of it right unaided — and exactly one thing wrong, every time, which one slot on one node fixes."
      (fun () -> importValueDynamic Bidi.page)
    page
      "briefing"
      "The Briefing"
      Pillar.Intent
      gControls
      false
      "Play it or read it — it is one node either way. Captions, subtitles, chapter marks and the full transcript all ride the same media element, so the words are on the wire whether or not anyone presses play."
      (fun () -> importValueDynamic Briefing.page)
    page
      "catalog"
      "The Catalogue"
      Pillar.Intent
      gControls
      false
      "A carousel from one number on the wire. Swipe, arrow keys, pause on hover and a one-way stop the moment you take control — none of which the document says, and all of which it gets."
      (fun () -> importValueDynamic Catalog.page)
    page
      "outline"
      "The Outline"
      Pillar.Intent
      gControls
      false
      "A hierarchy that is ONE tab stop and six keys — beside the disclosure composition it is not, so you can feel the difference that made it a kind rather than read about it."
      (fun () -> importValueDynamic Outline.page)
    page
      "situation-room"
      "The Situation Room"
      Pillar.Intent
      gControls
      false
      "Eleven payment numbers, eleven definitions two teams have argued about, none of which fits in a label — so each one carries its own hint, on the node, on the wire, and in the accessibility tree."
      (fun () -> importValueDynamic Situation.page)
    page
      "handover"
      "The Handover"
      Pillar.Intent
      gControls
      false
      "Edit a field, press copy, and get what you are LOOKING at — because the payload is a binding that resolves when you press it. Beside it, the literal that hands you yesterday's value."
      (fun () -> importValueDynamic Handover.page)
    page
      "attach"
      "The Attachment"
      Pillar.Intent
      gControls
      false
      "One file control four ways — drop, paste, camera, microphone — each an independent declaration, all off by default. Plus one that names a destination this host cannot serve, and refuses rather than pretends."
      (fun () -> importValueDynamic Attach.page)
    page
      "intake"
      "The Intake Form"
      Pillar.Intent
      gControls
      false
      "A closed list you can type into, an open one you can add to, several values in one control, a bounded rating and a colour — the ordinary form a model reaches for, which until this release it had to fake four times over."
      (fun () -> importValueDynamic Intake.page)

    // ── 5. Compute as data (8) ───────────────────────────────────────────────
    page
      "living-sheet"
      "The Living Sheet"
      Pillar.Compute
      None
      false
      "Every number is computed live by a transform pipeline that is itself data on the wire – edit an input, watch it recompute; open the wire, the formulas are right there."
      (fun () -> importValueDynamic LivingSheet.page)
    page
      "show-your-working"
      "Show Your Working"
      Pillar.Compute
      None
      true
      "Click any number on a dashboard and step through how it was computed: each step by name, the columns it leaves and the table after it, ending on the number you clicked. The computation travelled with the view."
      (fun () -> importValueDynamic ShowYourWorking.page)
    page
      "scenario-desk"
      "The Scenario Desk"
      Pillar.Compute
      None
      false
      "Move a parameter and watch two scenarios of one plan diverge line by line, with the sites that read it named. Then sort and filter the table and copy the view as one pipeline: pasted back, it gives the same rows, byte for byte."
      (fun () -> importValueDynamic ScenarioDesk.page)
    page
      "pivot-sandbox"
      "The Pivot Sandbox"
      Pillar.Compute
      None
      false
      "Build a pivot, a derived column or a running total out of steps that are data, watch it compute in your browser, then add a runaway and watch the renderer refuse it before it runs."
      (fun () -> importValueDynamic PivotSandbox.page)
    page
      "linked-brushing"
      "Linked Brushing"
      Pillar.Compute
      None
      false
      "Click a bar and every view filters. No view is told about another: each declares a filter on what the other chart publishes, and the renderer does the rest."
      (fun () -> importValueDynamic LinkedBrushing.page)
    page
      "undo-grid"
      "The Undo Grid"
      Pillar.Compute
      None
      false
      "Edit a grid, undo it and replay the history. The page has no undo code: every edit is an op, and undo, redo and the replayable record come from the published edit log."
      (fun () -> importValueDynamic UndoGrid.page)
    page
      "typed-refusal"
      "The Typed Refusal"
      Pillar.Compute
      None
      false
      "Break a chart's binding and get a refusal naming the slot, the code and the columns that do exist, instead of a blank chart."
      (fun () -> importValueDynamic TypedRefusal.page)
    page
      "pandas"
      "The Pandas Dashboard"
      Pillar.Compute
      None
      false
      "Four lines of Python in the browser – real pandas – and a serverless interactive dashboard appears, patched by ops on re-run."
      (fun () -> importValueDynamic Pandas.page)
    page
      "seeded-reproducibility"
      "Seeded Reproducibility Lab"
      Pillar.Compute
      None
      false
      "K-means++ clustering, bootstrap percentile intervals, SplitMix64 streams, and Normal/Chi-Square/Fisher-F quantiles — all replayed byte for byte from one declared integer seed, with a live SHA-256 fingerprint and typed k > rows refusal."
      (fun () -> importValueDynamic SeededReproducibility.page)
    page
      "solver-and-units-bench"
      "The Solver & Units Bench"
      Pillar.Compute
      None
      false
      "Watch Root.bisect, Root.bracketedNewton and Minimise.goldenSection narrow brackets live on a pure Drawing with explicit StoppingRule attribution and typed refusals — beside DataFrame dimensional unit checking and exact base-10 Decimal arithmetic."
      (fun () -> importValueDynamic SolverAndUnitsBench.page)
    page
      "git-for-pipelines"
      "Git for Pipelines"
      Pillar.Compute
      None
      false
      "Lift a dataframe pipeline into an id-addressed PipelineTree: edit steps by structural ops, watch the static schema walk refuse a broken reorder as UnknownColumn before evaluation, diff branches with PipelineTree.derive, and replay the SHA-256 OpStream from empty."
      (fun () -> importValueDynamic GitForPipelines.page)

    // ── 6. Visualisation, geometry & 3D (6) ──────────────────────────────────
    page
      "chart-as-data"
      "Chart-as-data"
      Pillar.Visual
      gCharts
      false
      "A chart is usually an opaque PNG. Here it is data – rendered as inline SVG with no charting library, and so notarisable, diffable, portable, and interactive."
      (fun () -> importValueDynamic Charts.page)
    page
      "drag-the-curve"
      "The Curve You Can Drag"
      Pillar.Visual
      gCharts
      false
      "Drag the points of a response curve and watch a table, a chart and a total re-score as they move. The knots are one value the pipeline reads by name, exact at every knot and shown as the bytes the control wrote."
      (fun () -> importValueDynamic DragTheCurve.page)
    page
      "chart-atlas"
      "The Chart Atlas"
      Pillar.Visual
      gCharts
      false
      "All six pure-SVG chart kinds — Bar, Line, Area, Scatter, Pie, and Heatmap — over one clean-grid dataset with zero charting libraries: toggle stacking, sort order, temporal ISO-date scales, legend edges, and binned diverging/sequential heatmap ramps live."
      (fun () -> importValueDynamic ChartAtlas.page)
    page
      "geometry"
      "Drag the Points"
      Pillar.Visual
      gGeo3d
      false
      "Conformal geometric algebra in your browser: drag the points – the circle through three is one outer product, the inside-or-outside sign for a fourth one more, and the Voronoi cells of all seven that same test over every triple, bit for bit the published answers."
      (fun () -> importValueDynamic Geometry.page)
    page
      "viewport-3d"
      "3D Viewport & Handles"
      Pillar.Visual
      gGeo3d
      false
      "Domain-neutral 3D CAD preview rendered as typed data: orbit, Shift+drag pan, zoom, and switch Perspective/Orthographic on a braced portal frame in Fuaran.UI.Drawing3D while dragging linked 2D elevation handles reshapes the 3D structure live."
      (fun () -> importValueDynamic Viewport3D.page)
    page
      "magnetic-bivector"
      "The Magnetic Bivector"
      Pillar.Visual
      gGeo3d
      false
      "A 3D magnetic field is an oriented plane, not an arrow: Lorentz force is one left contraction (v ⌋ B), helical motion is a conformal Motor, mirror parity needs no pseudovector hack, and twelve screw steps compact to one on a SHA-256 op stream."
      (fun () -> importValueDynamic MagneticBivector.page)
    page
      "method-of-images"
      "Method of Images"
      Pillar.Visual
      gGeo3d
      true
      "Kelvin's electrostatic image charge in a grounded conducting sphere as one conformal sandwich product s X̂ s⁻¹: points map to image charges, lines to circles through the centre, and planes to tangent spheres, over a hash-chained GeometricAlgebraOps stream."
      (fun () -> importValueDynamic MethodOfImages.page)
    page
      "wavefront-trilateration"
      "Wavefront Trilateration"
      Pillar.Visual
      gGeo3d
      false
      "Three 3D expanding spherical wavefronts: Sphere.meet yields the pairwise circle, Blade.meet yields the three-way point pair, and out-of-range signals classify cleanly as Imaginary with zero NaNs — dilated and rewound on a hash-chained GeometricAlgebraOps stream."
      (fun () -> importValueDynamic WavefrontTrilateration.page) ]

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

/// The two destinations outside the pillar index, loaded the same way.
let loadEvaluation () : JS.Promise<ReactElement> = importValueDynamic Evaluation.page

let loadContact () : JS.Promise<ReactElement> = importValueDynamic Contact.page
