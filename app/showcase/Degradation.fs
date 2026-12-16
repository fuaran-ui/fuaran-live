module Fuaran.Showcase.Degradation

// ============================================================================
//  The Degradation Ladder – turn JavaScript off; nothing white-screens. Pillar:
//  "one wire, many worlds".
//
//  One content-rich exhibit (an equation, highlighted code, GFM markdown, an open
//  modal, a scroll container) is rendered at two fidelity rungs:
//
//   • Rung 1 – full fidelity: the shipped renderer's deterministic output PLUS a
//     client-only rich layer (dependency-free syntax highlighting – the exact
//     post-hydration enhancement the CodeBlock fidelity contract declares – and a
//     dialog the reader opens and dismisses, its open state held in the model).
//   • Rung 2 – JavaScript OFF: the clean source render's markup handed to the
//     renderer's inline-document `Embed`, which is ALWAYS sealed (`sandbox=""`):
//     no script can run in it, and its origin is opaque, so the page cannot read
//     it back either. The equation, the code structure, the OPEN modal (no-portal
//     contract) and the scroll clipping all still render. What the page reports
//     is counted on the source render whose markup IS the frame's document,
//     before it is handed over.
//
//  A per-node fidelity legend names each fidelity-sensitive kind's three declared
//  tiers (source / fallback / rich). The wire drawer shows the canonical source –
//  the parity-clean data every host renders.
//
//  Honest scope: rungs 1 and 2 are real renders of the shipped fidelity contract;
//  the frame is genuinely sealed. The cross-host byte-diff (F#/TS/Python) and the
//  live CI-gate artifact are enforced in CI, not client-side – the page states
//  the contract and points at the gate rather than faking a green (or red) run.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.OpStream.Abstractions
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── The exhibit – one content-rich tree of fidelity-sensitive kinds ─────────

let private fsCode =
  "let hypotenuse (a: float) (b: float) =\n    sqrt (a * a + b * b)"

let private pyCode = "def hypotenuse(a, b):\n    return (a * a + b * b) ** 0.5"

// Phase 1854 — a synthetic F* lemma: F* and F# have deterministic grammars, so
// both blocks arrive tokenised with zero JavaScript; Python has none and stays plain.
let private fstCode =
  "(* a lemma the solver discharges *)\nval square_nonneg : x:int -> Lemma (x * x >= 0)\nlet square_nonneg x = ()"

