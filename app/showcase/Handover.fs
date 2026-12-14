module Fuaran.Showcase.Handover

// ============================================================================
//  The Handover — copy what you are LOOKING at (Phase 1126).
//  Pillar: "intent, not implementation".
//
//  A copy button whose payload is a literal the author typed is a copy button
//  that copies yesterday's value. The clipboard action's payload is a
//  `TextSource`, so what a reader copies may be a bound value or a computed
//  reference rather than only a fixed string — and a bound payload RESOLVES AT
//  DISPATCH TIME, through the same binding resolver the surrounding tree renders
//  through. So the copied text is what the reader was looking at when they
//  asked, not what the document held when it was decoded.
//
//  THE CASE WAS WIDENED, NOT JOINED. There is no `WriteToClipboardBound` sibling
//  beside the literal one: two cases for one intent is the permanent
//  near-synonym pair the vocabulary charter exists to forbid, and a source break
//  the compiler names once is cheaper than a vocabulary that stays ambiguous
//  forever. The wire did not move for a literal payload — a literal is
//  canonically the bare JSON string, so a pre-existing document is byte-identical
//  — and it is the construction sites that break, at compile time.
//
//  THERE IS DELIBERATELY NO CLIPBOARD READ. A tree that could read the clipboard
//  without a paste gesture is a keylogger-adjacent capability. Paste is
//  user-initiated by construction, and that is the boundary — which is why the
//  file-upload kind can accept a paste and no action can ask for one.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── state ───────────────────────────────────────────────────────────────────

let private kIncident = "handover.incident"
let private kSeverity = "handover.severity"
let private kOwner = "handover.owner"
let private kNote = "handover.note"

let private initialIncident = "INC-4471"
let private initialOwner = "Mhairi (late shift)"

let private initialNote =
  "Replica lag peaked at 41s at 03:12 and is back under 2s. Root cause is the nightly reindex overlapping the batch window. Do not restart the follower — it is catching up cleanly."

let private option (value: string) : SelectOption =
  { Value = value
    Label = TextSource.Literal value }

type private Model =
  { Incident: string
    Owner: string
    Note: string }

[<RequireQualifiedAccess>]
type private Msg =
  | SetIncident of string
  | SetOwner of string
  | SetNote of string
  | NoOp

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Incident = initialIncident
    Owner = initialOwner
    Note = initialNote },
  []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetIncident v -> { model with Incident = v }, []
  | Msg.SetOwner v -> { model with Owner = v }, []
  | Msg.SetNote v -> { model with Note = v }, []
  | Msg.NoOp -> model, []

/// The shift-handover card. Every field is editable and every field's value is
/// the model's, which the view furnishes under the State keys the copy buttons
/// beside them name — which is what makes those buttons worth anything.
let private card (model: Model) : Node<Msg> =
  Fuaran.form
    "hv-form"
    { Defaults.form with
        SubmitLabel = TextSource.Literal "Close the handover"
        OnSubmit = Action.Chain []
        Fields =
          [ { Id = "hv-incident"
              Label = TextSource.Literal "Incident reference"
              Kind = FormFieldKind.textControl (Binding.Static(Some model.Incident), Msg.SetIncident >> Action.dispatch)
              Required = true
              Help = Some(TextSource.Literal "Edit it, then press the copy button beside it.")
              Rule = None
              Affordance = None }
            { Id = "hv-severity"
              Label = TextSource.Literal "Severity"
              Kind =
                FormFieldKind.choiceDeclarative
                  (Binding.Static(Some [ option "SEV-1"; option "SEV-2"; option "SEV-3" ]))
                  (Binding.State(kSeverity, Some "SEV-2"))
              Required = true
              Help = None
              Rule = None
              Affordance = None }
            { Id = "hv-owner"
              Label = TextSource.Literal "Handing over to"
              Kind = FormFieldKind.textControl (Binding.Static(Some model.Owner), Msg.SetOwner >> Action.dispatch)
              Required = true
              Help = None
              Rule = None
              Affordance = None }
            { Id = "hv-note"
              Label = TextSource.Literal "What the next shift needs to know"
              Kind = FormFieldKind.textAreaControl (Binding.Static(Some model.Note), 4, Msg.SetNote >> Action.dispatch)
              Required = false
              Help = None
              Rule = None
              Affordance = None } ] }

/// The State keys the bound readers name, furnished from the model as plain
/// strings. A furnished value wins over a declared default, so the copy buttons
/// and the read-out resolve what the reader has typed.
let private sourcesOf (model: Model) : BindingSources =
  { BindingSources.empty with
      State =
        Map.ofList
          [ kIncident, box model.Incident
            kOwner, box model.Owner
            kNote, box model.Note ] }

/// A copy button whose payload is BOUND. It carries no text of its own: what it
/// puts on the clipboard is whatever the key holds at the moment it is pressed
/// (the field's own initial value until the reader edits it).
let private copyBound (id: string) (label: string) (key: string) (initial: string) (hint: string) : Node<unit> =
  Fuaran.secondaryButton
    id
    { Defaults.button with
        Label = TextSource.Literal label
        Icon = Some "copy"
        Tooltip = Some(TextSource.Literal hint)
        OnClick = Action.WriteToClipboard(TextSource.Bound(Binding.State(key, Some initial))) }

