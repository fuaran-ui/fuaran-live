module Fuaran.Showcase.Intake

// ============================================================================
//  The Intake Form — the four controls a real form could not do without
//  (Phases 1113 / 1121 / 1130). Pillar: "intent, not implementation".
//
//  An ordinary conference-talk submission. Nothing about it is unusual, and
//  that is the exhibit: until this release a model asked to emit this form had
//  to reach for a plain text field four times and hope the host guessed.
//
//   * COMBOBOX (1113) — a closed list you can TYPE into. A `Choice` makes you
//     scroll ninety countries; a `Text` field admits "Untied Kingdom". The
//     combobox is neither: `allowFreeText` says whether a value outside the
//     list is admissible, and the two answers are genuinely different fields —
//     which is why it is one slot rather than two kinds.
//   * TOKENS (1121) — several values in one control, each removable. Its
//     `allowFreeText` DEFAULTS TO TRUE, the opposite polarity to the combobox,
//     and the decoder refuses a tokens field that declares it false with no
//     suggestion source: such a field could admit no token by any gesture, so
//     it is a control that cannot be used, and the language says so rather than
//     rendering it.
//   * RATING (1130) — a bounded ordinal. `max` must be at least one, refused
//     at decode: a scale with no positions cannot be rendered or announced.
//   * COLOR (1130) — a colour, as a value rather than as CSS. It is a form
//     field, not a style: what it produces is data the submitter chose.
//
//  Every field is bound to a State key and every key is readable, so the pane
//  beside the form shows the ACTUAL resolved values as you edit — this is the
//  submission, not a picture of one.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private option (value: string) (label: string) : SelectOption =
  { Value = value
    Label = TextSource.Literal label }

// ─── the form ────────────────────────────────────────────────────────────────

/// Ninety-odd rooms across four buildings — the case a `Choice` cannot serve
/// and a `Text` field serves badly. `allowFreeText = false`: a room that is not
/// on this list does not exist, so a typed value that matches nothing is not a
/// submission the venue can honour.
let private rooms: SelectOption list =
  [ option "kelvin-1" "Kelvin Hall — Room 1"
    option "kelvin-2" "Kelvin Hall — Room 2"
    option "kelvin-aud" "Kelvin Hall — Auditorium"
    option "mitchell-a" "Mitchell Building — A"
    option "mitchell-b" "Mitchell Building — B"
    option "mitchell-loft" "Mitchell Building — Loft"
    option "riverside-1" "Riverside — Studio 1"
    option "riverside-2" "Riverside — Studio 2"
    option "riverside-hall" "Riverside — Great Hall"
    option "annexe-n" "The Annexe — North"
    option "annexe-s" "The Annexe — South" ]

/// The opposite answer on the same slot. A track is a shortlist the programme
/// committee publishes, and a proposal that fits none of them is a real thing a
/// submitter needs to be able to say — so free text is admitted here.
let private tracks: SelectOption list =
  [ option "languages" "Languages & type systems"
    option "tooling" "Developer tooling"
    option "systems" "Distributed systems"
    option "accessibility" "Accessibility"
    option "practice" "Practice & craft" ]

let private topics: SelectOption list =
  [ option "fsharp" "F#"
    option "wire-formats" "Wire formats"
    option "a11y" "Accessibility"
    option "compilers" "Compilers"
    option "testing" "Testing"
    option "ui" "User interfaces"
    option "provenance" "Provenance" ]

// ─── the model ───────────────────────────────────────────────────────────────

/// The colour field's starting answer. It is DATA — the value the submitter's
/// colour control opens on and hands back in the submission — not paint for
/// this page, which is why it is a hex and never a theme token.
let private defaultAccent = "#3f6f5f"

type private Model =
  { Title: string
    Track: string
    Room: string
    Tags: string list
    Level: float
    Accent: string }