/// The exhibit, its node ids under `p` (`dl-` on rung 1 and the wire, `dl-src-`
/// for the source copy: two renders of one tree in a page need different ids).
/// `modalOpen` and `onDismiss` are the dialog's controlled state.
let private exhibit (p: string) (modalOpen: bool) (onDismiss: Action<'msg> option) : Node<'msg> =
  let scrollCard (i: int) : Node<'msg> =
    Fuaran.card
      (sprintf "%ssc-%d" p i)
      { Defaults.card with
          Heading = Some(TextSource.Literal(sprintf "Frame %d" i))
          Children = [ Fuaran.markdown (sprintf "%ssc-%d-v" p i) (sprintf "row %d of the scroll region" i) ] }

  Fuaran.box
    (p + "root")
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Children =
          [ Fuaran.heading
              (p + "h")
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Sample card – a bit of everything" }
            Fuaran.markdown
              (p + "md")
              "This card is **sample content** – a deliberate mix of the pieces that normally lean on JavaScript: a typeset equation, syntax-highlighted code in three languages, a modal dialog, and a clipped scroll region. It's here to be stress-tested, not read. Turn scripts off and watch each one survive."
            // In-subset — renders as native MathML: real superscripts with zero
            // JavaScript on the script-disabled rung (Phase 658).
            Fuaran.math (p + "eq") "a^2 + b^2 = c^2"
            // In-subset since Phase 1853 — a formal statement (quantifier, membership,
            // implication, comparison) also typesets as native MathML with zero JavaScript.
            Fuaran.math (p + "eq3") "\\forall x.\\ x \\in S \\Rightarrow f(x) \\le c"
            // Out-of-subset (`\int`) — deterministically falls back to the
            // raw LaTeX source span, so the source tier stays visible on the page.
            Fuaran.math (p + "eq2") "\\int_0^1 x^2 \\, dx"
            Fuaran.codeBlockSpec
              (p + "fs")
              { Defaults.codeBlock with
                  Language = "fsharp"
                  Code = fsCode
                  LineNumbers = true
                  HighlightLines = [ 2 ]
                  Copyable = true }
            // Phase 1854 — the deterministic highlighting tier: F* (and the F# block
            // above) render class-only `tok-*` spans with zero JavaScript.
            Fuaran.codeBlockSpec
              (p + "fst")
              { Defaults.codeBlock with
                  Language = "fstar"
                  Code = fstCode
                  LineNumbers = true
                  Copyable = true }
            // No grammar for Python — it keeps the plain escaped text on every rung
            // below the rich layer, which is the count's control.
            Fuaran.codeBlockSpec
              (p + "py")
              { Defaults.codeBlock with
                  Language = "python"
                  Code = pyCode
                  LineNumbers = true
                  HighlightLines = [ 2 ]
                  Copyable = true }
            Fuaran.modal
              (p + "modal")
              { Defaults.modal with
                  Open = Binding.Static(Some modalOpen)
                  OnDismiss = onDismiss
                  Heading = Some(TextSource.Literal "Note")
                  Dismissable = true
                  Children =
                    [ Fuaran.markdown (p + "modal-b") "A sample dialog – it renders open with scripts on **or** off." ] }
            Fuaran.scrollArea
              (p + "scroll")
              { Defaults.scrollArea with
                  Orientation = ScrollOrientation.Vertical
                  MaxHeight = Some 132
                  Children = [ for i in 1..8 -> scrollCard i ] } ] }

/// The canonical wire: the tree as authored, dialog open.
let private exhibitJson: string =
  CJson.encodeNode (exhibit "dl-" true None: Node<unit>)

// ─── The fidelity legend – the declared three tiers per node kind ────────────

let private legend: (string * string * string * string) list =
  [ "Math",
    "the LaTeX string on the wire",
    "native MathML in-subset (real superscripts, quantifiers and relations, no JS), else escaped source – deterministic, parity-pinned",
    "KaTeX typeset (client-only)"
    "CodeBlock",
    "the code text + line/highlight semantics",
    "F* / F# tokenised into class-only tok-* spans (no JS), other languages plain – structured <pre> with line numbers + highlight rows",
    "richer highlighting for other languages + copy button (client-only)"
    "Markdown", "the GFM markdown text", "one deterministic GFM render, conformance-gated", "– (already deterministic)"
    "Modal",
    "open flag + heading + children",
    "inline render, no portal – displays open with JS off",
    "dismiss on × / backdrop (client-only)"
    "ScrollArea",
    "orientation + max-height + children",
    "CSS overflow clip – byte-identical across hosts",
    "– (pure CSS)" ]

// ─── Model, messages, effects ────────────────────────────────────────────────

/// What the frame's document holds, counted on the source render before it is
/// handed over.
type private Counts =
  { Math: int
    Msup: int
    Code: int
    Modal: int
    Scroll: int
    Scripts: int
    HighlightSpans: int
    Formal: int
    TokKw: int
    Highlighted: int
    PlainTok: int
    PlainBlock: int }

type private Model =
  {
    ModalOpen: bool
    /// The source render is drawn only once its capture is armed, so the
    /// capture sees the renderer's own output before any client layer runs.
    SourceShown: bool
    Document: string option
    Counts: Counts option
    /// Rung-1 blocks the rich layer has enhanced.
    Enhanced: int
  }

[<RequireQualifiedAccess>]
type private Msg =
  | OpenDialog
  | CloseDialog
  | SourceArmed
  | SourceRead of doc: string * counts: Counts
  | Enhanced of int