/// A copy button whose payload is a LITERAL — the shape that existed before this
/// release. It is here for the comparison: press it after editing the reference
/// above and it hands you the value the document was written with.
let private copyLiteral: Node<unit> =
  Fuaran.tertiaryButton
    "hv-copy-literal"
    { Defaults.button with
        Label = TextSource.Literal("Copy \"" + initialIncident + "\" (literal)")
        Icon = Some "copy"
        Tooltip =
          Some(
            TextSource.Literal
              "The payload the author typed. Edit the reference above and press this: you get the old value, because that is what a literal is."
          )
        OnClick = Action.WriteToClipboard(TextSource.Literal initialIncident) }

let private copyRow: Node<unit> =
  Fuaran.box
    "hv-copies"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children =
          [ copyBound
              "hv-copy-ref"
              "Copy the reference"
              kIncident
              initialIncident
              "Resolves when you press it, through the same resolver the field beside it renders through."
            copyBound "hv-copy-owner" "Copy the owner" kOwner initialOwner "The same mechanism over a different key."
            copyBound
              "hv-copy-note"
              "Copy the note"
              kNote
              initialNote
              "A whole paragraph, taken from the field as it stands rather than as it was written."
            copyLiteral ] }

let private wireBound: string =
  CJson.encodeNode (copyBound "hv-copy-ref" "Copy the reference" kIncident initialIncident "…")

let private wireLiteral: string = CJson.encodeNode copyLiteral

// ─── the page ────────────────────────────────────────────────────────────────

/// A live read-out of what a copy button will put on the clipboard. The bound
/// one resolves the same State key the bound button's payload names, so it is
/// a preview of the resolution computed the same way.
let private readOut (id: string) (label: string) (value: TextSource) : Node<unit> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = value }

let private pageTree (model: Model) : Node<Msg> =
  let liveRow =
    Fuaran.box
      "hv-live"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 16)
          Role = BoxRole.Group
          Children =
            [ readOut
                "hv-live-bound"
                "the bound button will copy"
                (TextSource.Bound(Binding.State(kIncident, Some initialIncident)))
              readOut "hv-live-literal" "the literal button will copy" (TextSource.Literal initialIncident) ] }

  let cardPanel =
    Exhibit.panelTree
      "hv-card-panel"
      "Edit a field, then copy it"
      "Change the incident reference. Press the first copy button and paste somewhere: you get what you just typed. Press the last one and you get what the author typed, because that one carries a literal — which is the whole difference this release made."
      [ card model
        Node.mapMsg (fun () -> Msg.NoOp) copyRow
        Node.mapMsg (fun () -> Msg.NoOp) liveRow ]

  let designPanel =
    Exhibit.panelTree
      "hv-design-panel"
      "One case, widened — and one capability that does not exist"
      ""
      [ Exhibit.pointsTree
          "hv-points"
          [ "The payload is a TextSource, so a copy button can carry a literal, a bound value, or a translated string — one intent, one case. There is no second case beside it, because two spellings of one intent is the permanent near-synonym pair the vocabulary charter exists to forbid."
            "The wire did not move for a literal payload. A literal is canonically the bare JSON string, so a document written before this release encodes and decodes exactly as it did. What broke was construction sites, at compile time, once — which is cheaper than a vocabulary that stays ambiguous forever."
            "A bound payload resolves at DISPATCH time, never at decode. That is the whole feature: the reader gets what they were looking at, not what the document held when it arrived."
            "There is deliberately no clipboard READ. A tree that could read your clipboard without a paste gesture is a keylogger-adjacent capability. Paste is user-initiated by construction, which is why the upload kind can accept one and no action can ask for one." ]
        Exhibit.wireDrawerTree "hv-wire-bound" "The bound button's wire" wireBound
        Exhibit.wireDrawerTree
          "hv-wire-literal"
          "The literal button's wire — a bare string, as it always was"
          wireLiteral ]

  Exhibit.shellTree
    "handover"
    "The Handover"
    "A shift handover card with copy buttons beside it. Edit a field and copy it: what lands on your clipboard is what you are looking at, because the payload is a binding that resolves when you press it rather than a string the author typed."
    [ cardPanel; designPanel ]
    [ Exhibit.Claim.Verified
        "The copy buttons dispatch the shipped clipboard action through the renderer's own gate, into your browser's real clipboard. Paste somewhere and check."
      Exhibit.Claim.Verified
        "The read-out under the buttons resolves the same State key the bound button's payload names. It is a preview of the resolution, computed the same way."
      Exhibit.Claim.Verified
        "The literal button is not a straw man — it is the shape every copy button had before this release, rendered by the same renderer, and it hands you the stale value for exactly the reason the widening happened."
      Exhibit.Claim.Limit
        "Nothing here is transmitted or stored. The card lives in this tab and the clipboard is yours; the page never reads it back, and could not."
      Exhibit.Claim.Limit
        "Your browser may ask permission the first time, or refuse in a context that has not been interacted with. That is the platform's gate rather than the language's, and this page does not try to route around it." ]

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) (fun model -> TreeView.create (sourcesOf model) (pageTree model))

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
