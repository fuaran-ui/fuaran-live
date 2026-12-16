module Fuaran.Showcase.LocaleLens

// ============================================================================
//  The Locale Lens – the same instant, rendered through many locales at once.
//  Pillar: "intent, not implementation".
//
//  The thesis: a date/time in a Fuaran tree is stored as a semantically
//  unambiguous value – whole Unix-epoch seconds for an absolute instant, a
//  signed unit count for relative time – plus a bounded formatting INTENT
//  (`Format.Date Full`, `Format.RelativeTime Day`) and a locale SELECTOR
//  (`Ambient` or a pinned `Explicit` tag). No locale string, no pre-formatted
//  text, no month name ever appears in the data. Localisation is entirely the
//  renderer's job, resolved at draw time through the browser's own CLDR data
//  (`Intl.DateTimeFormat` / `Intl.RelativeTimeFormat` / `Intl.NumberFormat`).
//
//  What this page does: builds ONE briefing tree from one epoch number, then
//  renders that identical tree side by side through the real renderer, once per
//  panel, varying only the host-supplied ambient locale (`BindingSources.Locale`
//  – the same single field a real host sets app-wide). Language, field order,
//  separators, digit shapes (Cairo), even the calendar year (Bangkok's Buddhist
//  calendar, Tokyo's Reiwa era) all change; the wire bytes do not – the wire
//  panel shows the canonical encoding so you can check for yourself.
//
//  Honest scope: every panel shares your device's clock and time zone – this
//  page compares locales, not time zones. The instant is the same everywhere on
//  Earth, which is exactly why it can be stored as one number. One row pins
//  `LocaleSource.Explicit "en-GB"` to show a document date that must NOT float
//  with the viewer's locale – it renders identically in every panel.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions

// ─── Time interop (page chrome only – the tree itself stores plain numbers) ──

[<Emit("Date.now() / 1000")>]
let private nowSeconds () : float = jsNative

[<Emit("Date.parse($0) / 1000")>]
let private parseLocalInput (s: string) : float = jsNative

[<Emit("new Date($0 * 1000).toISOString()")>]
let private isoUtc (epochSeconds: float) : string = jsNative

[<Emit("(function(t){var d=new Date(t*1000);var p=function(n){return(n<10?'0':'')+n;};return d.getFullYear()+'-'+p(d.getMonth()+1)+'-'+p(d.getDate())+'T'+p(d.getHours())+':'+p(d.getMinutes());})($0)")>]
let private toLocalInputValue (epochSeconds: float) : string = jsNative

[<Emit("isNaN($0)")>]
let private isNaNJs (v: float) : bool = jsNative

// ─── The lens roster (each is a BCP-47 tag the panels hand the renderer) ─────

type private Lens =
  { Tag: string
    Place: string
    Note: string
    DefaultOn: bool }

let private roster: Lens list =
  [ { Tag = "en-US"
      Place = "New York"
      Note = "month first, 12-hour habits"
      DefaultOn = true }
    { Tag = "en-GB"
      Place = "London"
      Note = "same language, day first"
      DefaultOn = true }
    { Tag = "de-DE"
      Place = "Berlin"
      Note = "dotted dates, comma decimals"
      DefaultOn = false }
    { Tag = "fr-FR"
      Place = "Paris"
      Note = "narrow spaces as group separators"
      DefaultOn = false }
    { Tag = "ja-JP"
      Place = "Tokyo"
      Note = "year first, 年月日 units"
      DefaultOn = true }
    { Tag = "ar-EG"
      Place = "Cairo"
      Note = "Arabic script, Eastern Arabic digits"
      DefaultOn = true }
    { Tag = "th-TH"
      Place = "Bangkok"
      Note = "Buddhist calendar – the year itself changes"
      DefaultOn = true }
    { Tag = "hi-IN"
      Place = "Delhi"
      Note = "lakh/crore digit grouping"
      DefaultOn = false }
    { Tag = "pt-BR"
      Place = "São Paulo"
      Note = "day first, comma decimals"
      DefaultOn = false }
    { Tag = "ja-JP-u-ca-japanese"
      Place = "Tokyo · Reiwa era"
      Note = "the calendar is a locale extension – 令和"
      DefaultOn = false } ]

// ─── Countdown: pick the honest unit for the gap, store a signed count ───────

