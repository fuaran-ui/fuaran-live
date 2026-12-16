module Fuaran.Showcase.AgentReadable

// ============================================================================
//  The Agent-Readable Page – a page that advertises its own natural-language
//  affordances, so an agent (or a screen reader) can READ what it may say
//  instead of guessing it one failed attempt at a time. Pillar: "the machine
//  can see the UI" (its self-description face – the read-side twin of Hand on
//  the Wheel's actuation).
//
//  The idea in one sentence: an interface that is typed data can also DECLARE,
//  in the page itself, which of its controls a machine may drive, what phrasings
//  it already understands, which synonyms it resolves, and what values each
//  control will accept.
//
//  ── Why this is a DOM story ────────────────────────────────────────────────
//
//  A browser-hosted agent reads the accessibility tree. So the declaration is
//  published where that read already goes: as plain `data-*` attributes on the
//  controls themselves, plus a conservative `aria-description` for the reader
//  that only speaks prose. Nothing here is a private channel or a side-band
//  protocol – view source, and the whole vocabulary is in front of you. That is
//  the point, and it is why the vocabulary can be taught on a public page at
//  all: it ships in the DOM.
//
//  The attribute vocabulary, per control:
//
//    data-fuaran-module         the region this control belongs to
//    data-fuaran-field          the name the host addresses this control by
//    data-fuaran-shape          text | number | boolean | choice | unknown
//    data-fuaran-controllable   "true" – may be set; "false" – readable only
//    data-fuaran-commands       [{"phrase":"…{value}…","effect":"write"}, …]
//    data-fuaran-aliases        [{"alias":"downtown","value":"Central"}, …]
//    data-fuaran-values         {"kind":"oneOf"|"numberRange"|"textLength", …}
//    data-fuaran-description    short human text (render it; never parse it)
//    aria-description           up to three example phrasings, as prose
//
//  Two shapes of ABSENCE carry meaning and neither is written as a null. An
//  open end of a range is simply omitted – a half-open bound is a real
//  declaration and a sentinel would be a lie. And a control the page does not
//  publish at all is not in the enumeration: an agent cannot tell "withheld"
//  from "never existed", which is what makes non-publication a usable deny.
//  `controllable="false"` is the different statement – you may ask, you may not
//  set.
//
//  ── Honest scope ───────────────────────────────────────────────────────────
//
//  The declaration on this page is HAND-AUTHORED: the page plays the host and
//  says what its own controls afford. It is built from the shipped affordance
//  vocabulary in `Fuaran.UI.Renderer.Affordances` (the real `FieldShape` /
//  `CommandEffect` / `ValueHint` types and their wire projections), and the JSON
//  payloads are minted by the same canonical encoder the wire format uses – so
//  the strings in the DOM cannot drift from the vocabulary they claim to speak.
//  The page also registers itself with that module's provider registry, which is
//  the seam an in-page introspection surface serves `getAffordances` from.
//
//  What the "what an agent sees" pane shows is a genuine read: it walks the live
//  DOM with `querySelectorAll("[data-fuaran-field]")` and reports back exactly
//  the attributes it finds, parsed with the browser's own `JSON.parse`. Nothing
//  in that pane is fed from the F# values behind it – if the annotation and the
//  DOM ever disagreed, the pane would show the DOM.
// ============================================================================

open Fable.Core
open Fuaran.Live.Interop
open Fable.Core.JsInterop
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer.Affordances

// ─── The toy application: a library-catalogue hold request ───────────────────

let private moduleId = "hold-request"

/// The element ids the renderer emits for each control – and, deliberately, the
/// same strings the affordance declaration addresses them by. One name, one
/// thing: the id in the DOM IS the field id an agent drives.
let private idTitle = "catalogue-title"
let private idFormat = "catalogue-format"
let private idBranch = "catalogue-branch"
let private idCopies = "catalogue-copies"
let private idNotify = "catalogue-notify"
let private idQueue = "catalogue-queue"