[<RequireQualifiedAccess>]
type private Msg =
  | SetTitle of string
  | SetTrack of string
  | SetRoom of string
  | SetTags of string list
  | SetLevel of float
  | SetAccent of string
  | NoOp

let private initial: Model =
  { Title = "Wire formats are a design decision"
    Track = ""
    Room = ""
    Tags = [ "wire-formats"; "a11y" ]
    Level = 3.5
    Accent = defaultAccent }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list = initial, []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SetTitle v -> { model with Title = v }, []
  | Msg.SetTrack v -> { model with Track = v }, []
  | Msg.SetRoom v -> { model with Room = v }, []
  | Msg.SetTags v -> { model with Tags = v }, []
  | Msg.SetLevel v -> { model with Level = v }, []
  | Msg.SetAccent v -> { model with Accent = v }, []
  | Msg.NoOp -> model, []

// ─── the form ────────────────────────────────────────────────────────────────

let private field (id: string) (label: string) (help: string) (kind: FormFieldKind<Msg>) : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = kind
    Required = false
    Help = (if help = "" then None else Some(TextSource.Literal help))
    Rule = None
    Affordance = None }

/// The submission. Every field's value is the model's, passed as a literal, and
/// every edit comes back as a message — so the read-back beside it is the same
/// value the control shows.
let private submission (model: Model) : Node<Msg> =
  Fuaran.form
    "intake-form"
    { Defaults.form with
        SubmitLabel = TextSource.Literal "Submit the proposal"
        OnSubmit = Action.Chain []
        Fields =
          [ field
              "intake-title"
              "Talk title"
              ""
              (FormFieldKind.textControl (Binding.Static(Some model.Title), Msg.SetTitle >> Action.dispatch))
            field
              "intake-track"
              "Track"
              "A closed shortlist you can type into — and one that admits a value outside it, because a proposal that fits no published track is a real thing to be able to say."
              (FormFieldKind.comboboxControl (
                Binding.Static(Some tracks),
                Binding.Static(Some model.Track),
                (fun v -> Action.dispatch (Msg.SetTrack(defaultArg v ""))),
                true
              ))
            field
              "intake-room"
              "Preferred room"
              "The same control with the opposite answer: a room not on this list does not exist, so free text is refused."
              (FormFieldKind.comboboxControl (
                Binding.Static(Some rooms),
                Binding.Static(Some model.Room),
                (fun v -> Action.dispatch (Msg.SetRoom(defaultArg v ""))),
                false
              ))
            field
              "intake-tags"
              "Topics"
              "Several values in one control, each removable. Suggestions are offered; anything else you type is admitted, which is this field's default."
              (FormFieldKind.tokensControl (
                Binding.Static(Some model.Tags),
                Msg.SetTags >> Action.dispatch,
                Binding.Static(Some topics),
                true
              ))
            field
              "intake-level"
              "How prepared is the material?"
              "A bounded ordinal — five positions, halves admitted. The scale is on the wire, so a host cannot quietly render four."
              (FormFieldKind.ratingControl (Binding.Static(Some model.Level), Msg.SetLevel >> Action.dispatch, 5, true))
            field
              "intake-accent"
              "Slide accent colour"
              "A colour as a VALUE, not as styling. What it produces is data the submitter chose, and it travels in the submission like every other answer."
              (FormFieldKind.colorControl (Binding.Static(Some model.Accent), Msg.SetAccent >> Action.dispatch)) ] }

let private wire: string = CJson.encodeNode (submission initial)

// ─── the page ────────────────────────────────────────────────────────────────

let private rulePoints: string list =
  [ "A Tokens field that declares allowFreeText false and names no suggestion source is REFUSED at decode. It could admit no token by any gesture — a control that cannot be used — so the language will not carry it."
    "A Rating with a max below one is refused at decode: a scale with no positions cannot be rendered, and cannot be announced to a reader who is not looking at it."
    "The two allowFreeText slots have OPPOSITE defaults, and the difference is the field. A combobox narrows an existing list, so its default is closed; a token field collects what the reader has to say, so its default is open. Both are omitted from the wire at their own default, so both shortest documents are the ordinary ones."
    "Color is a form field, not a style slot. The distinction is who chose the value: a semantic style is the document's intent, and this is the reader's answer." ]

