module Fuaran.Showcase.Rosetta

// ============================================================================
//  Rosetta – nine-host parity theatre. Pillar: "one wire, many worlds".
//
//  Converted to pure-Fuaran MVU (`TreeView<Msg>`, zero Feliz, zero Html.*,
//  zero React hooks, zero `[<Emit>]`). Stage 3 adapted (`BoxRole.Section`,
//  `Defaults.box`).
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.MVU

module Lang = Fuaran.Live.Projection

// ─── The six typed holes (the edit-points) ──────────────────────────────────

type Holes =
  { LabelA: string
    ValueA: float
    LabelB: string
    ValueB: float
    LabelC: string
    ValueC: float }

let defaultHoles: Holes =
  { LabelA = "Signups"
    ValueA = 1280.0
    LabelB = "Revenue"
    ValueB = 42.5
    LabelC = "Churn %"
    ValueC = 12.4 }

let private holesObj (h: Holes) : obj =
  createObj
    [ "labelA" ==> h.LabelA
      "valueA" ==> h.ValueA
      "labelB" ==> h.LabelB
      "valueB" ==> h.ValueB
      "labelC" ==> h.LabelC
      "valueC" ==> h.ValueC ]

// ─── The exemplar tree (F# host – the single source of the render) ──────────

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

let exemplarTree (h: Holes) : Node<unit> =
  Fuaran.box
    "rosetta-root"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Revenue snapshot")
        Children =
          [ Fuaran.box
              "rosetta-strip"
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, None)
                  Role = BoxRole.Group
                  Children =
                    [ metricNode "rosetta-m-a" h.LabelA h.ValueA
                      metricNode "rosetta-m-b" h.LabelB h.ValueB
                      metricNode "rosetta-m-c" h.LabelC h.ValueC ] } ] }

// ─── Interop into the TS + Python + Rust + Go hosts (rosetta-hosts.ts) ──────

let private encodeWireTs: obj -> string = import "encodeWireTs" "./rosetta-hosts.ts"

let private encodeWireNaive: obj -> string =
  import "encodeWireNaive" "./rosetta-hosts.ts"

let private sha256HexCb (input: string) (cb: string -> unit) : unit =
  import "sha256HexCb" "./rosetta-hosts.ts"

let private ensurePythonCb (onReady: unit -> unit) (onError: string -> unit) : unit =
  import "ensurePythonCb" "./rosetta-hosts.ts"

let private pythonComputeCb (holes: obj) (onOk: System.Func<string, string, unit>) (onError: string -> unit) : unit =
  import "pythonComputeCb" "./rosetta-hosts.ts"

let private ensureRustCb (onReady: unit -> unit) (onError: string -> unit) : unit =
  import "ensureRustCb" "./rosetta-hosts.ts"

let private rustComputeCb (holes: obj) (onOk: System.Func<string, string, unit>) (onError: string -> unit) : unit =
  import "rustComputeCb" "./rosetta-hosts.ts"

let private ensureGoCb (onReady: unit -> unit) (onError: string -> unit) : unit =
  import "ensureGoCb" "./rosetta-hosts.ts"

let private goComputeCb (holes: obj) (onOk: System.Func<string, string, unit>) (onError: string -> unit) : unit =
  import "goComputeCb" "./rosetta-hosts.ts"

// ─── Wire diff (first divergent byte + a context window) ────────────────────

let private firstDiff (a: string) (b: string) : int option =
  let n = min a.Length b.Length
  let mutable i = 0
  let mutable found = -1

  while found < 0 && i < n do
    if a.[i] <> b.[i] then
      found <- i

    i <- i + 1

  if found >= 0 then Some found
  elif a.Length <> b.Length then Some n
  else None

let private windowAround (s: string) (idx: int) : string =
  let lo = max 0 (idx - 32)
  let hi = min s.Length (idx + 32)
  let prefix = if lo > 0 then "…" else ""
  let suffix = if hi < s.Length then "…" else ""
  prefix + s.Substring(lo, hi - lo) + suffix

[<Literal>]
let private wireProfile = "fuaran-wire/1 · canonical-json"

[<RequireQualifiedAccess>]
type private HostPhase =
  | NotLoaded
  | Loading
  | Ready
  | Failed of string

