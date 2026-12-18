module Fuaran.Showcase.Attesor

// ============================================================================
//  Attesor – the reverse of Rosetta. Pillar: "one wire, many worlds".
//
//  Rosetta shows nine languages CONVERGING on one wire; Attesor runs the arrow
//  the other way: paste canonical wire JSON at the top, and read it back as
//  idiomatic source in each of the nine host languages beneath – plus the
//  rendered app itself, because the wire IS an app, not a description of one.
//
//  The projector is the playground's own multi-language source projector
//  (`Fuaran.Live.Projection`, Phase 329 lineage), linked into this entry
//  together with the pure JSON model it walks (JsonValue/JsonHost – no
//  transport, no key machinery; the showcase's no-key-egress guarantee holds).
//
//  Honesty (mirrors docs/PROJECTION_FIDELITY.md): the TypeScript leg is a
//  verified byte-round-trip – the generated source is executed in the
//  conformance harness and asserted to rebuild identical bytes. The other legs
//  are idiomatic projections ("how it would look written in…"), not certified
//  compilers; the footer says so on the page.
//
//  Emitter-lock note: this page hand-authors NO wire. The exemplar is built
//  from the real `Fuaran.*` constructors and encoded by the real
//  `CanonicalJson` at runtime (canon-by-construction); pasted input is decoded
//  by the real strict-plus-lenient `Fuaran.UI.Ops.JsonDecode` and re-encoded
//  canonically before projection, so the projections always walk canonical
//  bytes and a decode reject keeps the last good wire (the site's
//  last-good-tree convention).
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module Decode = Fuaran.UI.Ops.JsonDecode
module Projection = Fuaran.Live.Projection

// ─── small JS interop ────────────────────────────────────────────────────────

[<Emit("JSON.stringify(JSON.parse($0), null, 2)")>]
let private prettyJson (s: string) : string = jsNative

// ─── The exemplar wire (canon-by-construction, never hand-authored) ──────────

let private metric (id: string) (label: string) (value: float) (tone: ToneVariant) : Node<obj> =
  Fuaran.metric
    id
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value) }
  |> Node.withTone tone

let private exemplar: Node<obj> =
  Fuaran.box
    "at-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Team pulse")
        Children =
          [ Fuaran.box
              "at-strip"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ metric "at-deploys" "Deploys this week" 27.0 ToneVariant.Brand
                      metric "at-incidents" "Open incidents" 0.0 ToneVariant.Success ] }
            Fuaran.markdown "at-note" "**Green** across all pipelines."
            Fuaran.callout
              "at-freeze"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Heads-up")
                  Body = TextSource.Literal "Release freeze starts Friday." }
            |> Node.withTone ToneVariant.Info
            Fuaran.primaryButton
              "at-refresh"
              { Defaults.button with
                  Label = TextSource.Literal "Refresh"
                  OnClick = Action.Chain [] } ] }

let private exemplarWire: string = CJson.encodeNode exemplar

// ─── The page ────────────────────────────────────────────────────────────────

/// The nine language tabs (the input box IS the JSON, so no JSON tab here).
let private languageTargets: (Projection.Target * string) list =
  Projection.targets |> List.filter (fun (t, _) -> t <> Projection.Target.Json)

type private Model =
  {
    Input: string
    /// The last GOOD canonical wire + its decoded tree – a reject never clears it.
    GoodWire: string
    GoodTree: Node<obj>
    DecodeErr: string
    Target: Projection.Target
  }

[<RequireQualifiedAccess>]
type private Msg =
  | Edit of string
  | Reset
  | SelectTarget of string option
  | NoOp

let private adopt (text: string) (model: Model) : Model =
  match Decode.decodeNodeObj text with
  | Error e ->
    { model with
        Input = text
        DecodeErr = sprintf "%s at %s – %s (last good wire kept below)" e.Code e.Path e.Message }
  | Ok node ->
    // Re-encode canonically: lenient-accepted shorthand normalises, so the
    // projections always walk canonical bytes.
    { model with
        Input = text
        DecodeErr = ""
        GoodTree = node
        GoodWire = CJson.encodeNode node }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Input = prettyJson exemplarWire
    GoodWire = exemplarWire
    GoodTree = exemplar
    DecodeErr = ""
    Target = Projection.Target.FSharp },
  []

