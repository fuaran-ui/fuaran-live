module Fuaran.Showcase.Send

// ============================================================================
//  Send Me That App – one artefact, three projections. Pillar: "one wire, many
//  worlds".
//
//  Because the app is a tree, "render" is a choice of projection, not an
//  architecture. The same `Node<unit>` is shown three ways from one wire:
//
//   • Live – the full interactive F# render.
//   • Email – a REAL email-safe projection (this page's net-new surface): a walk
//     over the tree that emits table-based, inline-styled, no-JS HTML for the
//     Display subset; Tabs degrade to STACKED SECTIONS (every pane under its
//     label – a per-kind degradation policy, possible because the tree is
//     typed); other interactive kinds become "open live" links. HTML email is
//     the most hostile render target in computing, and it drops out of the same
//     tree.
//   • Document – the render shape a crawler / SSR host sees (class + aria
//     parity-locked to the server renderer), with a mock search-result card the
//     typed crawlable links produce.
//
//  The wire JSON in the drawer is identical across all three tabs – the whole
//  point: zero forks, one artefact.
//
//  The email projection is a pure string over the tree, drawn in the renderer's
//  sealed inline-document frame (`Exhibit.inlineDocumentTree`) so no raw HTML
//  enters this page's own DOM. The document tab's view-source is the markup the
//  renderer actually produced: a command reads it back after paint and the
//  string lives in the model.
//
//  Honest scope: the email projection runs for real, client-side, over the live
//  tree. The genuine server-side SSR + islands hydration (and the "hydration
//  x-ray") need the Giraffe/SSR host – declared, not faked here; the document tab
//  shows the parity-locked render shape a browser produces from the same tree.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.OpStream.Abstractions

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── The one artefact ─────────────────────────────────────────────────────────

let private kpi (id: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private artefact: Node<unit> =
  Fuaran.box
    "sm-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Weekly performance")
        Children =
          [ Fuaran.markdown "sm-intro" "Your Monday digest – the very same dashboard you can open live."
            Fuaran.box
              "sm-kpis"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ kpi "sm-rev" "Revenue" "£128k"
                      kpi "sm-ord" "Orders" "1,318"
                      kpi "sm-mar" "Margin" "58%" ] }
            (Fuaran.callout
              "sm-cta"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Headline")
                  Body = TextSource.Literal "Revenue up 18% QoQ, led by Stark Industries." }
             |> Node.withTone ToneVariant.Brand)
            Fuaran.markdown "sm-note" "Top account this week: **Stark Industries** at £6,750."
            Fuaran.tabs
              "sm-tabs"
              { Defaults.tabs with
                  ActiveIndex = Binding.State("sm-active-tab", Some 0)
                  TabHeaders =
                    Some
                      [ { Defaults.tabHeader with
                            Label = TextSource.Literal "This week" }
                        { Defaults.tabHeader with
                            Label = TextSource.Literal "Last week" }
                        { Defaults.tabHeader with
                            Label = TextSource.Literal "Notes" } ]
                  Children =
                    [ Fuaran.markdown "sm-tab-week" "Revenue **£128k** (+18% QoQ) across 1,318 orders at 58% margin."
                      Fuaran.markdown "sm-tab-prev" "Last week closed at **£108k** across 1,204 orders at 55% margin."
                      Fuaran.markdown
                        "sm-tab-notes"
                        "Stark Industries renewal signed; Wayne Enterprises trial extended to Q3." ] }
            Fuaran.primaryButton
              "sm-open"
              { Defaults.button with
                  Label = TextSource.Literal "Refresh data"
                  OnClick = Action.navigate "dashboard/refresh" } ] }

let private artefactJson = CJson.encodeNode artefact

// ─── The email-safe projection (the net-new render target) ───────────────────

let private txt (ts: TextSource) : string =
  match ts with
  | TextSource.Literal s -> s
  | _ -> ""

let private esc (s: string) : string =
  s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;")

// Minimal **bold** → <strong>, then escape the rest – enough for the digest copy.
let private mdInline (s: string) : string =
  let escaped = esc s
  System.Text.RegularExpressions.Regex.Replace(escaped, @"\*\*(.+?)\*\*", "<strong>$1</strong>")