// ─── The declaration (the real shipped vocabulary, hand-authored) ────────────

let private cmd (phrase: string) (effect: CommandEffect) : DeclaredCommand = { Phrase = phrase; Effect = effect }

let private declaredFields: FieldAffordance list =
  [ { Id = idTitle
      Shape = FieldShape.Text
      Controllable = true
      Commands =
        [ cmd "search the catalogue for {value}" CommandEffect.Write
          cmd "what am I searching for?" CommandEffect.Read ]
      Aliases = []
      // A minimum with no maximum: the open end is OMITTED, never sent as null.
      Values = Some(ValueHint.TextLength(Some 2, None))
      Description = Some "The title or author to look for in the catalogue." }
    { Id = idFormat
      Shape = FieldShape.Choice
      Controllable = true
      Commands =
        [ cmd "set the format to {value}" CommandEffect.Write
          cmd "which format is selected?" CommandEffect.Read ]
      Aliases =
        [ "paperback", "Print"
          "hardback", "Print"
          "e-book", "Ebook"
          "audio", "Audiobook" ]
      Values = Some(ValueHint.OneOf [ "Print"; "Ebook"; "Audiobook" ])
      Description = Some "Which edition of the item to reserve." }
    { Id = idBranch
      Shape = FieldShape.Choice
      Controllable = true
      Commands =
        [ cmd "collect it from {value}" CommandEffect.Write
          cmd "where am I collecting it?" CommandEffect.Read ]
      Aliases =
        [ "downtown", "Central"
          "the main library", "Central"
          "the river branch", "Riverside" ]
      Values = Some(ValueHint.OneOf [ "Central"; "Riverside"; "Hillcrest" ])
      Description = Some "The branch the reserved item is sent to." }
    { Id = idCopies
      Shape = FieldShape.Number
      Controllable = true
      Commands =
        [ cmd "set the number of copies to {value}" CommandEffect.Write
          cmd "how many copies am I reserving?" CommandEffect.Read ]
      Aliases = [ "a single copy", "1"; "a couple", "2" ]
      Values = Some(ValueHint.NumberRange(Some 1.0, Some 4.0, Some 1.0))
      Description = Some "How many copies to reserve. A member may hold at most four at a time." }
    { Id = idNotify
      Shape = FieldShape.Boolean
      Controllable = true
      Commands =
        [ cmd "let me know when it arrives" CommandEffect.Write
          cmd "stop telling me when it arrives" CommandEffect.Write ]
      Aliases = []
      // A flag has no declared bound, so it carries NO hint at all – absence
      // already says "unconstrained", and a marker would invite a client to
      // branch on it.
      Values = None
      Description = Some "Whether the branch emails you when the item is ready." }
    // Readable, not settable. Published deliberately: an agent may ASK about the
    // queue, and will be refused if it tries to set it. A control the page did
    // not want touched at all would simply be absent from this list.
    { Id = idQueue
      Shape = FieldShape.Number
      Controllable = false
      Commands = [ cmd "how many people are ahead of me?" CommandEffect.Read ]
      Aliases = []
      Values = None
      Description = Some "How many members are ahead of you in the queue. The branch reports it; nobody sets it." } ]

/// Phrases that address the region itself rather than one of its controls.
let private declaredModuleCommands: DeclaredCommand list =
  [ cmd "place the hold" CommandEffect.Invoke
    cmd "take me to my holds" CommandEffect.Navigate ]

let private declaredModule: ModuleAffordance =
  { Id = moduleId
    Active = true
    Fields = declaredFields
    Commands = declaredModuleCommands
    Scope = None }

// ─── Projection: the declaration as DOM attributes ───────────────────────────
//
// Every payload below is rendered by `Fuaran.Core`'s canonical JSON encoder over
// a typed `JVal`, and every closed-set token comes from the vocabulary's own
// `toWire` function. So the bytes in the DOM are canon-by-construction: there is
// no hand-typed JSON here that could drift from the type it claims to encode.

