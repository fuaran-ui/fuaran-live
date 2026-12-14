module Fuaran.Showcase.Notarised

// ============================================================================
//  The Notarised Dashboard – an AI-built dashboard that is audit-ready by
//  construction. Pillar: "the app is a value" (its governance face).
//
//  A finance dashboard is authored across a scripted 9-turn history (7 assistant
//  turns + 2 human edits), each turn a real hash-chained `OpRecord`. Click any
//  node to open its provenance dossier – which ops created or touched it, by whom
//  (human vs assistant), and the chain hash. An audit strip shows one link per op
//  with the head hash. The tamper button genuinely rewrites a historical op's
//  payload and re-runs the SHIPPED `Verify.chain`: the strip breaks red at the
//  exact link and the doctored replay is refused, with the library's real
//  `VerificationError` shown verbatim.
//
//  Honest scope: the chain is an unkeyed SHA-256 digest, so it catches
//  corruption and a casual rewrite like the button's – NOT an attacker with
//  write access to the store, who recomputes every hash after the entry they
//  changed. So this is corruption detection, not tamper evidence, and it
//  carries no cryptographic identity of the author either. Signing is a
//  separate seam and is not shipped; the honesty panel says so rather than
//  letting the demo imply otherwise.
//
//  The view is a pure tree. "Click any node" is a resource: while the page is
//  mounted it listens for clicks on the dashboard stage, resolves the nearest
//  element carrying the renderer's published node id, and answers with that id
//  as a message.
// ============================================================================

open System
open Fable.Core
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types
open Fuaran.UI.OpStream.Abstractions

module Apply = Fuaran.UI.Ops.Apply

let private nid (s: string) : NodeId = NodeId s
let private nodeIdStr (NodeId s) : string = s

let private shortHash (h: string) : string =
  if h.Length <= 10 then h else h.Substring(0, 10)

// ─── The dashboard, as intent – tree pieces the 9-turn history builds ────────

let private metricCard (id: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private initialTree: Node<unit> =
  Fuaran.box
    "nd-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Q3 finance review")
        Children =
          [ Fuaran.callout
              "nd-note"
              { Defaults.callout with
                  Heading = None
                  Body = TextSource.Literal "Drafted by the assistant; figures pending finance review." }
            |> Node.withTone ToneVariant.Subdued ] }

// ─── The recorded 9-turn history – real TreeOps, mixed authorship ────────────

type private Turn =
  { Op: TreeOp<unit>
    Actor: Actor
    Label: string }

let private assistant = Actor.Agent("assistant", "1", "author")
let private analyst = Actor.Human "finance"

let private wireStr (s: string) : PropValue = PropValue.Wire(JStr s)

let private turns: Turn list =
  [ { Op = TreeOp.InsertChild(nid "nd-root", metricCard "nd-rev" "Revenue" "£0")
      Actor = assistant
      Label = "Add a Revenue metric" }
    { Op = TreeOp.UpdateProp(nid "nd-rev-v", "Text", wireStr "£2.4M")
      Actor = assistant
      Label = "Fill in revenue" }
    { Op = TreeOp.InsertChild(nid "nd-root", metricCard "nd-margin" "Gross margin" "61%")
      Actor = assistant
      Label = "Add a Gross margin metric" }
    { Op = TreeOp.InsertChild(nid "nd-root", metricCard "nd-opex" "Operating expense" "£1.1M")
      Actor = assistant
      Label = "Add an Operating expense metric" }
    { Op =
        TreeOp.InsertChild(
          nid "nd-root",
          Fuaran.callout
            "nd-runway"
            { Defaults.callout with
                Heading = Some(TextSource.Literal "Runway")
                Body = TextSource.Literal "14 months at the current burn rate." }
          |> Node.withTone ToneVariant.Info
        )
      Actor = assistant
      Label = "Add a Runway callout" }
    { Op = TreeOp.UpdateProp(nid "nd-margin-v", "Text", wireStr "58%")
      Actor = analyst
      Label = "Finance corrects the gross margin" }
    { Op =
        TreeOp.InsertChild(
          nid "nd-root",
          Fuaran.callout
            "nd-headline"
            { Defaults.callout with
                Heading = Some(TextSource.Literal "Headline")
                Body = TextSource.Literal "Revenue up 12% QoQ; margin holding above 55%." }
          |> Node.withTone ToneVariant.Brand
        )
      Actor = assistant
      Label = "Add a headline callout" }
    { Op = TreeOp.UpdateProp(nid "nd-rev-v", "Text", wireStr "£2.41M")
      Actor = assistant
      Label = "Revise revenue after reconciliation" }
    { Op = TreeOp.UpdateProp(nid "nd-runway", "Body", wireStr "Runway 15 months after the finance-reviewed opex.")
      Actor = analyst
      Label = "Finance signs off the runway note" } ]