let private childrenOf (n: Node<unit>) : Node<unit> list =
  match n.Kind with
  | NodeKind.Box s -> s.Children
  | _ -> []

let private isHorizontal (n: Node<unit>) : bool =
  match n.Kind with
  | NodeKind.Box s ->
    match s.Layout with
    | LayoutMode.Flex(dir, _, _) -> dir = Orientation.Horizontal
    | _ -> false
  | _ -> false

let private headingOf (n: Node<unit>) : string option =
  match n.Kind with
  | NodeKind.Box s -> s.Heading |> Option.map txt
  | _ -> None

// A KPI cell = a Box with a heading + exactly one Markdown value child.
let private asKpi (n: Node<unit>) : (string * string) option =
  match headingOf n, childrenOf n with
  | Some label, [ v ] ->
    match v.Kind with
    | NodeKind.Markdown m -> Some(label, txt m.Text)
    | _ -> None
  | _ -> None

let rec private emailNode (n: Node<unit>) : string =
  match asKpi n with
  | Some(label, value) ->
    sprintf
      "<div style=\"font:12px Arial,sans-serif;color:#7a7a86;text-transform:uppercase;letter-spacing:.4px\">%s</div><div style=\"font:700 22px Arial,sans-serif;color:#1c1c22;margin-top:2px\">%s</div>"
      (esc label)
      (esc value)
  | None ->

    match n.Kind with
    | NodeKind.Box s ->
      let head =
        match s.Heading |> Option.map txt with
        | Some h when h <> "" ->
          sprintf "<h2 style=\"font:700 20px Arial,sans-serif;color:#1c1c22;margin:0 0 10px\">%s</h2>" (esc h)
        | _ -> ""

      if isHorizontal n then
        let cells =
          s.Children
          |> List.map (fun c ->
            sprintf
              "<td valign=\"top\" style=\"padding:12px;border:1px solid #e2e2e8;border-radius:6px\">%s</td>"
              (emailNode c))
          |> String.concat "<td style=\"width:10px\"></td>"

        head
        + sprintf
            "<table cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%%;margin:8px 0\"><tr>%s</tr></table>"
            cells
      else
        head + (s.Children |> List.map emailNode |> String.concat "")
    | NodeKind.Heading h ->
      sprintf "<h2 style=\"font:700 20px Arial,sans-serif;color:#1c1c22;margin:0 0 8px\">%s</h2>" (esc (txt h.Text))
    | NodeKind.Markdown m ->
      sprintf "<p style=\"font:15px/1.5 Arial,sans-serif;color:#3a3a44;margin:8px 0\">%s</p>" (mdInline (txt m.Text))
    | NodeKind.Callout c ->
      let h =
        match c.Heading |> Option.map txt with
        | Some x when x <> "" -> sprintf "<strong style=\"color:#1c1c22\">%s</strong><br>" (esc x)
        | _ -> ""

      sprintf
        "<table cellpadding=\"0\" cellspacing=\"0\" style=\"width:100%%;margin:10px 0\"><tr><td style=\"padding:12px 14px;background:#eef2ff;border-left:4px solid #3358d4;font:15px/1.5 Arial,sans-serif;color:#2a2a34\">%s%s</td></tr></table>"
        h
        (esc (txt c.Body))
    | NodeKind.Tabs t ->
      // Email cannot run the tab switcher, so Tabs degrade to STACKED SECTIONS:
      // every pane rendered sequentially under its tab label. Nothing hidden,
      // nothing to click – the typed tree makes the degradation a policy, not
      // a scrape. Labels come from TabHeaders (1:1 with Children, FUARAN047)
      // or fall back to the pane's own heading / a positional caption.
      let headerFor (i: int) (c: Node<unit>) : string =
        match t.TabHeaders with
        | Some hs when i < hs.Length -> txt hs.[i].Label
        | _ ->
          match headingOf c with
          | Some h -> h
          | None -> sprintf "Section %d" (i + 1)

      t.Children
      |> List.mapi (fun i c ->
        sprintf
          "<h3 style=\"font:700 15px Arial,sans-serif;color:#1c1c22;margin:14px 0 2px;padding-top:10px;border-top:1px solid #e2e2e8\">%s</h3>%s"
          (esc (headerFor i c))
          (emailNode c))
      |> String.concat ""
    | NodeKind.Button b ->
      sprintf
        "<a href=\"#/demo/send-me\" style=\"display:inline-block;margin:10px 0;padding:11px 18px;background:#3358d4;color:#fff;text-decoration:none;border-radius:6px;font:600 14px Arial,sans-serif\">▸ %s – open the live dashboard</a>"
        (esc (txt b.Label))
    | _ -> "<p style=\"font:14px Arial,sans-serif;color:#7a7a86\">▸ (interactive element – open the live dashboard)</p>"