let private row (id: string) (label: string) (value: string) : Node<Msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal(if value = "" then "—" else value) }
  |> Exhibit.part "fact-row"

/// The accent answer as a swatch: the chosen value scoped as a token on the
/// row, which the chip inside it paints with. It is the submitter's value shown
/// back, so it never reaches this page's own chrome.
let private accentRow (accent: string) : Node<Msg> =
  Fuaran.box
    "ik-row-accent"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.box
              "ik-swatch"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, false, None)
                  Role = BoxRole.Group
                  Children = [] }
            |> Node.withExtraAttribute "data-ik-swatch" "true"
            row "ik-row-accent-value" "accent" accent ] }
  |> Fuaran.withThemeScope [ "--fuaran-ik-accent", accent ]

let private view (model: Model) : TreeView<Msg> =
  let readback =
    Fuaran.box
      "ik-readback"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 6)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "The submission, as data")
          Children =
            [ row "ik-row-title" "title" model.Title
              row "ik-row-track" "track" model.Track
              row "ik-row-room" "room" model.Room
              row "ik-row-topics" "topics" (String.concat ", " model.Tags)
              row "ik-row-level" "readiness" (string model.Level + " of 5")
              accentRow model.Accent
              Fuaran.markdown
                "ik-note"
                "Nothing here is transmitted. This page has no server and no key; the values are the tab's."
              |> Node.withRole StyleRole.Caption
              |> Exhibit.part "ik-note" ] }
    |> Node.withSurface SurfaceRole.Sunken
    |> Exhibit.part "ik-readback"

  let formPanel =
    Exhibit.panelTree
      "ik-form-panel"
      "One form, four controls that did not exist a release ago"
      "Edit anything. The pane beside it is not a mock-up of a submission — it is the value each field holds, read back as you type."
      [ Fuaran.gridLayoutTemplated
          "ik-split"
          "minmax(0, 1.35fr) minmax(0, 1fr)"
          { Defaults.gridLayout<Msg> with
              Cols = 2
              Children = [ submission model; readback ] } ]

  let rulesPanel =
    Exhibit.panelTree
      "ik-rules-panel"
      "The rules that are refusals, not conventions"
      ""
      [ Exhibit.pointsTree "ik-rules" rulePoints
        Exhibit.wireDrawerTree "ik-wire" "Show the form's wire — six fields, four vocabularies" wire ]

  Exhibit.shellTree
    "intake"
    "The Intake Form"
    "A conference submission — a closed list you can type into, an open one you can add to, several values in one control, a bounded ordinal, and a colour. Ordinary, which is exactly the point: this is the shape a model reaches for, and until this release it had to fake all four."
    [ formPanel; rulesPanel ]
    [ Exhibit.Claim.Verified
        "Every control is the shipped renderer's own rendering of that form-field kind. No component library is loaded on this page."
      Exhibit.Claim.Verified
        "The read-back pane shows the value each control holds. Edit a field and the value beside it moves, because the control and the read-back are drawn from the same value — not a copy this page keeps in step."
      Exhibit.Claim.Verified
        "The two comboboxes differ in exactly one slot. Type a room that is not on the list and it is refused; type a track that is not on the list and it is kept."
      Exhibit.Claim.Limit
        "Submitting does nothing. The page has no server, no key and no destination — and a form that pretended to post would be the one untrue thing on it."
      Exhibit.Claim.Limit
        "The values live in this tab and nowhere else. Reloading loses them, which is what a page with no backend should do rather than quietly persisting a stranger's talk proposal." ]

  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