let private countdown (deltaSeconds: float) : RelativeTimeUnit * float =
  let magnitude = abs deltaSeconds

  if magnitude < 5400. then
    RelativeTimeUnit.Minute, System.Math.Round(deltaSeconds / 60.)
  elif magnitude < 172800. then
    RelativeTimeUnit.Hour, System.Math.Round(deltaSeconds / 3600.)
  else
    RelativeTimeUnit.Day, System.Math.Round(deltaSeconds / 86400.)

let private unitName (u: RelativeTimeUnit) : string =
  match u with
  | RelativeTimeUnit.Second -> "Second"
  | RelativeTimeUnit.Minute -> "Minute"
  | RelativeTimeUnit.Hour -> "Hour"
  | RelativeTimeUnit.Day -> "Day"
  | RelativeTimeUnit.Week -> "Week"
  | RelativeTimeUnit.Month -> "Month"
  | RelativeTimeUnit.Year -> "Year"

// ─── The briefing tree – ONE value, built once, rendered through every lens ──

/// How a row's value reaches the tree. The canonical tree carries the binding
/// itself (`TextSource.Bound`); a lens hands each binding to the renderer's own
/// resolver under that lens's ambient locale.
type private Resolve = Binding<string> -> TextSource

let private factRow
  (resolve: Resolve)
  (nid: string)
  (label: string)
  (help: string option)
  (value: Binding<string>)
  : Node<unit> =
  Fuaran.factSpec
    nid
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = resolve value
        Help = help |> Option.map TextSource.Literal }

let private briefingWith (resolve: Resolve) (epochSeconds: float) (unit: RelativeTimeUnit) (count: float) : Node<unit> =
  let factRow = factRow resolve
  let at = Binding.Static(Some epochSeconds)

  Fuaran.card
    "ll-briefing"
    { Defaults.card with
        Heading = Some(TextSource.Literal "Launch briefing")
        Children =
          [ factRow "ll-day" "Launch day" None (binding.format at (localeFormat.date DateStyle.Full) locale.ambient)
            factRow
              "ll-stub"
              "On the ticket stub"
              None
              (binding.format at (localeFormat.date DateStyle.Short) locale.ambient)
            factRow
              "ll-count"
              "Countdown"
              (Some(sprintf "stored as a signed count: %s %s" (unitName unit) (string count)))
              (binding.format (Binding.Static(Some count)) (localeFormat.relativeTime unit) locale.ambient)
            factRow
              "ll-guests"
              "Expected guests"
              None
              (binding.format (Binding.Static(Some 1234567.)) (localeFormat.number None) locale.ambient)
            factRow
              "ll-price"
              "Ticket price"
              (Some "the ISO-4217 code is data; the symbol and its position are not")
              (binding.format (Binding.Static(Some 149.5)) (localeFormat.currency "EUR") locale.ambient)
            factRow
              "ll-contract"
              "Contract date – pinned"
              (Some "LocaleSource.Explicit \"en-GB\" – identical in every panel")
              (binding.format at (localeFormat.date DateStyle.Long) (locale.explicit "en-GB")) ] }

/// The briefing as it travels: every value a binding, every locale Ambient.
let private briefingTree (epochSeconds: float) (unit: RelativeTimeUnit) (count: float) : Node<unit> =
  briefingWith TextSource.Bound epochSeconds unit count

/// The money shot: the SAME tree, its bindings resolved by the renderer's own
/// binding resolver – the only thing that differs per panel is the ambient
/// locale handed to it, exactly the single `BindingSources.Locale` field a real
/// host sets once, app-wide. A page draws under one set of sources, so each
/// lens resolves the bindings it would have resolved and the panel shows the
/// result; the pinned row resolves to the same text in every one.
let private throughLens (tag: string) (epochSeconds: float) (unit: RelativeTimeUnit) (count: float) : Node<unit> =
  let sources =
    { BindingResolver.empty with
        Locale = tag }

  briefingWith
    (fun b -> TextSource.Literal(BindingResolver.resolveTextSource sources (TextSource.Bound b)))
    epochSeconds
    unit
    count

// ─── The page ────────────────────────────────────────────────────────────────