type private Model =
  { Holes: Holes
    Generation: int
    ActiveLang: int
    BreakIt: bool
    TsHash: (int * string) option
    NaiveHash: (int * string) option
    PyPhase: HostPhase
    PyResult: (int * string * string) option
    GoPhase: HostPhase
    GoResult: (int * string * string) option
    RustPhase: HostPhase
    RustResult: (int * string * string) option }

[<RequireQualifiedAccess>]
type private Msg =
  | SetLabelA of string
  | SetValueA of float
  | SetLabelB of string
  | SetValueB of float
  | SetLabelC of string
  | SetValueC of float
  | SelectLang of int
  | ToggleBreakIt
  | StartPython
  | StartGo
  | TsHashed of gen: int * hash: string
  | NaiveHashed of gen: int * hash: string
  | RustReady
  | RustComputed of gen: int * wire: string * hash: string
  | RustFailed of string
  | PythonReady
  | PythonComputed of gen: int * wire: string * hash: string
  | PythonFailed of string
  | GoReady
  | GoComputed of gen: int * wire: string * hash: string
  | GoFailed of string
  | NoOp

[<RequireQualifiedAccess>]
type private RosettaEffect =
  | HashTs of gen: int * wire: string
  | HashNaive of gen: int * wire: string
  | EnsureRust
  | ComputeRust of gen: int * holes: Holes
  | EnsurePython
  | ComputePython of gen: int * holes: Holes
  | EnsureGo
  | ComputeGo of gen: int * holes: Holes

module private RosettaEffect =
  let handle (eff: RosettaEffect) : Handled<Msg> =
    let inv id args =
      { Kind = id
        Args = args
        Destination = Local }

    match eff with
    | RosettaEffect.HashTs(gen, wire) ->
      { Invocation = inv "rosetta/hash-ts" (Some(string gen))
        Perform = fun _ -> Reply(fun deliver -> sha256HexCb wire (fun h -> deliver "ok" (Msg.TsHashed(gen, h)))) }
    | RosettaEffect.HashNaive(gen, wire) ->
      { Invocation = inv "rosetta/hash-naive" (Some(string gen))
        Perform = fun _ -> Reply(fun deliver -> sha256HexCb wire (fun h -> deliver "ok" (Msg.NaiveHashed(gen, h)))) }
    | RosettaEffect.EnsureRust ->
      { Invocation = inv "rosetta/ensure-rust" None
        Perform =
          fun _ ->
            Reply(fun deliver ->
              ensureRustCb (fun () -> deliver "ok" Msg.RustReady) (fun e -> deliver "err" (Msg.RustFailed e))) }
    | RosettaEffect.ComputeRust(gen, holes) ->
      { Invocation = inv "rosetta/compute-rust" (Some(string gen))
        Perform =
          fun _ ->
            Reply(fun deliver ->
              rustComputeCb
                (holesObj holes)
                (Func<_, _, _>(fun w h -> deliver "ok" (Msg.RustComputed(gen, w, h))))
                (fun e -> deliver "err" (Msg.RustFailed e))) }
    | RosettaEffect.EnsurePython ->
      { Invocation = inv "rosetta/ensure-python" None
        Perform =
          fun _ ->
            Reply(fun deliver ->
              ensurePythonCb (fun () -> deliver "ok" Msg.PythonReady) (fun e -> deliver "err" (Msg.PythonFailed e))) }
    | RosettaEffect.ComputePython(gen, holes) ->
      { Invocation = inv "rosetta/compute-python" (Some(string gen))
        Perform =
          fun _ ->
            Reply(fun deliver ->
              pythonComputeCb
                (holesObj holes)
                (Func<_, _, _>(fun w h -> deliver "ok" (Msg.PythonComputed(gen, w, h))))
                (fun e -> deliver "err" (Msg.PythonFailed e))) }
    | RosettaEffect.EnsureGo ->
      { Invocation = inv "rosetta/ensure-go" None
        Perform =
          fun _ ->
            Reply(fun deliver ->
              ensureGoCb (fun () -> deliver "ok" Msg.GoReady) (fun e -> deliver "err" (Msg.GoFailed e))) }
    | RosettaEffect.ComputeGo(gen, holes) ->
      { Invocation = inv "rosetta/compute-go" (Some(string gen))
        Perform =
          fun _ ->
            Reply(fun deliver ->
              goComputeCb
                (holesObj holes)
                (Func<_, _, _>(fun w h -> deliver "ok" (Msg.GoComputed(gen, w, h))))
                (fun e -> deliver "err" (Msg.GoFailed e))) }