let private commandsJson (commands: DeclaredCommand list) : string =
  Canonical.write
    Rendering.CrossHost
    (JArr [ for c in commands -> JObj [ "phrase", JStr c.Phrase; "effect", JStr(CommandEffect.toWire c.Effect) ] ])

let private aliasesJson (aliases: (string * string) list) : string =
  Canonical.write
    Rendering.CrossHost
    (JArr [ for alias, canonical in aliases -> JObj [ "alias", JStr alias; "value", JStr canonical ] ])

/// The three bound shapes, each with its open ends OMITTED rather than nulled.
let private valuesJson (hint: ValueHint) : string =
  let payload =
    match hint with
    | ValueHint.OneOf values -> JObj [ "kind", JStr "oneOf"; "values", JArr [ for v in values -> JStr v ] ]
    | ValueHint.NumberRange(min, max, step) ->
      JObj(
        [ Some("kind", JStr "numberRange")
          min |> Option.map (fun v -> "min", JFloat v)
          max |> Option.map (fun v -> "max", JFloat v)
          step |> Option.map (fun v -> "step", JFloat v) ]
        |> List.choose id
      )
    | ValueHint.TextLength(minLength, maxLength) ->
      JObj(
        [ Some("kind", JStr "textLength")
          minLength |> Option.map (fun v -> "minLength", JInt v)
          maxLength |> Option.map (fun v -> "maxLength", JInt v) ]
        |> List.choose id
      )

  Canonical.write Rendering.CrossHost payload

/// A representative value to stand in for a `{value}` slot in the prose
/// examples. Derived from the declared bound where there is one – so the
/// example is always something the control would actually accept.
let private exampleValue (field: FieldAffordance) : string =
  match field.Values with
  | Some(ValueHint.OneOf(first :: _)) -> first
  | Some(ValueHint.NumberRange(Some low, _, _)) -> Canonical.write Rendering.CrossHost (JFloat low)
  | Some(ValueHint.TextLength _) -> "The Dispossessed"
  | _ -> "…"

/// The conservative half: up to three example phrasings, as prose, for a reader
/// that speaks sentences rather than JSON. Everything machine-actionable is in
/// the typed attributes; this is a courtesy, not a second channel.
let private ariaDescription (field: FieldAffordance) : string =
  let sample = exampleValue field

  let phrasings =
    field.Commands
    |> List.truncate 3
    |> List.map (fun c -> "“" + c.Phrase.Replace("{value}", sample) + "”")

  match phrasings with
  | [] -> ""
  | xs -> "You can say: " + String.concat "; " xs + "."

type internal Annotation =
  { FieldId: string
    Attributes: (string * string) list }

let internal annotationFor (field: FieldAffordance) : Annotation =
  let attributes =
    [ "data-fuaran-module", moduleId
      "data-fuaran-field", field.Id
      "data-fuaran-shape", FieldShape.toWire field.Shape
      "data-fuaran-controllable", (if field.Controllable then "true" else "false")
      "data-fuaran-commands", commandsJson field.Commands
      if not (List.isEmpty field.Aliases) then
        "data-fuaran-aliases", aliasesJson field.Aliases
      match field.Values with
      | Some hint -> "data-fuaran-values", valuesJson hint
      | None -> ()
      match field.Description with
      | Some text -> "data-fuaran-description", text
      | None -> ()
      let aria = ariaDescription field

      if aria <> "" then
        "aria-description", aria ]

  { FieldId = field.Id
    Attributes = attributes }

let internal annotations: Annotation list = declaredFields |> List.map annotationFor

// ─── Publishing: onto the DOM, and into the affordance registry ──────────────

let private findElement (elementId: string) : Browser.Types.Element option =
  let byId = Browser.Dom.document.getElementById elementId

  if not (isNull (box byId)) then
    Some(unbox<Browser.Types.Element> byId)
  else
    None