let private turnCount = List.length turns

// ─── Reconstruct the verified final dashboard (fold the shipped apply engine) ─

let private finalTree: Node<unit> =
  (initialTree, turns)
  ||> List.fold (fun tree t ->
    match Apply.apply t.Op tree with
    | Ok next -> next
    | Error _ -> tree)

// ─── The genuine hash-chained op-records + Verify.chain ──────────────────────

let private streamId = "notarised-q3"
let private baseTs = 1719792000L // fixed epoch so the exhibit is deterministic

/// Build the real chain: each record's `Hash` is `HashChain.computeHash` over its
/// canonical pre-image (prev-hash + op + seq + timestamp + actor), exactly as a
/// live op-stream sink records it.
let private cleanRecords: OpRecord<unit> list =
  (([], HashChain.genesisPreviousHash), List.indexed turns)
  ||> List.fold (fun (acc, prev) (i, t) ->
    let seq = i + 1
    let ts = DateTimeOffset.FromUnixTimeSeconds(baseTs + int64 i * 3600L)
    let h = HashChain.computeHash prev t.Op seq ts t.Actor None OpResultEnvelope.Success

    let record: OpRecord<unit> =
      { StreamId = streamId
        Sequence = seq
        PreviousHash = prev
        Hash = h
        Op = t.Op
        PromptId = None
        Actor = t.Actor
        Timestamp = ts
        ResultEnvelope = OpResultEnvelope.Success }

    (acc @ [ record ], h))
  |> fst

// The tamper: turn 2 (0-based index 1) is the assistant's revenue figure. Rewrite
// its payload but leave every stored hash untouched – exactly what a quiet
// after-the-fact edit to the record would look like.
let private tamperIndex = 1
let private tamperedOp = TreeOp.UpdateProp(nid "nd-rev-v", "Text", wireStr "£9.9M")

let private tamperedRecords: OpRecord<unit> list =
  cleanRecords
  |> List.mapi (fun i r -> if i = tamperIndex then { r with Op = tamperedOp } else r)

let private headHash = (List.last cleanRecords).Hash

/// The first broken link (1-based sequence) + the verbatim library error, or None
/// on a clean chain – straight from the shipped `Verify.chain`.
let private verifyBreak (records: OpRecord<unit> list) : (int * string) option =
  match Verify.chain records with
  | Ok() -> None
  // Core reports `expected` = the hash recomputed from the record's fields,
  // `actual` = the hash stored on the (tampered) record.
  | Error(VerificationError.HashMismatch(seq, expected, actual)) ->
    Some(seq, sprintf "HashMismatch at op %d – stored %s, recomputed %s" seq (shortHash actual) (shortHash expected))
  | Error(VerificationError.PreviousHashMismatch(seq, _, _)) ->
    Some(seq, sprintf "PreviousHashMismatch at op %d – the chain link is broken" seq)
  | Error(VerificationError.OutOfOrder(expected, actual)) ->
    Some(actual, sprintf "OutOfOrder – expected op %d, got %d" expected actual)

// ─── Node → ops index (the dossier's data) ───────────────────────────────────

let private opTarget (op: TreeOp<unit>) : (string * string) option =
  match op with
  | TreeOp.InsertChild(_, child) -> Some(child.Id, "created")
  | TreeOp.UpdateProp(n, path, PropValue.Wire(JStr v)) -> Some(nodeIdStr n, sprintf "set %s = %s" path v)
  | TreeOp.UpdateProp(n, path, _) -> Some(nodeIdStr n, "set " + path)
  | TreeOp.RemoveNode n -> Some(nodeIdStr n, "removed")
  | TreeOp.UpdateStyle(n, _) -> Some(nodeIdStr n, "restyled")
  | _ -> None

type private DossierRow =
  { Turn: int
    Actor: Actor
    Relation: string
    Hash: string }