let private honestyNotes: string list =
  [ "Every panel is the one real renderer drawing the identical tree. The only thing that differs is the ambient locale handed to binding resolution – the same single field a real host sets once for its whole app. No panel-specific formatting code exists on this page."
    "The stored value never changes: open the wire drawer – one epoch number, a bounded dateStyle intent, and the word Ambient. What varies is deep – language, field order, separators, digit shapes in Cairo, even the calendar year in Bangkok and the era in Tokyo – and none of it was authored; the renderer resolves it through the browser's own locale data."
    "The pinned row is the counter-example: a contract date that must not float with the viewer renders through LocaleSource.Explicit and stays identical in every panel. Ambient by default, pinned when the document demands it – both are one word in the data."
    "Honest scope: all panels share your device's clock and time zone – this page compares locales, not time zones. The instant itself is the same everywhere on Earth; that is precisely why it can be stored as one number. And the formatting vocabulary is deliberately bounded (a dateStyle, a unit, an ISO code) – semantic intent on the wire, never a raw formatting-options bag." ]

/// Whole minutes, so the wire stays tidy.
let private wholeMinute (seconds: float) : float = System.Math.Floor(seconds / 60.) * 60.

type private Model =
  { Epoch: float
    Now: float
    Enabled: Set<string> }

[<RequireQualifiedAccess>]
type private Msg =
  | Clocked of now: float * offset: float option
  | SetLocal of string
  | Preset of offset: float
  | Toggle of tag: string
  | NoOp

[<RequireQualifiedAccess>]
type private LensEffect =
  /// Read the device clock; with an offset, also move the instant to now + offset.
  | ReadClock of offset: float option

let private handle (eff: LensEffect) : Handled<Msg> =
  match eff with
  | LensEffect.ReadClock offset ->
    { Invocation =
        { Kind = "locale-lens/read-clock"
          Args = offset |> Option.map string
          Destination = Local }
      Perform = fun _ -> Reply(fun deliver -> deliver "now" (Msg.Clocked(nowSeconds (), offset))) }

// Default instant: three days out.
let private init (_flags: string) : Model * Step<Msg, LensEffect> list =
  { Epoch = 0.
    Now = 0.
    Enabled =
      roster
      |> List.filter (fun l -> l.DefaultOn)
      |> List.map (fun l -> l.Tag)
      |> Set.ofList },
  [ Do(LensEffect.ReadClock(Some 259200.)) ]

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, LensEffect> list =
  match msg with
  | Msg.Clocked(now, None) -> { model with Now = now }, []
  | Msg.Clocked(now, Some offset) ->
    { model with
        Now = now
        Epoch = wholeMinute now + offset },
    []
  | Msg.SetLocal s ->
    let t = parseLocalInput s

    if isNaNJs t then
      model, []
    else
      { model with Epoch = t }, [ Do(LensEffect.ReadClock None) ]
  | Msg.Preset offset -> model, [ Do(LensEffect.ReadClock(Some offset)) ]
  | Msg.Toggle tag ->
    { model with
        Enabled =
          if Set.contains tag model.Enabled then
            Set.remove tag model.Enabled
          else
            Set.add tag model.Enabled },
    []
  | Msg.NoOp -> model, []

let private presets =
  [ "in 3 days", 259200.; "90 days ago", -7776000.; "in 18 months", 47304000. ]