[<RequireQualifiedAccess>]
type private DlEffect =
  /// Arm the capture of the source render, before it is drawn.
  | ArmSource
  /// Build the frame's document from the painted source render and count it.
  | ReadSource
  /// Apply the client-only highlighting to rung 1 once it has painted.
  | RichLayer

let private applyRichLayer: (int -> unit) -> unit =
  import "applyRichLayer" "./degradation.ts"

let private armSourceCapture: (bool -> unit) -> unit =
  import "armSourceCapture" "./degradation.ts"

let private readSourceDocument: (obj -> unit) -> unit =
  import "readSourceDocument" "./degradation.ts"

let private countsOf (r: obj) : Counts =
  { Math = r?math
    Msup = r?msup
    Code = r?code
    Modal = r?modal
    Scroll = r?scroll
    Scripts = r?scripts
    HighlightSpans = r?highlightSpans
    Formal = r?formal
    TokKw = r?tokKw
    Highlighted = r?highlighted
    PlainTok = r?plainTok
    PlainBlock = r?plainBlock }

let private handle (eff: DlEffect) : Handled<Msg> =
  match eff with
  | DlEffect.ArmSource ->
    { Invocation =
        { Kind = "degradation/arm-source"
          Args = None
          Destination = Local }
      Perform = fun _ -> Reply(fun deliver -> armSourceCapture (fun _ -> deliver "armed" Msg.SourceArmed)) }
  | DlEffect.ReadSource ->
    { Invocation =
        { Kind = "degradation/read-source"
          Args = None
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            readSourceDocument (fun r -> deliver "read" (Msg.SourceRead(unbox<string> r?doc, countsOf r)))) }
  | DlEffect.RichLayer ->
    { Invocation =
        { Kind = "degradation/rich-layer"
          Args = None
          Destination = Local }
      Perform = fun _ -> Reply(fun deliver -> applyRichLayer (Msg.Enhanced >> deliver "applied")) }

let private init (_flags: string) : Model * Step<Msg, DlEffect> list =
  { ModalOpen = false
    SourceShown = false
    Document = None
    Counts = None
    Enhanced = 0 },
  [ Do DlEffect.ArmSource; Do DlEffect.RichLayer ]

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, DlEffect> list =
  match msg with
  // The dialog re-renders rung 1; the rich layer is idempotent, so it is
  // re-applied to whatever block the render replaced.
  | Msg.OpenDialog -> { model with ModalOpen = true }, [ Do DlEffect.RichLayer ]
  | Msg.CloseDialog -> { model with ModalOpen = false }, [ Do DlEffect.RichLayer ]
  | Msg.SourceArmed -> { model with SourceShown = true }, [ Do DlEffect.ReadSource ]
  | Msg.SourceRead(doc, counts) ->
    { model with
        Document = (if doc = "" then None else Some doc)
        Counts = Some counts },
    []
  | Msg.Enhanced n -> { model with Enhanced = n }, []

// ─── The view ────────────────────────────────────────────────────────────────

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

/// One row of the count table: the check, what it expects, what was counted,
/// and whether the count meets it.
let private check (label: string) (expected: string) (value: string) (ok: bool) : TextSource list =
  [ TextSource.Literal label
    TextSource.Literal expected
    TextSource.Literal value
    TextSource.Literal(if ok then "✓" else "✗ not met") ]