let private dossierFor (records: OpRecord<unit> list) (nodeId: string) : DossierRow list =
  List.indexed turns
  |> List.choose (fun (i, t) ->
    match opTarget t.Op with
    | Some(tid, rel) when tid = nodeId ->
      Some
        { Turn = i + 1
          Actor = t.Actor
          Relation = rel
          Hash = (List.item i records).Hash }
    | _ -> None)

// ─── The click resource on the dashboard stage ───────────────────────────────

/// The attribute that marks the dashboard stage the click resource listens on.
[<Literal>]
let private StageAttr = "data-nd-stage"

// One delegated listener on the document, so it holds whether or not the stage
// has mounted yet: a click inside the stage answers with the innermost element's
// published node id (`data-fuaran-node-id`), and every other click is ignored.
[<Emit("""(function(onNode){
  var listener = function(e){
    var t = e.target;
    if (!t || !t.closest || !t.closest('[data-nd-stage]')) return;
    var el = t.closest('[data-fuaran-node-id]');
    if (el) onNode(el.getAttribute('data-fuaran-node-id'));
  };
  document.addEventListener('click', listener);
  return function(){ document.removeEventListener('click', listener); };
})($0)""")>]
let private listenForNodeClicks (onNode: string -> unit) : (unit -> unit) = jsNative

type private Model =
  { Tampered: bool
    Selected: string option }

[<RequireQualifiedAccess>]
type private Msg =
  | Tamper
  | Restore
  | Select of string
  | CloseDossier
  | NoOp

[<RequireQualifiedAccess>]
type private NotarisedResource = | NodeClicks

let private startResource (_key: ResourceKey) (res: NotarisedResource) : Started<Msg> =
  match res with
  | NotarisedResource.NodeClicks ->
    { Invocation =
        { Kind = "notarised/node-clicks"
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          let stop = listenForNodeClicks (Msg.Select >> emit "clicked")

          { new IDisposable with
              member _.Dispose() = stop () } }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Tampered = false; Selected = None }, []

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Tamper -> { model with Tampered = true }, []
  | Msg.Restore -> { model with Tampered = false }, []
  | Msg.Select id -> { model with Selected = Some id }, []
  | Msg.CloseDossier -> { model with Selected = None }, []
  | Msg.NoOp -> model, []

// ─── View helpers ────────────────────────────────────────────────────────────

let private actorBadge (id: string) (a: Actor) : Node<Msg> =
  let label, tone =
    match a with
    | Actor.Human _ -> "finance", ToneVariant.Warning
    | Actor.Agent _ -> "assistant", ToneVariant.Info

  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private stage: Node<Msg> =
  Fuaran.box
    "nd-stage"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Group
        Children = [ finalTree |> Node.mapMsg (fun () -> Msg.NoOp) ] }
  |> Node.withExtraAttribute StageAttr "true"

let private strip (records: OpRecord<unit> list) (brk: (int * string) option) : Node<Msg> =
  row
    "nd-strip"
    [ for i in 0 .. turnCount - 1 do
        let seq = i + 1

        let tone =
          match brk with
          | Some(bseq, _) when seq = bseq -> ToneVariant.Critical
          | Some(bseq, _) when seq > bseq -> ToneVariant.Subdued
          | _ -> ToneVariant.Success

        let onClick =
          match opTarget (List.item i turns).Op with
          | Some(tid, _) -> Action.dispatch (Msg.Select tid)
          | None -> Action.none

        Fuaran.secondaryButton
          (sprintf "nd-link-%d" seq)
          { Defaults.button with
              Label = TextSource.Literal(string seq)
              OnClick = onClick }
        |> Node.withTone tone
        |> Node.withTooltip (TextSource.Literal(sprintf "op %d · %s" seq (shortHash (List.item i records).Hash))) ]

let private banner (brk: (int * string) option) : Node<Msg> =
  match brk with
  | None ->
    Fuaran.callout
      "nd-banner"
      { Defaults.callout with
          Heading = Some(TextSource.Literal "✓ Chain verified")
          Body = TextSource.Literal(sprintf "%d links · head %s" turnCount (shortHash headHash)) }
    |> Node.withTone ToneVariant.Success
  | Some(_, msg) ->
    Fuaran.callout
      "nd-banner"
      { Defaults.callout with
          Heading = Some(TextSource.Literal "✗ Doctored replay refused – Verify.chain failed:")
          Body = TextSource.Literal msg }
    |> Node.withTone ToneVariant.Critical