let private recomputeSteps (model: Model) : Step<Msg, RosettaEffect> list =
  let ho = holesObj model.Holes
  let tsWire = encodeWireTs ho
  let naiveWire = encodeWireNaive ho

  [ yield Do(RosettaEffect.HashTs(model.Generation, tsWire))
    yield Do(RosettaEffect.HashNaive(model.Generation, naiveWire))
    if model.RustPhase = HostPhase.Ready then
      yield Do(RosettaEffect.ComputeRust(model.Generation, model.Holes))
    if model.PyPhase = HostPhase.Ready then
      yield Do(RosettaEffect.ComputePython(model.Generation, model.Holes))
    if model.GoPhase = HostPhase.Ready then
      yield Do(RosettaEffect.ComputeGo(model.Generation, model.Holes)) ]

let private init (_flags: string) : Model * Step<Msg, RosettaEffect> list =
  let m =
    { Holes = defaultHoles
      Generation = 1
      ActiveLang = 0
      BreakIt = false
      TsHash = None
      NaiveHash = None
      PyPhase = HostPhase.NotLoaded
      PyResult = None
      GoPhase = HostPhase.NotLoaded
      GoResult = None
      RustPhase = HostPhase.Loading
      RustResult = None }

  let ho = holesObj m.Holes

  m,
  [ Do(RosettaEffect.HashTs(1, encodeWireTs ho))
    Do(RosettaEffect.HashNaive(1, encodeWireNaive ho))
    Do RosettaEffect.EnsureRust ]

let private withHoles (holes: Holes) (model: Model) : Model * Step<Msg, RosettaEffect> list =
  let next =
    { model with
        Holes = holes
        Generation = model.Generation + 1
        TsHash = None
        NaiveHash = None
        RustResult = None
        PyResult = None
        GoResult = None }

  next, recomputeSteps next

let private isFinite (v: float) : bool =
  not (Double.IsNaN v || Double.IsInfinity v)

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, RosettaEffect> list =
  match msg with
  | Msg.SetLabelA v -> withHoles { model.Holes with LabelA = v } model
  | Msg.SetValueA v when isFinite v -> withHoles { model.Holes with ValueA = v } model
  | Msg.SetValueA _ -> model, []
  | Msg.SetLabelB v -> withHoles { model.Holes with LabelB = v } model
  | Msg.SetValueB v when isFinite v -> withHoles { model.Holes with ValueB = v } model
  | Msg.SetValueB _ -> model, []
  | Msg.SetLabelC v -> withHoles { model.Holes with LabelC = v } model
  | Msg.SetValueC v when isFinite v -> withHoles { model.Holes with ValueC = v } model
  | Msg.SetValueC _ -> model, []
  | Msg.SelectLang i -> { model with ActiveLang = i }, []
  | Msg.ToggleBreakIt ->
    { model with
        BreakIt = not model.BreakIt },
    []
  | Msg.StartPython ->
    { model with
        PyPhase = HostPhase.Loading
        PyResult = None },
    [ Do RosettaEffect.EnsurePython ]
  | Msg.StartGo ->
    { model with
        GoPhase = HostPhase.Loading
        GoResult = None },
    [ Do RosettaEffect.EnsureGo ]
  | Msg.TsHashed(gen, h) when gen = model.Generation -> { model with TsHash = Some(gen, h) }, []
  | Msg.NaiveHashed(gen, h) when gen = model.Generation -> { model with NaiveHash = Some(gen, h) }, []
  | Msg.RustReady ->
    { model with
        RustPhase = HostPhase.Ready },
    [ Do(RosettaEffect.ComputeRust(model.Generation, model.Holes)) ]
  | Msg.RustComputed(gen, w, h) when gen = model.Generation ->
    { model with
        RustResult = Some(gen, w, h) },
    []
  | Msg.RustFailed e ->
    { model with
        RustPhase = HostPhase.Failed e },
    []
  | Msg.PythonReady ->
    { model with PyPhase = HostPhase.Ready }, [ Do(RosettaEffect.ComputePython(model.Generation, model.Holes)) ]
  | Msg.PythonComputed(gen, w, h) when gen = model.Generation ->
    { model with
        PyResult = Some(gen, w, h) },
    []
  | Msg.PythonFailed e ->
    { model with
        PyPhase = HostPhase.Failed e },
    []
  | Msg.GoReady ->
    { model with GoPhase = HostPhase.Ready }, [ Do(RosettaEffect.ComputeGo(model.Generation, model.Holes)) ]
  | Msg.GoComputed(gen, w, h) when gen = model.Generation ->
    { model with
        GoResult = Some(gen, w, h) },
    []
  | Msg.GoFailed e ->
    { model with
        GoPhase = HostPhase.Failed e },
    []
  | Msg.TsHashed _
  | Msg.NaiveHashed _
  | Msg.RustComputed _
  | Msg.PythonComputed _
  | Msg.GoComputed _
  | Msg.NoOp -> model, []