let private targetKey (t: Projection.Target) : string =
  languageTargets |> List.findIndex (fun (x, _) -> x = t) |> string

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Edit text -> adopt text model, []
  | Msg.Reset -> adopt (prettyJson exemplarWire) model, []
  | Msg.SelectTarget(Some key) ->
    match languageTargets |> List.tryFind (fun (t, _) -> targetKey t = key) with
    | Some(t, _) -> { model with Target = t }, []
    | None -> model, []
  | Msg.SelectTarget None
  | Msg.NoOp -> model, []

let private honestyNotes =
  [ "The projector is the playground's real multi-language source projector walking the canonical bytes above – pure string generation, and it never crashes: an unknown shape falls through a generic path rather than throwing."
    "Fidelity is per-leg: the TypeScript projection is a verified byte-round-trip (the generated source is executed in the conformance harness and asserted to rebuild identical bytes); the other legs are idiomatic projections – how the tree would look written in each language – not certified compilers."
    "Pasted wire is decoded by the real decoder – lenient-accepted shorthand normalises to canonical bytes before projection, and a reject keeps the last good wire, never a blank page." ]

let private view (model: Model) : TreeView<Msg> =
  let wireEditor =
    Exhibit.panelTree
      "at-wire-box"
      "The wire – canonical JSON (edit or paste your own)"
      ""
      [ yield
          Fuaran.filters
            "at-wire-edit"
            [ { Name = "wire"
                Label = TextSource.Literal "Canonical wire JSON"
                Kind = FormFieldKind.textAreaControl (Binding.Static(Some model.Input), 16, Msg.Edit >> Action.dispatch) } ]
        yield
          Fuaran.secondaryButton
            "at-reset-btn"
            { Defaults.button<Msg> with
                Label = TextSource.Literal "Reset the exemplar"
                OnClick = Action.dispatch Msg.Reset }
        if model.DecodeErr <> "" then
          yield
            Fuaran.callout
              "at-err"
              { Defaults.callout with
                  Body = TextSource.Literal model.DecodeErr }
            |> Node.withTone ToneVariant.Critical ]

  let preview =
    Exhibit.panelTree
      "at-preview"
      "what this wire IS – the rendered app"
      ""
      [ model.GoodTree |> Node.mapMsg (fun _ -> Msg.NoOp) ]

  let targetOptions =
    languageTargets
    |> List.map (fun (t, label) ->
      ({ Value = targetKey t
         Label = TextSource.Literal label }
      : SelectOption))

  let projection =
    Exhibit.panelTree
      "at-projection"
      "Read it back"
      ""
      [ Fuaran.filters
          "at-tabs"
          [ { Name = "language"
              Label = TextSource.Literal "Host language"
              Kind =
                FormFieldKind.segmentedChoiceControl (
                  Binding.Static(Some targetOptions),
                  Binding.Static(Some(targetKey model.Target)),
                  Msg.SelectTarget >> Action.dispatch
                ) } ]
        // Nine hosts are a row of pills that wraps, never a bar wider than a phone.
        |> Exhibit.part "pills"
        Fuaran.codeBlockSpec
          "at-code"
          { Defaults.codeBlock with
              Code = Projection.projectTo model.Target model.GoodWire
              Language = "text"
              Copyable = true } ]

  Exhibit.frameTree
    "at"
    "Attesor – read the wire back, in nine languages"
    (Exhibit.ledeTree
      "px-lede-at"
      "Rosetta shows nine languages converging on one wire. Attesor runs the arrow the other way: paste a wire, and read it back as idiomatic source in every host language – plus the app it renders, because the wire is the app. This is portability made concrete: write a UI once, in any of the nine languages, and it ports to every other – the wire is the common form every host can read back as its own code.")
    [ wireEditor; preview; projection ]
    (Exhibit.honestyTree "px-honesty-at" "How honest is this?" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