let private dossier (records: OpRecord<unit> list) (brk: (int * string) option) (selected: string option) : Node<Msg> =
  match selected with
  | None ->
    Fuaran.text "nd-dossier-hint" "Click any figure or card in the dashboard to open its provenance dossier."
    |> Node.withRole StyleRole.Caption
  | Some id ->
    let rows = dossierFor records id

    let body =
      if List.isEmpty rows then
        [ Fuaran.text
            "nd-dossier-empty"
            "No op directly addresses this node – it was introduced within a parent insert."
          |> Node.withRole StyleRole.Caption ]
      else
        [ for r in rows ->
            let broken =
              match brk with
              | Some(bseq, _) -> r.Turn = bseq
              | None -> false

            row
              (sprintf "nd-drow-%d" r.Turn)
              [ Fuaran.badge (sprintf "nd-drow-turn-%d" r.Turn) { Label = TextSource.Literal(sprintf "op %d" r.Turn) }
                |> Node.withTone (if broken then ToneVariant.Critical else ToneVariant.Default)
                actorBadge (sprintf "nd-drow-actor-%d" r.Turn) r.Actor
                Fuaran.text (sprintf "nd-drow-rel-%d" r.Turn) r.Relation
                Fuaran.markdown (sprintf "nd-drow-hash-%d" r.Turn) ("`" + shortHash r.Hash + "`") ] ]

    Fuaran.card
      "nd-dossier"
      { Defaults.card with
          Heading = Some(TextSource.Literal id)
          Children =
            body
            @ [ Fuaran.tertiaryButton
                  "nd-dossier-close"
                  { Defaults.button with
                      Label = TextSource.Literal "Close the dossier"
                      OnClick = Action.dispatch Msg.CloseDossier } ] }

let private controls (tampered: bool) : Node<Msg> =
  row
    "nd-controls"
    [ yield
        Fuaran.primaryButton
          "nd-tamper"
          { Defaults.button with
              Label = TextSource.Literal "Tamper: rewrite the revenue op (£2.4M → £9.9M)"
              OnClick = Action.dispatch Msg.Tamper
              Disabled = (if tampered then Some(Binding.Static(Some true)) else None) }
        |> Node.withTone ToneVariant.Critical
      if tampered then
        yield
          Fuaran.tertiaryButton
            "nd-restore"
            { Defaults.button with
                Label = TextSource.Literal "Restore the record"
                OnClick = Action.dispatch Msg.Restore } ]

let private honestyNotes: string list =
  [ "Every turn is a real hash-chained op-record: the hash is computed over the operation, its sequence, timestamp, and author, linked to the previous hash. The dossier and audit strip read that chain directly."
    "The tamper genuinely rewrites a historical op's payload and re-runs the shipped Verify.chain – the red link and the error text are the library's actual output, not a staged failure. The doctored replay is refused. Note what the button does: it rewrites one op and leaves the following hashes in place, which is what corruption or a careless edit looks like. Someone with write access to the store would recompute those hashes, so the chain is corruption detection rather than tamper evidence."
    "Authorship is mixed and accountable: two of the nine turns are human edits, colour-coded throughout. The chain links the record together, but it proves nothing about the cryptographic identity of the author – signing is a separate seam and is not shipped, so this page claims a checkable record rather than an attested one."
    "The op-stream is the compliance artefact. The same value-not-code property runs through the [app-is-a-value](#/pillar/value) story across the site." ]

let private view (model: Model) : TreeView<Msg> =
  let records = if model.Tampered then tamperedRecords else cleanRecords
  let brk = verifyBreak records

  Exhibit.frameTree
    "nd"
    "The Notarised Dashboard"
    (Exhibit.ledeTree
      "px-lede-nd"
      "Every element of this AI-built dashboard carries its provenance – which op created it, when, by whom. Try to tamper with the history and watch the chain catch you.")
    [ Fuaran.badge "nd-built-label" { Label = TextSource.Literal "Built by AI in 9 turns · 2 human edits" }
      |> Node.withTone ToneVariant.Subdued
      Fuaran.box
        "nd-split"
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
            Role = BoxRole.Group
            Children = [ stage; dossier records brk model.Selected ] }
      banner brk
      strip records brk
      controls model.Tampered ]
    (Exhibit.honestyMarkdownTree "px-honesty-nd" "Audit-ready by construction" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NotarisedResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map [ ResourceKey [ "node-clicks" ], NotarisedResource.NodeClicks ]
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun (_: NoEffect) -> invalidOp "the page performs no effects") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