// ─── pure Fuaran.UI view helpers ────────────────────────────────────────────

let private shortHash (h: string) : string =
  if h.Length > 16 then h.Substring(0, 16) + "…" else h

let private idSlug (s: string) : string =
  s.ToLowerInvariant().Replace("#", "sharp").Replace(" ", "-").Replace(".", "")

let private hostRowNode
  (lang: string)
  (mechanism: string)
  (reference: string)
  (hostWire: string option)
  (hostHash: string option)
  (pending: string option)
  : Node<Msg> =
  let slug = idSlug lang

  let tone, statusText, hashText =
    match pending, hostHash with
    | Some note, _ -> ToneVariant.Subdued, note, "–"
    | None, None -> ToneVariant.Subdued, "computing…", "–"
    | None, Some h ->
      let ok = (hostWire = Some reference)
      (if ok then ToneVariant.Success else ToneVariant.Critical), (if ok then "matches" else "diverges"), shortHash h

  let drawerNode =
    match hostWire, hostHash with
    | Some w, Some h ->
      let diffNode =
        match firstDiff reference w with
        | None ->
          Fuaran.callout
            (sprintf "rosetta-diff-%s" slug)
            { Defaults.callout with
                Body = TextSource.Literal "0 bytes differ – identical to the F# reference wire." }
          |> Node.withTone ToneVariant.Success
        | Some idx ->
          Fuaran.callout
            (sprintf "rosetta-diff-%s" slug)
            { Defaults.callout with
                Heading = Some(TextSource.Literal(sprintf "First divergence at byte %d" idx))
                Body =
                  TextSource.Literal(
                    sprintf "reference: %s\n%s: %s" (windowAround reference idx) lang (windowAround w idx)
                  ) }
          |> Node.withTone ToneVariant.Critical

      [ Fuaran.disclosure
          (sprintf "rosetta-drawer-%s" slug)
          { Defaults.disclosure<Msg> with
              Heading = TextSource.Literal "wire + byte-diff"
              Children =
                [ Fuaran.text (sprintf "rosetta-fullhash-%s" slug) ("sha-256  " + h)
                  diffNode
                  Fuaran.codeBlock (sprintf "rosetta-wire-%s" slug) "json" w ] }
        |> Exhibit.part "wire" ]
    | _ -> []

  let main =
    Fuaran.box
      (sprintf "rosetta-main-%s" slug)
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
          Role = BoxRole.Group
          Children =
            [ Fuaran.badge (sprintf "rosetta-badge-%s" slug) { Label = TextSource.Literal statusText }
              |> Node.withTone tone
              |> Exhibit.part "rosetta-status"
              Fuaran.text (sprintf "rosetta-lang-%s" slug) lang
              |> Node.withEmphasis Emphasis.Loud
              |> Exhibit.part "rosetta-lang"
              Fuaran.text (sprintf "rosetta-mech-%s" slug) mechanism
              |> Node.withRole StyleRole.Caption
              |> Exhibit.part "rosetta-mech"
              Fuaran.text (sprintf "rosetta-hash-%s" slug) hashText
              |> Node.withRole StyleRole.Data
              |> Exhibit.part "rosetta-hash" ] }
    |> Exhibit.part "rosetta-main"

  Fuaran.box
    (sprintf "rosetta-row-%s" slug)
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
        Role = BoxRole.Group
        Children = main :: drawerNode }
  |> Exhibit.part "rosetta-row"