let private emailHtml: string =
  "<div style=\"max-width:600px;margin:0 auto;background:#fff;padding:20px\">"
  + emailNode artefact
  + "</div>"

// ─── The page ────────────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Pane =
  | Live
  | Email
  | Document

type private Model =
  {
    Pane: Pane
    /// The document pane's rendered markup, read back after paint; `None` until read.
    DocSource: string option
  }

[<RequireQualifiedAccess>]
type private Msg =
  | SelectPane of string
  | DocSourceRead of string
  | NoOp

[<RequireQualifiedAccess>]
type private SendEffect =
  /// Read the document pane's rendered markup once it has painted.
  | ReadDocSource

/// The attribute that marks the document pane's render, which the read finds.
[<Literal>]
let private DocRenderAttr = "data-sm-doc-render"

// Two animation frames: the first lands after React commits the pane, the
// second after the browser has painted it, so the markup read is the markup shown.
[<Emit("""requestAnimationFrame(function(){requestAnimationFrame(function(){var el=document.querySelector('[data-sm-doc-render]');$0(el?el.innerHTML:'');});})""")>]
let private readAfterPaint (onRead: string -> unit) : unit = jsNative

let private handle (eff: SendEffect) : Handled<Msg> =
  match eff with
  | SendEffect.ReadDocSource ->
    { Invocation =
        { Kind = "send/read-document"
          Args = None
          Destination = Local }
      Perform = fun _ -> Reply(fun deliver -> readAfterPaint (Msg.DocSourceRead >> deliver "read")) }

let private paneKey (p: Pane) : string =
  match p with
  | Pane.Live -> "live"
  | Pane.Email -> "email"
  | Pane.Document -> "document"

let private paneOf (key: string) : Pane =
  match key with
  | "email" -> Pane.Email
  | "document" -> Pane.Document
  | _ -> Pane.Live

let private init (_flags: string) : Model * Step<Msg, SendEffect> list =
  { Pane = Pane.Live; DocSource = None }, []

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, SendEffect> list =
  match msg with
  | Msg.SelectPane key ->
    let pane = paneOf key

    if pane = model.Pane then
      model, []
    elif pane = Pane.Document then
      { model with Pane = pane }, [ Do SendEffect.ReadDocSource ]
    else
      { model with Pane = pane }, []
  | Msg.DocSourceRead html ->
    { model with
        DocSource = (if html = "" then None else Some html) },
    []
  | Msg.NoOp -> model, []

// The exemplar is an artefact on display, not a live dashboard. Its one gated
// action, "Refresh data", navigates to `dashboard/refresh`; drawn inside this
// showcase that would steer the whole site to a route that does not exist, so
// the copy on display holds the click (the wire in the drawer is untouched).
let rec private onDisplay (n: Node<Msg>) : Node<Msg> =
  match n.Kind with
  | NodeKind.Box s ->
    { n with
        Kind =
          NodeKind.Box
            { s with
                Children = s.Children |> List.map onDisplay } }
  | NodeKind.Button b ->
    { n with
        Kind =
          NodeKind.Button
            { b with
                OnClick = Action.dispatch Msg.NoOp } }
  | _ -> n

let private exhibited: Node<Msg> =
  artefact |> Node.mapMsg (fun () -> Msg.NoOp) |> onDisplay

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private livePane: Node<Msg> =
  Fuaran.box
    "sm-stage"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children = [ exhibited ] }
  |> Node.withSurface SurfaceRole.Region

