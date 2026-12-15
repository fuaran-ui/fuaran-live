module Fuaran.Showcase.Contact

// ============================================================================
//  Contact – the last exhibit. Even reaching us is UI-as-data, client-side.
//
//  The form is a Fuaran tree: what you type renders live as a Fuaran card, and
//  "Show the wire" reveals your note as canonical Fuaran JSON. There is NO
//  backend – "Send" composes a `mailto:` in your browser and hands it to your
//  own mail client. The site never receives, stores, or transmits the message.
//  So contact closes the argument the demos open: UI-as-data, nothing uploaded.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

[<Emit("encodeURIComponent($0)")>]
let private encodeUri (s: string) : string = jsNative

/// Fire a URL (a `mailto:`) at click time, so no `mailto:` is ever written into
/// the page – that is the string email harvesters grep for first.
[<Emit("window.location.href = $0")>]
let private navigate (url: string) : unit = jsNative

// Anti-harvest: the address is assembled at runtime from split parts, so the
// contiguous string never appears as a literal in the JS bundle, and the mailto:
// is built on click (below) rather than baked into any href. Together with the
// SPA serving an empty document, that defeats the HTML-scrape, mailto:-regex and
// bundle-grep harvesters. (A JS-executing headless scraper can still read the
// rendered text – airtight would need a backend relay, which this page avoids.)
let private contactEmail = String.concat "@" [ "andrew"; "fuaran.com" ]

/// Hosted email-updates signup URL (a provider-run form: Buttondown / EmailOctopus /
/// a fuaran-ui.io page). The subscribe section renders ONLY when this is non-empty,
/// so shipping it blank is safe – set the URL here to turn it on. The list is stored
/// with the provider, never by this site, so the "nothing uploaded" promise holds.
let private subscribeUrl = "https://buttondown.com/fuaran-ui"

// The list provider's host is declared for hyperlinks in `Registry.pageEgress`,
// which lays it over the site's render policy while this page is the route, so
// the link below is drawn under a declaration rather than around one.

/// The visitor's note, as a Fuaran tree – the live preview + the wire source.
let private noteTree (name: string) (message: string) : Node<unit> =
  Fuaran.card
    "ct-note"
    { Defaults.card with
        Heading = Some(TextSource.Literal(if name.Trim() = "" then "Your message" else name.Trim()))
        Children =
          [ Fuaran.markdown
              "ct-note-body"
              (if message.Trim() = "" then
                 "_start typing your message…_"
               else
                 message) ] }

/// The `mailto:` – the whole delivery mechanism, composed client-side. The human
/// message leads; a one-line provenance note reinforces that it travelled as data.
let private buildMailto (name: string) (email: string) (message: string) : string =
  let signature =
    [ (if name.Trim() = "" then "" else "\n\n– " + name.Trim())
      (if email.Trim() = "" then "" else "  (" + email.Trim() + ")")
      "\n\n(sent from the Fuaran demo site – composed as UI-as-data in the browser; nothing was uploaded)" ]
    |> String.concat ""

  sprintf
    "mailto:%s?subject=%s&body=%s"
    contactEmail
    (encodeUri "Hello from the Fuaran demo site")
    (encodeUri (message + signature))

type private Model =
  { Name: string
    Email: string
    Message: string
    Copied: bool }

[<RequireQualifiedAccess>]
type private Msg =
  | SetName of string
  | SetEmail of string
  | SetMessage of string
  | Send
  | Copied
  | NoOp

[<RequireQualifiedAccess>]
type private ContactEffect =
  /// Hand the composed `mailto:` to the visitor's own mail client.
  | OpenMail of url: string

let private handle (eff: ContactEffect) : Handled<Msg> =
  match eff with
  | ContactEffect.OpenMail url ->
    { Invocation =
        { Kind = "contact/open-mail"
          Args = None
          Destination = Local }
      Perform = fun _ -> Signal(fun () -> navigate url) }

let private init (_flags: string) : Model * Step<Msg, ContactEffect> list =
  { Name = ""
    Email = ""
    Message = ""
    Copied = false },
  []

let private isBlank (s: string) = s.Trim() = ""

// The mailto: is built only when a send is asked for (never in an href / the DOM).
let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, ContactEffect> list =
  match msg with
  | Msg.SetName v -> { model with Name = v }, []
  | Msg.SetEmail v -> { model with Email = v }, []
  | Msg.SetMessage v -> { model with Message = v }, []
  | Msg.Send when isBlank model.Message -> model, []
  | Msg.Send -> model, [ Do(ContactEffect.OpenMail(buildMailto model.Name model.Email model.Message)) ]
  | Msg.Copied -> { model with Copied = true }, []
  | Msg.NoOp -> model, []