let private countRows (c: Counts) : TextSource list list =
  [ check "scripts in the document" "0" (string c.Scripts) (c.Scripts = 0)
    check "equations" "present" (string c.Math) (c.Math > 0)
    check "MathML superscripts ⟨msup⟩" "> 0" (string c.Msup) (c.Msup > 0)
    check "formal statement ⟨mo⟩ ∀ ⇒ ≤" "3 of 3" (sprintf "%d of 3" c.Formal) (c.Formal = 3)
    check "code blocks" "present" (string c.Code) (c.Code > 0)
    check
      "highlighted with no JS: ⟨tok-kw⟩, F*·F# blocks"
      "> 0, 2 of 2"
      (sprintf "%d, %d of 2" c.TokKw c.Highlighted)
      (c.TokKw > 0 && c.Highlighted = 2)
    check
      "unknown language stays plain: token spans, plain blocks"
      "0, 1"
      (sprintf "%d, %d" c.PlainTok c.PlainBlock)
      (c.PlainTok = 0 && c.PlainBlock = 1)
    check "open dialog" "present" (string c.Modal) (c.Modal > 0)
    check "scroll region" "present" (string c.Scroll) (c.Scroll > 0)
    check "rich-layer highlight spans" "0" (string c.HighlightSpans) (c.HighlightSpans = 0) ]

/// A rung: a numbered head band (the number, the title, one line under it) over
/// its stage.
let private rung (n: int) (title: string) (sub: string) (children: Node<Msg> list) : Node<Msg> =
  let id = sprintf "dl-rung-%d" n

  let vbox (suffix: string) (gap: int option) (kids: Node<Msg> list) : Node<Msg> =
    Fuaran.box
      (id + suffix)
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, gap)
          Role = BoxRole.Group
          Children = kids }

  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 0)
        Role = BoxRole.Section
        Children =
          [ Fuaran.box
              (id + "-head")
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, false, Some 10)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.text (id + "-num") (string n) |> Exhibit.part "dl-num"
                      vbox
                        "-titles"
                        None
                        [ Fuaran.heading
                            (id + "-title")
                            { Defaults.heading with
                                Level = 2
                                Text = TextSource.Literal title }
                          |> Exhibit.part "dl-title"
                          Fuaran.text (id + "-sub") sub |> Exhibit.part "dl-sub" ] ] }
            |> Exhibit.part "dl-head"
            vbox "-stage" (Some 10) children |> Exhibit.part "dl-stage" ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline
  |> Exhibit.part "dl-rung"