let private nativeRowNode (lang: string) (mechanism: string) : Node<Msg> =
  let slug = idSlug lang

  Fuaran.box
    (sprintf "rosetta-native-%s" slug)
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children =
          [ Fuaran.badge
              (sprintf "rosetta-badge-%s" slug)
              { Label = TextSource.Literal "native surface over the Rust reference core – renders the Rust hash above" }
            |> Node.withTone ToneVariant.Subdued
            |> Exhibit.part "rosetta-native"
            Fuaran.text (sprintf "rosetta-lang-%s" slug) lang
            |> Node.withEmphasis Emphasis.Loud
            |> Exhibit.part "rosetta-lang"
            Fuaran.text (sprintf "rosetta-mech-%s" slug) mechanism
            |> Node.withRole StyleRole.Caption
            |> Exhibit.part "rosetta-mech" ] }
  |> Exhibit.part "rosetta-main rosetta-row"

let private tierHeading (id: string) (text: string) : Node<Msg> =
  Fuaran.heading
    id
    { Defaults.heading with
        Level = 4
        Text = TextSource.Literal text }
  |> Node.withRole StyleRole.Eyebrow
  |> Exhibit.part "rosetta-tier"

let private langs =
  [ "F#", "Fuaran.UI", "fsharp", Lang.Target.FSharp
    "C#", "Fuaran.UI.CSharp", "csharp", Lang.Target.CSharp
    "Visual Basic", "Fuaran.UI.CSharp", "vb", Lang.Target.VisualBasicFluent
    "Visual Basic (XML)", "Fuaran.UI.VisualBasic", "vb", Lang.Target.VisualBasic
    "TypeScript", "@fuaran-ui/ui", "typescript", Lang.Target.TypeScript
    "Python", "fuaran_ui.ui", "python", Lang.Target.Python
    "Go", "fuaran-go", "go", Lang.Target.Go
    "Rust", "fuaran-rs", "rust", Lang.Target.Rust
    "Swift", "fuaran-swift (SwiftUI)", "swift", Lang.Target.Swift
    "Kotlin", "fuaran-kt (Compose)", "kotlin", Lang.Target.Kotlin ]