let private field
  (id: string)
  (label: string)
  (help: string)
  (kind: FormFieldKind<Msg>)
  (required: bool)
  : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = kind
    Required = required
    Help = Some(TextSource.Literal help)
    Rule = None
    Affordance = None }

let private form (model: Model) : Node<Msg> =
  Fuaran.form
    "ct-form"
    { Defaults.form with
        SubmitLabel = TextSource.Literal "Send via your mail client →"
        // Not `Disabled`: that disables the whole fieldset, fields included, so a
        // blank message could never be typed. A blank send is refused in update.
        OnSubmit = Action.dispatch Msg.Send
        Fields =
          [ field
              "ct-name"
              "Your name"
              "For example, Ada Lovelace."
              (FormFieldKind.textControl (Binding.Static(Some model.Name), Msg.SetName >> Action.dispatch))
              false
            field
              "ct-email"
              "Your email (optional)"
              "For example, ada@example.com."
              (FormFieldKind.textControl (Binding.Static(Some model.Email), Msg.SetEmail >> Action.dispatch))
              false
            field
              "ct-message"
              "Message"
              "What's on your mind?"
              (FormFieldKind.textAreaControl (Binding.Static(Some model.Message), 5, Msg.SetMessage >> Action.dispatch))
              true ] }

let private actions (model: Model) : Node<Msg> =
  Fuaran.box
    "ct-actions"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children =
          [ Fuaran.secondaryButton
              "ct-copy"
              { Defaults.button with
                  Label = TextSource.Literal(if model.Copied then "Copied ✓" else "Copy address")
                  Icon = Some "copy"
                  OnClick =
                    Action.Chain
                      [ Action.WriteToClipboard(TextSource.Literal contactEmail)
                        Action.dispatch Msg.Copied ] }
            Fuaran.markdown "ct-plain" "Or write to" |> Node.withRole StyleRole.Caption
            Fuaran.tertiaryButton
              "ct-email-link"
              { Defaults.button with
                  Label = TextSource.Literal contactEmail
                  OnClick = Action.dispatch Msg.Send }
            Fuaran.markdown "ct-plain-tail" "directly." |> Node.withRole StyleRole.Caption ] }

let private preview (model: Model) : Node<Msg> =
  let tree = noteTree model.Name model.Message

  Fuaran.box
    "ct-preview"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Your note, as a Fuaran tree")
        Children =
          [ Node.mapMsg (fun () -> Msg.NoOp) tree
            Exhibit.wireDrawerTree "ct-wire" "Show the wire – your note is data" (CJson.encodeNode tree) ] }
  |> Node.withSurface SurfaceRole.Sunken

let private subscribe: Node<Msg> =
  Fuaran.box
    "ct-subscribe"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Email updates")
        Children =
          [ Fuaran.markdown
              "ct-subscribe-note"
              "Want the occasional note when something ships? The list is run by a dedicated email provider – your address is stored with them, with one-click unsubscribe, and never with this site."
            Fuaran.linkSpec
              "ct-subscribe-link"
              { Href = Binding.Static(Some subscribeUrl)
                Label = TextSource.Literal "Subscribe to updates →"
                Download = false
                Rel = Some "noreferrer"
                Target = Some "_blank"
                Protection = None } ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private view (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "ct"
    "Get in touch"
    (Exhibit.ledeTree
      "ct-lede"
      "Even this is UI-as-data. Type a note and watch it become a Fuaran value, live. There is no backend: when you send, your own mail client sends it – the site never sees your message, stores it, or transmits it.")
    [ Fuaran.gridLayoutTemplated
        "ct-grid"
        "repeat(auto-fit, minmax(min(20rem, 100%), 1fr))"
        { Defaults.gridLayout<Msg> with
            Cols = 2
            Children =
              [ Fuaran.box
                  "ct-form-col"
                  { Defaults.box with
                      Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 12)
                      Role = BoxRole.Group
                      Children = [ form model; actions model ] }
                preview model ] }
      subscribe ]
    (Exhibit.honestyMarkdownTree
      "ct-honesty"
      "How honest is this?"
      [ "There is no server and no form endpoint. \"Send\" opens your own mail client with the message pre-filled – the site never receives, stores, or transmits what you type."
        "The address is assembled in your browser and never written into the page as a link, so the link-scraping bots that harvest addresses come up empty."
        "The preview is your message rendered live through the same Fuaran.UI.Renderer as every demo, and the wire above is its real canonical JSON – the note genuinely is a typed value."
        "Contact, like everything here, is [UI-as-data](#/pillar/intent) – client-side, nothing uploaded." ])
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, ContactEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