let private view (model: Model) : TreeView<Msg> =
  let rung1 =
    rung
      1
      "Full fidelity"
      "The shipped render + a client-only rich layer: highlighting, copy, an interactive dialog."
      [ if not model.ModalOpen then
          Fuaran.secondaryButton
            "dl-reopen"
            { Defaults.button with
                Label = TextSource.Literal "Open the dialog"
                OnClick = Action.dispatch Msg.OpenDialog }
          |> Exhibit.part "dl-reopen"
        Fuaran.box
          "dl-rung1-stage"
          { Defaults.box with
              Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
              Role = BoxRole.Group
              Children = [ exhibit "dl-" model.ModalOpen (Some(Action.dispatch Msg.CloseDialog)) ] }
        if model.Enhanced > 0 then
          caption
            "dl-enhanced"
            (sprintf
              "The rich layer highlighted %d block%s here; the F* and F# blocks arrived highlighted already."
              model.Enhanced
              (if model.Enhanced = 1 then "" else "s")) ]

  let frame =
    match model.Document with
    | Some doc -> Fuaran.embedHtml "dl-frame" doc "Rung 2 – the exhibit in a sealed frame, scripts disabled"
    | None -> caption "dl-frame-wait" "Building the frame's document from the source render…"

  let counts =
    match model.Counts with
    | Some c ->
      [ caption
          "dl-counts-note"
          "The frame is sealed, so the page cannot read it back. These counts are of the document it was given: the source render whose markup is that document, counted before it was handed over."
        Fuaran.table
          "dl-counts"
          { Defaults.table<Msg> with
              Headers =
                [ TextSource.Literal "Check"
                  TextSource.Literal "Expected"
                  TextSource.Literal "Counted"
                  TextSource.Literal "" ]
              Rows = countRows c }
        |> Exhibit.part "table dl-counts" ]
    | None -> []

  let rung2 =
    rung
      2
      "JavaScript OFF"
      "The same markup in a sealed inline-document frame: no scripts can run, and its origin is opaque."
      (frame :: counts)

  // The clean source render – off-screen; its markup is the frame's document.
  // It is captured the moment the renderer draws it, before the page's client
  // math layer (KaTeX) replaces its native MathML: the frame gets the no-JS tier.
  let source =
    Fuaran.box
      "dl-source"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ exhibit "dl-src-" true None ] }
    |> Node.withExtraAttribute "aria-hidden" "true"

  let ladder =
    Fuaran.gridLayoutTemplated
      "dl-ladder"
      "repeat(auto-fit, minmax(min(100%, 24rem), 1fr))"
      { Defaults.gridLayout<Msg> with
          Children = [ rung1; rung2 ] }

  let legendPanel =
    Exhibit.panelTree
      "dl-legend"
      "The fidelity contract, per node kind"
      ""
      [ Fuaran.table
          "dl-legend-table"
          { Defaults.table<Msg> with
              Headers =
                [ TextSource.Literal "Kind"
                  TextSource.Literal "Source (wire)"
                  TextSource.Literal "Fallback (parity-pinned)"
                  TextSource.Literal "Rich (client-only)" ]
              Rows =
                legend
                |> List.map (fun (k, s, f, r) ->
                  [ TextSource.Literal k
                    TextSource.Literal s
                    TextSource.Literal f
                    TextSource.Literal r ]) }
        |> Exhibit.part "table dl-legend" ]

  let honestyNotes =
    [ "Both rungs render the same tree through the shipped renderer. The fidelity contract puts everything deterministic on the wire, so the base render needs no JavaScript – the rich layer (highlighting, the copy button, opening and dismissing the dialog) is declared client-only, layered on top. That's why rung 1 lets you drive the dialog and rung 2 cannot."
      "Rung 2 is the renderer's inline-document frame, and it is always sealed: `sandbox=\"\"` grants nothing, so no script can run in it and its origin is opaque. The renderer also strips scripts, frames, forms, links, meta and every event attribute from the document before it is framed. The equation still typesets with REAL superscripts – native MathML, laid out by the browser with zero JavaScript (an out-of-subset equation stays as its readable LaTeX source) – and the code structure, the dialog in its open state (no portal), and the scroll clipping all still render. The F* and F# blocks are highlighted all the same: their keywords, comments and operators arrive as deterministic class-only token spans the renderer emitted, while the Python block beside them, which has no grammar, stays plain."
      "Because the frame is sealed, the page cannot read it back. The counts beside it are of the document it was given: the clean source render whose markup is that document, counted before it is handed over – zero scripts and zero rich-layer highlight spans, ⟨tok-kw⟩ spans in the F* and F# blocks and none in the Python block, genuine ⟨msup⟩ elements, and the formal statement's ∀, ⇒ and ≤ as real ⟨mo⟩ operators."
      "The wire source is the parity-clean data every conformant host renders. The byte-for-byte cross-host agreement (F#, TypeScript, Python) and the break-the-contract red build are enforced by the conformance gate in CI – a real gate you can run, not a claim this page can prove client-side."
      "No SPA can even state this contract, because nothing else separates what the artefact says from how a host renders it. Same [one-wire-many-worlds](#/pillar/wire) thesis, at the render layer." ]

  Exhibit.frameTree
    "dl"
    "The Degradation Ladder"
    (Exhibit.ledeTree
      "px-lede-dl"
      "Turn JavaScript off. The equation still renders, the code still reads, the open dialog still shows – the app degrades like a photograph, not like a crash.")
    [ ladder
      if model.SourceShown then
        source
      legendPanel
      Exhibit.wireDrawerTree "dl-wire" "Show the wire source – the bytes every host renders" exhibitJson ]
    (Exhibit.honestyMarkdownTree "px-honesty-dl" "Descent with dignity – really" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, DlEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