let private pageTree (model: Model) : Node<Msg> =
  let holes = model.Holes
  let ho = holesObj holes
  let fsWire = CanonicalJson.encodeNode (exemplarTree holes)
  let fsHash = Fuaran.Core.Hash.sha256Hex fsWire
  let tsWire = encodeWireTs ho
  let naiveWire = encodeWireNaive ho

  let tsHash =
    model.TsHash
    |> Option.bind (fun (g, h) -> if g = model.Generation then Some h else None)

  let naiveHash =
    model.NaiveHash
    |> Option.bind (fun (g, h) -> if g = model.Generation then Some h else None)

  let phaseReadout phase result waitLabel loadingLabel =
    match phase, result with
    | HostPhase.NotLoaded, _ -> Some waitLabel, None, None
    | HostPhase.Loading, _ -> Some loadingLabel, None, None
    | HostPhase.Failed e, _ -> Some("failed: " + e), None, None
    | HostPhase.Ready, None -> Some "encoding…", None, None
    | HostPhase.Ready, Some(g, w, h) when g = model.Generation -> None, Some w, Some h
    | HostPhase.Ready, Some _ -> Some "encoding…", None, None

  let pyPending, pyWire, pyHash =
    phaseReadout model.PyPhase model.PyResult "click “Run the Python host” →" "loading CPython (Pyodide, ~10 MB)…"

  let rustPending, rustWire, rustHash =
    phaseReadout model.RustPhase model.RustResult "waiting…" "loading fuaran-rs (certified core, ~1 MB wasm)…"

  let goPending, goWire, goHash =
    phaseReadout model.GoPhase model.GoResult "click “Run the Go host” →" "loading fuaran-go codec (~4 MB wasm)…"

  let editPanel =
    Exhibit.sectionTree
      "rosetta-edit-panel"
      "Edit points – change a metric and watch every host re-agree."
      [ Fuaran.filters
          "rosetta-holes-a"
          [ { Name = "labelA"
              Label = TextSource.Literal "Metric A label"
              Kind = FormFieldKind.textControl (Binding.Static(Some holes.LabelA), Msg.SetLabelA >> Action.dispatch) }
            { Name = "valueA"
              Label = TextSource.Literal "Metric A value"
              Kind = FormFieldKind.numberControl (Binding.Static(Some holes.ValueA), Msg.SetValueA >> Action.dispatch) } ]
        Fuaran.filters
          "rosetta-holes-b"
          [ { Name = "labelB"
              Label = TextSource.Literal "Metric B label"
              Kind = FormFieldKind.textControl (Binding.Static(Some holes.LabelB), Msg.SetLabelB >> Action.dispatch) }
            { Name = "valueB"
              Label = TextSource.Literal "Metric B value"
              Kind = FormFieldKind.numberControl (Binding.Static(Some holes.ValueB), Msg.SetValueB >> Action.dispatch) } ]
        Fuaran.filters
          "rosetta-holes-c"
          [ { Name = "labelC"
              Label = TextSource.Literal "Metric C label"
              Kind = FormFieldKind.textControl (Binding.Static(Some holes.LabelC), Msg.SetLabelC >> Action.dispatch) }
            { Name = "valueC"
              Label = TextSource.Literal "Metric C value"
              Kind = FormFieldKind.numberControl (Binding.Static(Some holes.ValueC), Msg.SetValueC >> Action.dispatch) } ] ]

  let activeIdx = max 0 (min (langs.Length - 1) model.ActiveLang)

  let tabHeaders: TabHeader list =
    langs
    |> List.map (fun (name, _, _, _) ->
      { Defaults.tabHeader with
          Label = TextSource.Literal name })

  let tabChildren: Node<Msg> list =
    langs
    |> List.mapi (fun i (_, tag, codeLang, target) ->
      let src = if i = activeIdx then Lang.projectTo target fsWire else ""

      Fuaran.box
        (sprintf "rosetta-tabpane-%d" i)
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
            Role = BoxRole.Group
            Children =
              [ Fuaran.badge (sprintf "rosetta-tabtag-%d" i) { Label = TextSource.Literal tag }
                |> Node.withTone ToneVariant.Brand
                |> Exhibit.part "rosetta-tag"
                Fuaran.codeBlock (sprintf "rosetta-tabsrc-%d" i) codeLang src
                |> Exhibit.part "code-light" ] })

  let langTabs =
    Fuaran.tabs
      "rosetta-tabs"
      { Defaults.tabs<Msg> with
          ActiveIndex = Binding.Static(Some activeIdx)
          OnSelect = Some(Msg.SelectLang >> Action.dispatch)
          TabHeaders = Some tabHeaders
          Children = tabChildren }

  let renderedAppPanel =
    ExhibitPatterns.region
      "rosetta-stage"
      "The one rendered app"
      ""
      [ exemplarTree holes |> Node.mapMsg (fun _ -> Msg.NoOp) ]

  let pythonControl =
    match model.PyPhase with
    | HostPhase.NotLoaded ->
      Fuaran.primaryButton
        "rosetta-py-run"
        { Defaults.button<Msg> with
            Label = TextSource.Literal "Run the Python host"
            OnClick = Action.dispatch Msg.StartPython }
    | HostPhase.Loading -> Fuaran.text "rosetta-py-loading" "Downloading CPython-on-WebAssembly…"
    | HostPhase.Failed _ ->
      Fuaran.secondaryButton
        "rosetta-py-retry"
        { Defaults.button<Msg> with
            Label = TextSource.Literal "Retry the Python host"
            OnClick = Action.dispatch Msg.StartPython }
    | HostPhase.Ready ->
      Fuaran.badge "rosetta-py-ready" { Label = TextSource.Literal "CPython running in your browser ✓" }
      |> Node.withTone ToneVariant.Success

  let goControl =
    match model.GoPhase with
    | HostPhase.NotLoaded ->
      Fuaran.primaryButton
        "rosetta-go-run"
        { Defaults.button<Msg> with
            Label = TextSource.Literal "Run the Go host"
            OnClick = Action.dispatch Msg.StartGo }
    | HostPhase.Loading -> Fuaran.text "rosetta-go-loading" "Downloading the fuaran-go WebAssembly module…"
    | HostPhase.Failed _ ->
      Fuaran.secondaryButton
        "rosetta-go-retry"
        { Defaults.button<Msg> with
            Label = TextSource.Literal "Retry the Go host"
            OnClick = Action.dispatch Msg.StartGo }
    | HostPhase.Ready ->
      Fuaran.badge "rosetta-go-ready" { Label = TextSource.Literal "fuaran-go running in your browser ✓" }
      |> Node.withTone ToneVariant.Success

  let tier1 =
    ExhibitPatterns.entry
      "rosetta-tier-1"
      [ tierHeading "rosetta-t1" "Tier 1 · independent live encoders"
        hostRowNode "F#" "real Fuaran.UI encoder · Fable → JS · managed SHA-256" fsWire (Some fsWire) (Some fsHash) None
        hostRowNode "TypeScript" "independent encoder · Web Crypto SHA-256" fsWire (Some tsWire) tsHash None
        hostRowNode "Python" "independent encoder · Pyodide (CPython/WASM) · hashlib" fsWire pyWire pyHash pyPending
        hostRowNode
          "Rust"
          "certified reference core · fuaran-rs, wasm32 · independent canonical encode"
          fsWire
          rustWire
          rustHash
          rustPending
        hostRowNode
          "Go"
          "fuaran-go codec · GOOS=js GOARCH=wasm · independent canonical encode"
          fsWire
          goWire
          goHash
          goPending ]

  let tier2 =
    ExhibitPatterns.entry
      "rosetta-tier-2"
      [ tierHeading "rosetta-t2" "Tier 2 · .NET authoring veneers"
        hostRowNode
          "C#"
          "authoring veneer · builds the identical .NET tree → same bytes by construction"
          fsWire
          (Some fsWire)
          (Some fsHash)
          None
        hostRowNode
          "Visual Basic"
          "authoring veneer · fluent factory and XML literals both lower to the identical .NET tree → same bytes"
          fsWire
          (Some fsWire)
          (Some fsHash)
          None ]

  let tier3 =
    ExhibitPatterns.entry
      "rosetta-tier-3"
      [ tierHeading "rosetta-t3" "Tier 3 · native render surfaces"
        nativeRowNode "Swift" "SwiftUI render arm · decodes the wire, renders natively"
        nativeRowNode "Kotlin" "Jetpack Compose render arm · decodes the wire, renders natively" ]

  let launchers =
    ExhibitPatterns.entry
      "rosetta-tier-run"
      [ if model.BreakIt then
          hostRowNode "Naïve serialiser" "same tree, non-canonical float rule" fsWire (Some naiveWire) naiveHash None
        Fuaran.box
          "rosetta-launchers"
          { Defaults.box<Msg> with
              Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
              Role = BoxRole.Group
              Children = [ goControl; pythonControl ] } ]

  let parityPanel =
    ExhibitPatterns.evidenceLedger
      "rosetta-parity"
      "Byte-parity strip"
      "One canonical wire, three honest tiers. Tier 1: five independent encoders (F#, TypeScript, Python, Rust, Go) each recompute the bytes and converge on one hash. Tier 2: the C# and Visual Basic veneers build the identical .NET tree, so their bytes match by construction. Tier 3: the Swift and Kotlin native surfaces decode and render the same wire – they never encode, so they carry no hash."
      [ tier1; tier2; tier3; launchers ]

  let portabilityCallout =
    Fuaran.callout
      "rosetta-portability"
      { Defaults.callout with
          Heading = Some(TextSource.Literal "Design it once, run it anywhere.")
          Body =
            TextSource.Literal
              "Because the app is a portable wire value – not framework-bound code – the same design renders on any conformant host, from a .NET or Python service to the browser, and outlives any single framework." }
    |> Node.withTone ToneVariant.Brand
    |> Exhibit.part "rosetta-portability"

  let breakItButton =
    (if model.BreakIt then
       Fuaran.primaryButton
     else
       Fuaran.secondaryButton)
      "rosetta-breakit-btn"
      { Defaults.button<Msg> with
          Label =
            TextSource.Literal(
              if model.BreakIt then
                "Hide the naïve serialiser"
              else
                "Break it – add a naïve serialiser"
            )
          OnClick = Action.dispatch Msg.ToggleBreakIt }
    |> Exhibit.part "rosetta-breakit-btn"

  let breakItChildren =
    if model.BreakIt then
      [ breakItButton
        Fuaran.callout
          "rosetta-breakit-note"
          { Defaults.callout with
              Body =
                TextSource.Literal
                  "The naïve host builds the same tree but formats floats with a fixed one-decimal rule (1280 → \"1280.0\"). Canonical bytes demand the shortest round-tripping form (1280 → \"1280\"). One wrong byte, one broken hash – that is exactly what the conformance corpus enforces." }
        |> Node.withTone ToneVariant.Warning ]
    else
      [ breakItButton ]

  let breakItPanel =
    Fuaran.box
      "rosetta-breakit"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
          Role = BoxRole.Group
          Children = breakItChildren }
    |> Node.withSurface SurfaceRole.Region
    |> Node.withAppearance Appearance.Outline
    |> Exhibit.part "rosetta-breakit"

  let honestyBox =
    Fuaran.box
      "px-honesty-rosetta"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "How honest is this?")
          Children =
            [ Exhibit.pointsTree
                "rosetta-honesty-list"
                [ "The language tabs are projections of the exemplar's canonical wire through the same source projector the playground runs – not live in-browser compilers, and not per-page templates. Editing a value re-encodes the wire and re-projects it; the TypeScript, Python and F# tabs are the projector's conformance-gated forms, whose source re-encodes byte-identically. Visual Basic is shown in two dialects (the fluent factory and XML literals) – one language, two ways to author the same tree."
                  "The F# hash is computed by the real Fuaran.UI canonical encoder compiled to JavaScript via Fable. The parity claim is about the wire bytes, not about shipping an F# compiler to the browser."
                  "Tier 1 – independent live encoders. TypeScript, Python, Rust, and Go are from-scratch encoders that re-derive the same bytes: TypeScript in Web Crypto, Python as CPython compiled to WebAssembly (Pyodide), Rust as the certified reference core compiled to wasm32 (its additive encode export builds its own tree from the six holes), and Go as its stdlib-only codec compiled GOOS=js GOARCH=wasm. Five implementations, one set of bytes, live."
                  "Tier 2 – .NET authoring veneers. C# (Fuaran.UI.CSharp) and Visual Basic (both the fluent factory and the XML literals) lower to the identical Fuaran.UI tree, so their wire is byte-identical to F# by construction – not an independent re-implementation. Author in the .NET language and idiom you already know; the bytes do not change."
                  "Tier 3 – native render surfaces. Swift and Kotlin are native surfaces over the Rust reference core: they decode the wire and render it (SwiftUI / Compose) but never emit canonical bytes, so they carry no hash cell – the wire they render is the Rust hash above. Giving a decode-only surface a hash would be a lie."
                  sprintf
                    "Wire format profile: %s. The full specification and its cross-host conformance corpus live at fuaran-ui.io."
                    wireProfile ]
              Fuaran.linkSpec
                "rosetta-spec-link"
                { Defaults.link with
                    Href = Binding.Static(Some "https://fuaran-ui.io")
                    Label = TextSource.Literal "Read the wire specification at fuaran-ui.io"
                    Target = Some "_blank"
                    Rel = Some "noreferrer" } ] }
    |> Exhibit.part "honesty"

  Exhibit.frameTree
    "rosetta"
    "Rosetta"
    (Exhibit.ledeTree
      "px-lede-rosetta"
      "One app, expressed across nine host languages – F#, C#, Visual Basic, TypeScript, Python, Go, Rust, Swift, and Kotlin – and the wire bytes are identical wherever they are computed. Pick a language, edit a value, and watch every host follow.")
    [ ExhibitPatterns.interactiveWorkbench
        "rosetta-bench"
        renderedAppPanel
        [ editPanel; portabilityCallout; breakItPanel ]
      ExhibitPatterns.region "rosetta-langs" "" "" [ langTabs ]
      parityPanel ]
    honestyBox

let private view (model: Model) : TreeView<Msg> = pageTree model |> TreeView.ofTree

/// The host languages, in tab order.
let hostNames: string list = langs |> List.map (fun (name, _, _, _) -> name)

/// The page's tree with `holes` filled in and host tab `lang` selected, as it is
/// drawn before any host has answered: what the design independence page
/// encodes and hashes (Phase 3189).
let specimenTree (holes: Holes) (lang: int) : Node<obj> =
  let model, _ = init ""

  pageTree
    { model with
        Holes = holes
        ActiveLang = lang }
  |> Node.mapMsg box

let private componentSpec: Component<string, Model, Msg, RosettaEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects RosettaEffect.handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