/// Hang the declaration on the live controls. Idempotent, and cheap enough to
/// re-run after every change – the renderer owns the props it set, so an
/// attribute the host added itself has to be re-applied whenever an element is
/// replaced. Run only from the page's annotate and read commands.
let private applyAnnotations () : unit =
  for annotation in annotations do
    match findElement annotation.FieldId with
    | Some el ->
      for name, value in annotation.Attributes do
        el.setAttribute (name, value)
    | None -> ()

// ─── The read: what a machine walking this page actually gets back ───────────

/// What a reader gets for "the value of this thing", in the order it would try:
/// a form control's own value (a checkbox reports its checked state), then the
/// rendered value part of a display node — the renderer's class vocabulary is
/// parity-locked across hosts, so it is a legitimate thing to read — and finally
/// the element's text.
[<Emit("(function(el){ if (el.type === 'checkbox') return String(el.checked); if (el.value !== undefined && el.value !== null) return String(el.value); var part = el.querySelector && el.querySelector('.fuaran-metric-value'); return ((part || el).textContent || '').replace(/\\s+/g, ' ').trim(); })($0)")>]
let private readControlValue (el: obj) : string = jsNative

let private parsedCommands (raw: string) : (string * string) list =
  let parsed = tryParseJson raw

  if isNull (box parsed) then
    []
  else
    [ for item in unbox<obj array> parsed -> unbox<string> item?phrase, unbox<string> item?effect ]

let private parsedAliases (raw: string) : (string * string) list =
  let parsed = tryParseJson raw

  if isNull (box parsed) then
    []
  else
    [ for item in unbox<obj array> parsed -> unbox<string> item?alias, unbox<string> item?value ]

/// One control as READ BACK from the DOM. Every field here came out of an
/// attribute; none of it is fed from the F# declaration above.
type private SeenControl =
  { Tag: string
    Module: string
    Field: string
    Shape: string
    Controllable: string
    Commands: (string * string) list
    Aliases: (string * string) list
    Values: string option
    Description: string option
    Aria: string option
    ValueNow: string }

let private attribute (el: Browser.Types.Element) (name: string) : string option =
  let raw = el.getAttribute name
  if isNull (box raw) then None else Some raw

let private orEmpty (value: string option) : string = defaultArg value ""

/// The whole read: one `querySelectorAll` over the marker attribute, then the
/// attributes of whatever it found. This is the accessibility-tree read a
/// browser-hosted agent performs, done in the page so you can watch it. Run only
/// from the page's read command; its result arrives in the model.
let private readPage () : SeenControl list =
  let found = Browser.Dom.document.querySelectorAll "[data-fuaran-field]"

  [ for i in 0 .. found.length - 1 do
      let el: Browser.Types.Element = unbox found[i]

      { Tag = el.tagName.ToLower()
        Module = orEmpty (attribute el "data-fuaran-module")
        Field = orEmpty (attribute el "data-fuaran-field")
        Shape = orEmpty (attribute el "data-fuaran-shape")
        Controllable = orEmpty (attribute el "data-fuaran-controllable")
        Commands =
          attribute el "data-fuaran-commands"
          |> Option.map parsedCommands
          |> Option.defaultValue []
        Aliases =
          attribute el "data-fuaran-aliases"
          |> Option.map parsedAliases
          |> Option.defaultValue []
        Values = attribute el "data-fuaran-values"
        Description = attribute el "data-fuaran-description"
        Aria = attribute el "aria-description"
        ValueNow = readControlValue (box el) } ]

/// Whether this build also serves the same declaration through the renderer's
/// in-page introspection surface. That surface is a debug-build opt-in, so a
/// production visit reads the DOM instead – which is exactly why the DOM is
/// where the declaration lives.
[<Emit("(typeof globalThis !== 'undefined' && globalThis.__fuaran && typeof globalThis.__fuaran.getAffordances === 'function') ? true : false")>]
let private hasIntrospectionSurface () : bool = jsNative