let private view (model: Model) : TreeView<Msg> =
  let unit, count = countdown (model.Epoch - model.Now)
  let wire = CanonicalJson.encodeNode (briefingTree model.Epoch unit count)

  // ── the stored value (what actually sits in the tree – and its wire bytes) ──
  let storedValue =
    Exhibit.panelTree
      "ll-stored-panel"
      "The stored value"
      "Pick any instant. What the tree stores is a single number – whole Unix-epoch seconds – plus a bounded formatting intent and an Ambient locale selector. No month name, no locale string, no pre-formatted text sits in the data."
      [ Fuaran.form
          "ll-picker"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Use this instant"
              OnSubmit = Action.Chain []
              Fields =
                [ { Id = "ll-instant"
                    Label = TextSource.Literal "The instant"
                    Kind =
                      FormFieldKind.dateTimeControl (
                        Binding.Static(Some(toLocalInputValue model.Epoch)),
                        DateTimeVariant.DateTime,
                        Msg.SetLocal >> Action.dispatch
                      )
                    Required = false
                    Help = None
                    Rule = None
                    Affordance = None } ] }
        |> Exhibit.part "quiet-submit"
        Fuaran.box
          "ll-presets"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
              Role = BoxRole.Group
              Children =
                presets
                |> List.mapi (fun i (label, offset) ->
                  Fuaran.secondaryButton
                    (sprintf "ll-preset-%d" i)
                    { Defaults.button with
                        Label = TextSource.Literal label
                        OnClick = Action.dispatch (Msg.Preset offset) }
                  |> Exhibit.part "chip") }
        Fuaran.box
          "ll-stored-row"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 16)
              Role = BoxRole.Group
              Children =
                [ Fuaran.factSpec
                    "ll-stored-epoch"
                    { Defaults.fact with
                        Label = TextSource.Literal "epoch seconds"
                        Value = TextSource.Literal(string model.Epoch) }
                  |> Exhibit.part "fact-inline"
                  Fuaran.factSpec
                    "ll-stored-iso"
                    { Defaults.fact with
                        Label = TextSource.Literal "the same instant, ISO-8601 UTC"
                        Value = TextSource.Literal(isoUtc model.Epoch) }
                  |> Exhibit.part "fact-inline" ] }
        Fuaran.disclosure
          "ll-wire"
          { Defaults.disclosure<Msg> with
              Heading = TextSource.Literal "The canonical wire bytes of the briefing tree"
              Children =
                [ Fuaran.markdown
                    "ll-wire-note"
                    "The real canonical encoding of the tree every panel below renders. Search it for a month name or a city – you won't find one. The dates are the epoch number; the countdown is a signed unit count; the locale selector is the word Ambient."
                  |> Node.withRole StyleRole.Caption
                  Fuaran.codeBlock "ll-wire-code" "json" wire ] }
        |> Exhibit.part "wire" ]

  // ── the lens picker ──
  let lensPicker =
    Fuaran.box
      "ll-lenses"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Heading = Some(TextSource.Literal "Choose your lenses")
          Children =
            [ for l in roster ->
                let label = TextSource.Literal(l.Place + " · " + l.Tag)

                let spec =
                  { Defaults.button with
                      Label = label
                      OnClick = Action.dispatch (Msg.Toggle l.Tag) }

                if Set.contains l.Tag model.Enabled then
                  Fuaran.secondaryButton ("ll-lens-" + l.Tag) spec |> Exhibit.part "chip chip-on"
                else
                  Fuaran.secondaryButton ("ll-lens-" + l.Tag) spec |> Exhibit.part "chip" ] }
    |> Exhibit.part "section"

  // ── the comparative panels (same tree, one resolution per enabled lens) ──
  let panels =
    Exhibit.tilesTree
      "ll-grid"
      20.0
      [ for l in roster do
          if Set.contains l.Tag model.Enabled then
            Fuaran.box
              ("ll-card-" + l.Tag)
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
                  Role = BoxRole.Section
                  Children =
                    [ Fuaran.box
                        ("ll-card-head-" + l.Tag)
                        { Defaults.box with
                            Layout = LayoutMode.Flex(Orientation.Horizontal, false, Some 10)
                            Role = BoxRole.Group
                            Children =
                              [ Fuaran.text ("ll-card-place-" + l.Tag) l.Place |> Exhibit.part "ll-place"
                                Fuaran.text ("ll-card-tag-" + l.Tag) l.Tag |> Exhibit.part "ll-tag" ] }
                      |> Exhibit.part "ll-head"
                      Fuaran.text ("ll-card-note-" + l.Tag) l.Note |> Exhibit.part "ll-note"
                      throughLens l.Tag model.Epoch unit count |> Node.mapMsg (fun () -> Msg.NoOp) ] }
            |> Node.withSurface SurfaceRole.Region
            |> Node.withAppearance Appearance.Outline
            |> Exhibit.part "ll-card" ]

  Exhibit.frameTree
    "ll"
    "The Locale Lens"
    (Exhibit.ledeTree
      "ll-lede"
      "A date stored as text is an ambush – 03/04/05 means three different days in three countries. A Fuaran tree stores an instant as one unambiguous number and leaves localisation to the renderer. Here is the same value, rendered through many locales at once: different words, orders, digits, even different years – and the data never changes.")
    [ storedValue; lensPicker; panels ]
    (Exhibit.honestyTree "ll-honesty" "What is honest here" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, LensEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
