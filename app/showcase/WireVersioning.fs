module Fuaran.Showcase.WireVersioning

// ============================================================================
//  The Versioning Envelope – one wire, many *versions*. Pillar: "one wire, many
//  worlds".
//
//  One artefact is stamped with the schema profile that authored it (core@1.2)
//  and put on the wire in a `$profile` / `$payload` envelope. Three hosts, each
//  speaking a different profile, read the SAME bytes and negotiate:
//
//   • core@1.2 (Current) – decodes everything, renders the whole app.
//   • core@1.0 (Behind)  – meets a kind minted in 1.2 (LiveTicker) it does not
//     understand; must-ignore-but-preserve keeps it verbatim, renders the rest,
//     and the whole artefact still round-trips byte-for-byte (nothing lost).
//   • core@2.0 (Foreign) – a different major is a hard wall; refuse, never
//     silently mis-decode.
//
//  Everything here runs the REAL `Fuaran.Core.Wire.Versioning` substrate: the
//  canonical envelope bytes, `negotiate`, `decodeTolerant` / `reencode`, and the
//  computed `classify` / `bump` (additive → minor, breaking → major). No fakery.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

// ─── the real versioning engine (Fuaran.Core.Wire.Versioning) ────────────────

module private Engine =

  open Fuaran.Core

  type Widget =
    | WMetric of label: string * value: int
    | WCallout of heading: string * body: string
    | WTicker of label: string * symbol: string

  type Slot =
    | Known of Widget
    | Preserved of kind: string * bytes: string

  type Negotiation =
    | Current
    | Behind
    | Foreign

  type HostView =
    { Profile: string
      Negotiation: Negotiation
      Slots: Slot list
      RoundTripsExact: bool
      Reason: string }

  // The authored app, stamped core@1.2. `LiveTicker` is the kind minted in 1.2 –
  // the one an older core@1.0 host will not understand.
  let private metricJ l (v: int) =
    Canonical.typed "Metric" [ "label", JStr l; "value", JInt v ]

  let private calloutJ h b =
    Canonical.typed "Callout" [ "heading", JStr h; "body", JStr b ]

  let private tickerJ l s =
    Canonical.typed "LiveTicker" [ "label", JStr l; "symbol", JStr s ]

  let private appPayload =
    JArr
      [ metricJ "Revenue" 128000
        calloutJ "All systems nominal" "Nightly batch finished at 02:14 with no retries."
        tickerJ "FUARAN" "up 2.3% today" ]

  let private authored =
    match Versioning.Capability.tryParse "core@1.2" with
    | Ok p -> p
    | Error _ -> Versioning.Capability.coreV1

  let private envelope: Versioning.Envelope =
    { Profile = authored
      Payload = appPayload }

  /// The one artefact on the wire – canonical bytes carrying `$profile` + `$payload`.
  let envelopeBytes = Versioning.render envelope
  let authoredText = Versioning.Capability.render authored

  /// One member of `el`, read by Core's typed decoder; the refusal as its sentence.
  let private member' (name: string) (d: Decoder<'T>) (el: JVal) : Result<'T, string> =
    Decoder.describing (Decoder.field name d) el

  let private tagOf (el: JVal) = member' "$type" Decoder.str el

  let private decodeWidget (el: JVal) : Result<Widget, string> =
    tagOf el
    |> Result.bind (fun tag ->
      match tag with
      | "Metric" ->
        member' "label" Decoder.str el
        |> Result.bind (fun l -> member' "value" Decoder.int el |> Result.map (fun v -> WMetric(l, v)))
      | "Callout" ->
        member' "heading" Decoder.str el
        |> Result.bind (fun h -> member' "body" Decoder.str el |> Result.map (fun b -> WCallout(h, b)))
      | "LiveTicker" ->
        member' "label" Decoder.str el
        |> Result.bind (fun l -> member' "symbol" Decoder.str el |> Result.map (fun s -> WTicker(l, s)))
      | other -> Error("unrecognised kind: " + other))

  let private encodeWidget (w: Widget) : JVal =
    match w with
    | WMetric(l, v) -> metricJ l v
    | WCallout(h, b) -> calloutJ h b
    | WTicker(l, s) -> tickerJ l s

  // A consumer profile's known-kind set: core@1.0 knows two kinds; the additive
  // 1.2 bump added LiveTicker, so a 1.2+ host knows all three.
  let private knownAt (p: Versioning.Capability) : Set<string> =
    if p.Major = 1 && p.Minor >= 2 then
      set [ "Metric"; "Callout"; "LiveTicker" ]
    else
      set [ "Metric"; "Callout" ]

  /// Read the one wire artefact as a host speaking `consumerText`, running the
  /// real negotiate + tolerant-decode path.
  let hostView (consumerText: string) : HostView =
    let consumer =
      match Versioning.Capability.tryParse consumerText with
      | Ok p -> p
      | Error _ -> Versioning.Capability.coreV1

    match Versioning.parse envelopeBytes with
    | Error e ->
      { Profile = consumerText
        Negotiation = Foreign
        Slots = []
        RoundTripsExact = false
        Reason = "unreadable wire: " + Versioning.EnvelopeRefusal.describe e }
    | Ok env ->
      match Versioning.negotiate consumer env.Profile with
      | Versioning.Foreign a ->
        { Profile = consumerText
          Negotiation = Foreign
          Slots = []
          RoundTripsExact = false
          Reason =
            sprintf
              "authored %s · this host speaks %s – a different major is a hard wall. Cross it with a migration shim, never a silent mis-read."
              (Versioning.Capability.render a)
              consumerText }
      | comp ->
        let known = knownAt consumer
        let isKnown k = Set.contains k known

        let items =
          match env.Payload with
          | JArr xs -> xs
          | x -> [ x ]

        let decoded =
          items
          |> List.map (fun el -> el, Versioning.decodeTolerant tagOf isKnown decodeWidget el)

        let slots =
          decoded
          |> List.map (fun (el, r) ->
            match r with
            | Ok(Versioning.Known w) -> Known w
            | Ok(Versioning.Unknown u) -> Preserved(u.Kind, Canonical.write Rendering.CrossHost u.Payload)
            | Error _ -> Preserved("malformed", Canonical.write Rendering.CrossHost el))

        // Does the old host round-trip the WHOLE artefact byte-for-byte –
        // re-emitting what it renders AND the unknown kind it preserved?
        let reencoded =
          JArr(
            decoded
            |> List.map (fun (el, r) ->
              match r with
              | Ok d -> Versioning.reencode encodeWidget d
              | Error _ -> el)
          )

        let roundTrips =
          Canonical.write Rendering.CrossHost reencoded = Canonical.write Rendering.CrossHost env.Payload

        let neg =
          match comp with
          | Versioning.Current -> Current
          | _ -> Behind

        { Profile = consumerText
          Negotiation = neg
          Slots = slots
          RoundTripsExact = roundTrips
          Reason = "" }

  // The computed version story: adding a kind is additive → minor bump; removing
  // one is breaking → major bump. Both derived by the real `classify` / `bump`.
  let private describe (before: string list) (after: string list) (baseP: Versioning.Capability) : string * string =
    let ev = Versioning.classify (Set.ofList before) (Set.ofList after)

    let cls =
      match ev with
      | Versioning.Evolution.Additive _ -> "additive → minor bump"
      | Versioning.Evolution.Breaking _ -> "breaking → major bump"

    cls, Versioning.Capability.render (Versioning.bump baseP ev)

  let additiveStory =
    describe
      [ "Metric"; "Callout" ]
      [ "Metric"; "Callout"; "LiveTicker" ]
      { Versioning.Capability.coreV1 with
          Minor = 1 }

  let breakingStory =
    describe
      [ "Metric"; "Callout" ]
      [ "Callout" ]
      { Versioning.Capability.coreV1 with
          Minor = 9 }

// ─── the UI (renders each host's real negotiation outcome) ───────────────────

let private widgetNode (i: int) (w: Engine.Widget) : Node<unit> =
  match w with
  | Engine.WMetric(l, v) ->
    Fuaran.metric
      (sprintf "wv-w-%d" i)
      { Defaults.metric with
          Label = TextSource.Literal l
          Value = Binding.Static(Some(float v))
          Format = CellFormat.Number(Some 0, None) }
    |> Node.withTone ToneVariant.Brand
  | Engine.WCallout(h, b) ->
    Fuaran.callout
      (sprintf "wv-w-%d" i)
      { Defaults.callout with
          Heading = Some(TextSource.Literal h)
          Body = TextSource.Literal b }
    |> Node.withTone ToneVariant.Default
  | Engine.WTicker(l, s) ->
    Fuaran.callout
      (sprintf "wv-w-%d" i)
      { Defaults.callout with
          Heading = Some(TextSource.Literal l)
          Body = TextSource.Literal s }
    |> Node.withTone ToneVariant.Success

let private slotView (prefix: string) (i: int) (slot: Engine.Slot) : Node<unit> =
  match slot with
  | Engine.Known w -> widgetNode i w |> fun n -> { n with Id = prefix + n.Id }
  | Engine.Preserved(kind, bytes) ->
    Fuaran.box
      (sprintf "%swv-preserved-%d" prefix i)
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 6)
          Role = BoxRole.Group
          Heading = Some(TextSource.Literal(sprintf "⬚ %s – a kind from core@1.2" kind))
          Children =
            [ Fuaran.text
                (sprintf "%swv-preserved-note-%d" prefix i)
                "This host can't render it, so it holds the bytes verbatim rather than dropping them:"
              |> Node.withRole StyleRole.Caption
              Fuaran.codeBlock (sprintf "%swv-preserved-bytes-%d" prefix i) "json" bytes ] }
    |> Node.withSurface SurfaceRole.Sunken

let private negBadge (id: string) (n: Engine.Negotiation) : Node<unit> =
  let tone, label =
    match n with
    | Engine.Current -> ToneVariant.Success, "Current – decodes fully"
    | Engine.Behind -> ToneVariant.Warning, "Behind – tolerated"
    | Engine.Foreign -> ToneVariant.Critical, "Foreign – refused"

  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private hostCard (consumerText: string) : Node<unit> =
  let hv = Engine.hostView consumerText
  let prefix = "wv-" + consumerText.Replace("@", "-").Replace(".", "-") + "-"

  let body =
    match hv.Negotiation with
    | Engine.Foreign ->
      [ Fuaran.callout
          (prefix + "refusal")
          { Defaults.callout with
              Body = TextSource.Literal hv.Reason }
        |> Node.withTone ToneVariant.Critical ]
    | _ ->
      [ yield! hv.Slots |> List.mapi (slotView prefix)
        if hv.Negotiation = Engine.Behind then
          yield
            Fuaran.text
              (prefix + "roundtrip")
              (if hv.RoundTripsExact then
                 "✓ the whole artefact round-trips byte-for-byte – the preserved kind is not lost"
               else
                 "✗ round-trip mismatch")
            |> Node.withTone (
              if hv.RoundTripsExact then
                ToneVariant.Success
              else
                ToneVariant.Critical
            ) ]

  Fuaran.card
    (prefix + "host")
    { Defaults.card with
        Heading = Some(TextSource.Literal consumerText)
        Children = negBadge (prefix + "badge") hv.Negotiation :: body }

let private honestyNotes =
  [ "Every outcome runs the real Fuaran.Core.Wire.Versioning substrate in your browser: the canonical $profile/$payload envelope above, negotiate, decodeTolerant / reencode, and classify / bump. Nothing is scripted."
    "The core@1.0 host genuinely does not know the LiveTicker kind, so it preserves those bytes verbatim – and the byte-for-byte round-trip check proves the artefact survives intact through a host that can't render all of it."
    "The core@2.0 refusal is the negotiate result, not a caught error: a different major is declared incompatible before any decode, so the host never mis-interprets bytes it wasn't built for."
    "Same substrate as [Rosetta](#/demo/rosetta) – there the design outlives the language; here it outlives the schema version." ]

let private pageTree: Node<unit> =
  let additiveClass, additiveResult = Engine.additiveStory
  let breakingClass, breakingResult = Engine.breakingStory

  let artefact =
    Exhibit.panelTree
      "wv-artefact"
      "The artefact on the wire"
      (sprintf "$profile: %s" Engine.authoredText)
      [ Fuaran.codeBlock "wv-artefact-bytes" "json" Engine.envelopeBytes ]

  let hosts =
    Exhibit.panelTree
      "wv-hosts"
      "Three versions read it"
      ""
      [ Fuaran.box
          "wv-host-row"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
              Role = BoxRole.Group
              Children = [ hostCard "core@1.2"; hostCard "core@1.0"; hostCard "core@2.0" ] } ]

  let evolution =
    Exhibit.panelTree
      "wv-evolution"
      "Why those version numbers?"
      "\"Is this change breaking?\" is computed from the schema delta, not a reviewer's opinion – no removed kinds is additive, any removal is breaking."
      [ Fuaran.markdown
          "wv-evolution-list"
          (sprintf
            "- **Add LiveTicker:** %s → %s\n- **Remove Metric:** %s → %s"
            additiveClass
            additiveResult
            breakingClass
            breakingResult) ]

  Exhibit.frameTree
    "wv"
    "The Versioning Envelope"
    (Exhibit.ledeTree
      "px-lede-wv"
      "One artefact, stamped with the schema that authored it, put on the wire once. Three hosts – each speaking a different version – read the same bytes. The one behind gracefully degrades and preserves what it can't render; a breaking version is refused outright, never silently mis-read. This is how a design outlives not just any framework, but schema change itself.")
    [ artefact; hosts; evolution ]
    (Exhibit.honestyMarkdownTree "px-honesty-wv" "How honest is this?" honestyNotes)

let private componentSpec: Component<string, unit, unit, NoEffect, NoResource, TreeView<unit>> =
  Component.plain (fun _ -> (), []) (fun () () -> (), []) (fun () -> Map.empty) (fun () -> TreeView.ofTree pageTree)

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