// ─── The page's own tree (real Fuaran nodes, drawn by the real renderer) ─────

type private Model =
  {
    Title: string
    Format: string
    Branch: string
    Copies: float
    Notify: bool
    Placed: bool
    Seen: SeenControl list
    Reads: int
    /// Regions and declared controls the registry enumerates for this page, and
    /// whether the in-page introspection surface is present — both read once the
    /// registration is live.
    Registered: (int * int * bool) option
  }

[<RequireQualifiedAccess>]
type private Msg =
  | SetTitle of string
  | SetFormat of string
  | SetBranch of string
  | SetCopies of float
  | SetNotify of bool
  | Place
  | StartAgain
  | Reread
  | Read of SeenControl list
  | Registered of regions: int * fields: int * introspection: bool
  | NoOp

[<RequireQualifiedAccess>]
type private ArEffect =
  /// Re-hang the declaration on the controls once the change has painted.
  | Annotate
  /// Hang the declaration, then walk the live DOM for it.
  | ReadPage

[<RequireQualifiedAccess>]
type private ArResource =
  /// The page's declaration in the affordance provider registry, for as long
  /// as the page is on screen – a page that leaves takes its declaration with it.
  | Registration

// Two animation frames: the change has committed and been laid out.
[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private handle (eff: ArEffect) : Handled<Msg> =
  match eff with
  | ArEffect.Annotate ->
    { Invocation =
        { Kind = "agent-readable/annotate"
          Args = None
          Destination = Local }
      Perform = fun _ -> Signal(fun () -> afterPaint applyAnnotations) }
  | ArEffect.ReadPage ->
    { Invocation =
        { Kind = "agent-readable/read-page"
          Args = None
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            afterPaint (fun () ->
              applyAnnotations ()
              deliver "read" (Msg.Read(readPage ())))) }

let private startResource (_key: ResourceKey) (res: ArResource) : Started<Msg> =
  match res with
  | ArResource.Registration ->
    { Invocation =
        { Kind = "agent-readable/registration"
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          let remove = registerProvider (fun _ -> { Modules = [ declaredModule ] })

          afterPaint (fun () ->
            let registered = (enumerate (Some moduleId)).Modules
            let fields = registered |> List.sumBy (fun m -> List.length m.Fields)
            emit "registered" (Msg.Registered(List.length registered, fields, hasIntrospectionSurface ())))

          { new System.IDisposable with
              member _.Dispose() = remove () } }

let private init (_flags: string) : Model * Step<Msg, ArEffect> list =
  { Title = "The Dispossessed"
    Format = "Print"
    Branch = "Riverside"
    Copies = 1.0
    Notify = true
    Placed = false
    Seen = []
    Reads = 0
    Registered = None },
  [ Do ArEffect.ReadPage ]

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, ArEffect> list =
  let annotated next = next, [ Do ArEffect.Annotate ]

  match msg with
  | Msg.SetTitle v -> annotated { model with Title = v }
  | Msg.SetFormat v -> annotated { model with Format = v }
  | Msg.SetBranch v -> annotated { model with Branch = v }
  | Msg.SetCopies v -> annotated { model with Copies = v }
  | Msg.SetNotify v -> annotated { model with Notify = v }
  | Msg.Place -> annotated { model with Placed = true }
  | Msg.StartAgain -> annotated { model with Placed = false }
  | Msg.Reread -> { model with Reads = model.Reads + 1 }, [ Do ArEffect.ReadPage ]
  | Msg.Read seen -> { model with Seen = seen }, []
  | Msg.Registered(regions, fields, introspection) ->
    { model with
        Registered = Some(regions, fields, introspection) },
    []
  | Msg.NoOp -> model, []

let private option (value: string) : SelectOption =
  { Value = value
    Label = TextSource.Literal value }

/// The hold form. Every control's value is held in the model and drawn as a
/// literal, so the form round-trips through the page's own update.
let private holdForm (model: Model) : Node<Msg> =
  let field id label kind required help : FormField<Msg> =
    { Id = id
      Label = TextSource.Literal label
      Kind = kind
      Required = required
      Help = help |> Option.map TextSource.Literal
      Rule = None
      Affordance = None }

  let pick current = Option.defaultValue current

  Fuaran.card
    "catalogue-card"
    { Defaults.card with
        Heading = Some(TextSource.Literal "Riverside Library — place a hold")
        Children =
          [ Fuaran.markdown
              "catalogue-intro"
              "An ordinary little form. Every control on it also **says what it affords** — in attributes that ship in the page."
            Fuaran.form
              "catalogue-hold"
              { Defaults.form<Msg> with
                  Fields =
                    [ field
                        idTitle
                        "Title or author"
                        (FormFieldKind.textControl (Binding.Static(Some model.Title), Msg.SetTitle >> Action.dispatch))
                        true
                        (Some "At least two characters.")
                      field
                        idFormat
                        "Format"
                        (FormFieldKind.choiceControl (
                          Binding.Static(Some [ option "Print"; option "Ebook"; option "Audiobook" ]),
                          Binding.Static(Some model.Format),
                          pick model.Format >> Msg.SetFormat >> Action.dispatch
                        ))
                        true
                        None
                      field
                        idBranch
                        "Collect from"
                        (FormFieldKind.choiceControl (
                          Binding.Static(Some [ option "Central"; option "Riverside"; option "Hillcrest" ]),
                          Binding.Static(Some model.Branch),
                          pick model.Branch >> Msg.SetBranch >> Action.dispatch
                        ))
                        true
                        None
                      field
                        idCopies
                        "Copies"
                        (FormFieldKind.rangedNumberControl (
                          Binding.Static(Some model.Copies),
                          Msg.SetCopies >> Action.dispatch,
                          1.0,
                          4.0,
                          1.0
                        ))
                        true
                        (Some "One to four.")
                      field
                        idNotify
                        "Email me when it arrives"
                        (FormFieldKind.checkboxControl (
                          Binding.Static(Some model.Notify),
                          Msg.SetNotify >> Action.dispatch
                        ))
                        false
                        None ]
                  OnSubmit = Action.dispatch Msg.Place
                  SubmitLabel = TextSource.Literal "Place the hold" }
            Fuaran.metric
              idQueue
              { Defaults.metric with
                  Label = TextSource.Literal "Members ahead of you"
                  Value = Binding.Static(Some 3.0)
                  Subtext = Some(TextSource.Literal "Reported by the branch — readable, not settable") } ] }

// ─── The view ────────────────────────────────────────────────────────────────

let private effectTones: Map<string, ToneVariant> =
  Map
    [ "read", ToneVariant.Info
      "write", ToneVariant.Brand
      "navigate", ToneVariant.Warning
      "invoke", ToneVariant.Success ]

let private row (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.markdown id text |> Node.withRole StyleRole.Caption

let private controlCard (ix: int) (seen: SeenControl) : Node<Msg> =
  let p = sprintf "ar-seen-%d" ix

  let attributeLines =
    [ "data-fuaran-module", seen.Module
      "data-fuaran-field", seen.Field
      "data-fuaran-shape", seen.Shape
      "data-fuaran-controllable", seen.Controllable ]
    @ (match seen.Values with
       | Some v -> [ "data-fuaran-values", v ]
       | None -> [])
    @ (match seen.Aria with
       | Some v -> [ "aria-description", v ]
       | None -> [])

  let writable = seen.Controllable = "true"

  Fuaran.box
    p
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal seen.Field)
        Children =
          [ yield
              row
                (p + "-head")
                [ Fuaran.badge (p + "-shape") { Label = TextSource.Literal seen.Shape }
                  |> Node.withTone ToneVariant.Info
                  |> Exhibit.part "ar-tag"
                  Fuaran.badge
                    (p + "-flag")
                    { Label = TextSource.Literal(if writable then "may be set" else "readable only") }
                  |> Node.withTone (
                    if writable then
                      ToneVariant.Success
                    else
                      ToneVariant.Warning
                  )
                  |> Exhibit.part "ar-tag"
                  Fuaran.badge (p + "-tag") { Label = TextSource.Literal("<" + seen.Tag + ">") }
                  |> Exhibit.part "ar-element" ]
            match seen.Description with
            | Some text -> yield caption (p + "-desc") text
            | None -> ()
            yield
              Fuaran.table
                (p + "-now")
                { Defaults.table<Msg> with
                    Headers = [ TextSource.Literal "value now" ]
                    Rows = [ [ TextSource.Literal seen.ValueNow ] ] }
              |> Exhibit.part "table ar-table ar-now"
            yield
              Fuaran.tableWithColumns
                (p + "-phrases")
                [ TableColumn.tonedPill "effect" effectTones ToneVariant.Default
                  TableColumn.text "phrases it declares" ]
                { Defaults.table<Msg> with
                    Headers = [ "effect"; "phrases it declares" ] |> List.map TextSource.Literal
                    Rows =
                      [ for phrase, effect in seen.Commands -> [ TextSource.Literal effect; TextSource.Literal phrase ] ] }
              |> Exhibit.part "table ar-table ar-phrases"
            if not (List.isEmpty seen.Aliases) then
              yield
                Fuaran.table
                  (p + "-aliases")
                  { Defaults.table<Msg> with
                      Headers = [ "synonym it resolves"; "value" ] |> List.map TextSource.Literal
                      Rows =
                        [ for alias, canonical in seen.Aliases ->
                            [ TextSource.Literal alias; TextSource.Literal canonical ] ] }
                |> Exhibit.part "table ar-table ar-aliases"
            match seen.Values with
            | Some raw -> yield Fuaran.codeBlock (p + "-values") "json" raw |> Exhibit.part "code-light"
            | None ->
              yield
                caption (p + "-none") "No declared bound — the absence says it; there is no \"unconstrained\" marker."
            yield
              Fuaran.disclosure
                (p + "-verbatim")
                { Defaults.disclosure<Msg> with
                    Heading = TextSource.Literal "The attributes, verbatim"
                    Children =
                      [ Fuaran.codeBlock
                          (p + "-verbatim-code")
                          "text"
                          (attributeLines
                           |> List.map (fun (name, value) -> name + "=\"" + value + "\"")
                           |> String.concat "\n") ] }
              |> Exhibit.part "wire" ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline
  |> Exhibit.part "ar-card"

let private view (model: Model) : TreeView<Msg> =
  let pagePanel =
    Exhibit.panelTree
      "ar-page"
      "The page"
      "An ordinary hold request at a small library. Nothing about it looks unusual, and nothing about it is: it is a typed Fuaran tree drawn by the same renderer as every other page here. Change anything, then re-read it below."
      [ yield holdForm model
        if model.Placed then
          yield
            Fuaran.callout
              "ar-placed"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Hold placed")
                  Body =
                    TextSource.Literal
                      "The submit is part of the form's tree, not a handler hung on the element: the button names an action, and this page runs it through its own update." }
            |> Node.withTone ToneVariant.Success

          yield
            Fuaran.secondaryButton
              "ar-start-again"
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "Start again"
                  OnClick = Action.dispatch Msg.StartAgain } ]

  let found = List.length model.Seen

  let agentPanel =
    Exhibit.panelTree
      "ar-agent"
      "What an agent sees"
      "Not a description of the read — the read itself. This pane runs `querySelectorAll(\"[data-fuaran-field]\")` against the live page above, parses each payload with the browser's own `JSON.parse`, and prints what came back. Edit the form, press re-read, and watch the values move."
      [ row
          "ar-readbar"
          [ Fuaran.primaryButton
              "ar-reread"
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "Re-read the page"
                  OnClick = Action.dispatch Msg.Reread }
            Fuaran.badge
              "ar-readcount"
              { Label =
                  TextSource.Literal(
                    sprintf
                      "%d control%s found · %d read%s so far"
                      found
                      (if found = 1 then "" else "s")
                      (model.Reads + 1)
                      (if model.Reads = 0 then "" else "s")
                  ) }
            |> Exhibit.part "ar-readcount" ]
        Exhibit.tilesTree "ar-controls" 19.0 (model.Seen |> List.mapi controlCard) ]

  let registryFacts =
    let registeredLine =
      match model.Registered with
      | Some(regions, fields, _) ->
        sprintf "Registered here: %d region, %d declared controls — the same set the attributes carry." regions fields
      | None -> "Registering this page's declaration…"

    let surfaceLine =
      match model.Registered with
      | Some(_, _, true) ->
        "This build also publishes the in-page introspection surface, so the same enumeration is available programmatically from the console."
      | _ ->
        "This build does not publish the in-page introspection surface — it is a debug-build opt-in, and a production page has no obligation to carry one. The attributes above are unaffected: they are in the DOM either way, which is the whole reason to put them there."

    let regionLine =
      sprintf
        "Region-level phrases (they address the region, not a control): %s."
        (declaredModuleCommands
         |> List.map (fun c -> "“" + c.Phrase + "” (" + CommandEffect.toWire c.Effect + ")")
         |> String.concat ", ")

    [ registeredLine; surfaceLine; regionLine ]

  let registryPanel =
    Exhibit.panelTree
      "ar-registry"
      "The same declaration, queryable"
      "The DOM is the surface every reader already reaches, so it is where the declaration lives. The renderer also carries a registry for it, and this page registers itself there on arrival — one declaration, two ways to ask."
      [ Exhibit.pointsTree "ar-facts" registryFacts ]

  Exhibit.frameTree
    "ar"
    "The Agent-Readable Page"
    (Exhibit.ledeTree
      "px-lede-ar"
      "An assistant driving a web page today is mostly guessing: it looks at a rendering, infers what the controls might be, tries something, and learns from the failure. It does not have to be that way. A page whose interface is typed data can also declare, in the page itself, what it may be asked to do — the phrasings it understands, the synonyms it resolves, and the values each control accepts. Below is such a page, and beside it, exactly what a machine reading it gets back.")
    [ pagePanel; agentPanel; registryPanel ]
    (Exhibit.honestyMarkdownTree
      "px-honesty-ar"
      "What is real here, and what is staged"
      [ "The read is real. The pane above walks the live DOM and reports what it finds; nothing in it is fed from the values that wrote the attributes. If the two ever disagreed, you would see the DOM's answer, not the page's intention."
        "The vocabulary is real. The shapes, the effects, and the three value-hint forms come from the shipped affordance types, and every payload is minted by the same canonical JSON encoder the wire format uses — so these strings cannot drift from the vocabulary they claim to speak."
        "The declaration is hand-authored. This page plays the host and says what its own controls afford; deriving such a declaration automatically is a host's business, and a host that derives nothing still answers honestly — an empty enumeration is a legitimate answer, never an error."
        "Absence carries meaning, and never as a null. An open end of a range is omitted, because a half-open bound is a real declaration and a sentinel would be a lie. A control the page chose not to publish is simply not in the list — a reader cannot tell withheld from never-existed, which is what makes silence a usable refusal. Saying \"readable only\" is the different, weaker statement: you may ask, you may not set."
        "Nothing leaves the tab. There is no key, no network call, and no model — the whole exchange is this page reading itself." ])
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, ArEffect, ArResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map [ ResourceKey [ "registration" ], ArResource.Registration ]
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase handle startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