let private emailPane: Node<Msg> =
  Fuaran.box
    "sm-inbox"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
        Role = BoxRole.Group
        Children =
          [ caption "sm-inbox-from" "Analytics · digests@fuaran-ui.ai"
            Fuaran.text "sm-inbox-subj" "Your Monday performance digest"
            |> Node.withEmphasis Emphasis.Loud
            Exhibit.inlineDocumentTree
              "sm-email-body"
              "The digest as an email client receives it: table-based, inline-styled, no script."
              emailHtml ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private documentPane (docSource: string option) : Node<Msg> =
  Fuaran.box
    "sm-doc"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Group
        Children =
          [ yield
              Fuaran.card
                "sm-search-card"
                { Defaults.card with
                    Heading = Some(TextSource.Literal "Weekly performance – live dashboard")
                    Children =
                      [ caption "sm-search-url" "fuaran-ui.ai › dashboards › weekly-performance"
                        Fuaran.text
                          "sm-search-desc"
                          "Your Monday digest – the very same dashboard you can open live. Revenue £128k · Orders 1,318 · Margin 58% · Revenue up 18% QoQ…" ] }
            yield caption "sm-doc-tag" "what renders (static markup – no client runtime needed)"
            yield
              Fuaran.box
                "sm-doc-render"
                { Defaults.box with
                    Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                    Role = BoxRole.Group
                    Children = [ exhibited ] }
              |> Node.withExtraAttribute DocRenderAttr "true"
              |> Node.withSurface SurfaceRole.Sunken
            match docSource with
            | Some html ->
              yield
                Fuaran.disclosure
                  "sm-viewsource"
                  { Defaults.disclosure<Msg> with
                      Heading = TextSource.Literal "View source – the class + aria a crawler and the SSR host both see"
                      Children = [ Fuaran.codeBlock "sm-source" "html" html ] }
            | None -> () ] }

let private honestyNotes: string list =
  [ "All three tabs are projections of the same wire tree – the JSON in the drawer is byte-identical across them. Because the app is data, \"render\" is a choice of target, not a rebuild."
    "The email tab is a real render target: a walk over the tree emitting table-based, inline-styled, no-JS HTML for the Display subset. Tabs degrade to stacked sections (every pane visible under its label – a per-kind policy the typed tree makes possible); other interactive kinds project to open-live links. HTML email is the most hostile target there is, and it falls out of the same artefact – reusable as scheduled report digests, not just a demo. It is drawn here as the mail client receives it, in a sealed frame that runs no script."
    "Honest limits: the document tab shows the render shape a crawler and the server renderer both produce (class + aria are parity-locked by the conformance corpus), but genuine server-side SSR and islands hydration – the \"hydration x-ray\" – need the SSR host and are declared here, not run in this static page."
    "The \"Refresh data\" button on display is held: the exemplar is an artefact, not a live dashboard, and its navigation would steer this whole site."
    "The dashboard that arrives in your Monday email and the one you click into are the same bytes – the [one-wire-many-worlds](#/pillar/wire) thesis, at the projection layer." ]

let private paneOptions: SelectOption list =
  [ "live", "Live – the interactive app"
    "email", "Email – an email-safe digest"
    "document", "Document – crawlable, no client runtime" ]
  |> List.map (fun (value, label) ->
    ({ Value = value
       Label = TextSource.Literal label }
    : SelectOption))

let private view (model: Model) : TreeView<Msg> =
  let picker =
    Fuaran.filters
      "sm-projection"
      [ { Name = "projection"
          Label = TextSource.Literal "Projection"
          Kind =
            FormFieldKind.segmentedChoiceControl (
              Binding.Static(Some paneOptions),
              Binding.Static(Some(paneKey model.Pane)),
              Option.defaultValue "" >> Msg.SelectPane >> Action.dispatch
            ) } ]

  let pane =
    match model.Pane with
    | Pane.Live -> livePane
    | Pane.Email -> emailPane
    | Pane.Document -> documentPane model.DocSource

  Exhibit.frameTree
    "sm"
    "Send Me That App"
    (Exhibit.ledeTree
      "px-lede-sm"
      "The same app, three ways: a crawlable document a search engine can read, an email-safe digest, and the live interactive thing – one artefact, zero forks.")
    [ picker
      pane
      Exhibit.wireDrawerTree "sm-wire" "Show the wire – one artefact behind all three tabs" artefactJson ]
    (Exhibit.honestyMarkdownTree "px-honesty-sm" "One artefact, zero forks" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, SendEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
