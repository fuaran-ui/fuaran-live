module Fuaran.Showcase.Pages

// ============================================================================
//  Routing + pure-Fuaran per-route views + the shared chrome builders.
//
//  Navigation is by hash route (static-hostable, no server rewrites): every link
//  renders through Fuaran.link, and App.fs observes location changes via
//  Fuaran.MVU.Browser's StandardResource.Location. All chrome (topbar, nav,
//  landing, pillar indices, footer) is authored directly as Fuaran.UI Node<'Msg>
//  trees with landmark BoxRoles (`Header`, `Navigation`, `Section`, `Footer`)
//  inside a single outer `BoxRole.Main` owned by App.fs.
// ============================================================================

open Fable.Core
open Fable.React
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.Showcase

/// The playground lives on its own origin (D8/D10 – one repo, two origins).
let playgroundOrigin: string = Pillars.playgroundOrigin

// ─── routing ────────────────────────────────────────────────────────────────

type Route =
  | Home
  | PillarPage of Pillars.Pillar
  /// A registry page, by id. Keeping the id rather than the record preserves
  /// clean structural equality in the host model.
  | DemoPage of string
  | EvaluationPage
  | ContactPage
  | NotFound of string

let parseHash (raw: string) : Route =
  let trimmed = if raw.StartsWith "#" then raw.Substring 1 else raw

  // A route may carry a page-data suffix after '?' – e.g. Teleport's
  // fragment-encoded bundle (#/demo/teleport?t=FT1…). Strip it before matching.
  let pathOnly =
    match trimmed.IndexOf '?' with
    | -1 -> trimmed
    | i -> trimmed.Substring(0, i)

  let h = pathOnly.Trim('/')

  if h = "" then
    Home
  else
    let parts = h.Split('/')

    match parts.[0] with
    | "evaluation" -> EvaluationPage
    | "contact" -> ContactPage
    | "colour-designer" -> DemoPage "colour-designer"
    | "pillar" when parts.Length > 1 ->
      match Pillars.pillarBySlug parts.[1] with
      | Some p -> PillarPage p
      | None -> NotFound raw
    | "demo" when parts.Length > 1 ->
      match Registry.pageById parts.[1] with
      | Some d -> DemoPage d.Id
      | None -> NotFound raw
    | _ -> NotFound raw

/// Extract the hash fragment (or empty for the bare root URL) from a full
/// browser location URL before parsing.
let parseHref (href: string) : Route =
  let idx = href.IndexOf '#'
  if idx >= 0 then parseHash (href.Substring idx) else Home

let homeHash = "#/"
let evaluationHash = "#/evaluation"
let contactHash = "#/contact"
let pillarHash (p: Pillars.Pillar) : string = "#/pillar/" + Pillars.pillarSlug p
let demoHash (d: Registry.Page) : string = "#/demo/" + d.Id

// ─── shared chrome builders (pure Fuaran Node<'Msg>) ────────────────────────

let private navItem (id: string) (href: string) (label: string) (titleOpt: string option) (active: bool) : Node<'Msg> =
  let baseNode =
    Fuaran.linkSpec
      id
      { Defaults.link with
          Href = Binding.Static(Some href)
          Label = TextSource.Literal label }
    |> fun n ->
      match titleOpt with
      | Some t -> Node.withTooltip (TextSource.Literal t) n
      | None -> n

  if active then
    baseNode
    |> Node.withTone ToneVariant.Brand
    |> Node.withAppearance Appearance.Solid
    |> Node.withExtraAttribute "aria-current" "page"
  else
    baseNode |> Node.withAppearance Appearance.Plain

/// Pure-Fuaran top header (`BoxRole.Header`, id `ds-topbar`).
let topbarTree (dark: bool) (toggleMsg: 'Msg) : Node<'Msg> =
  let toggleLabel =
    if dark then
      "Switch to light theme"
    else
      "Switch to dark theme"

  let markSrc =
    if dark then
      "brand/fuaran-mark-mist.svg"
    else
      "brand/fuaran-mark.svg"

  Fuaran.box
    "ds-topbar"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 12)
        Role = BoxRole.Header
        Children =
          [ Fuaran.box
              "ds-brand"
              { Defaults.box<'Msg> with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, false, Some 8)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.image "ds-brand-mark" markSrc "Fuaran"
                      Fuaran.link "ds-brand-word" homeHash "fuaran"
                      |> Node.withVoice FontVoice.Display ] }
            Fuaran.badge "ds-egress-badge" { Label = TextSource.Literal "🔒 Zero-egress" }
            |> Node.withTone ToneVariant.Success
            |> Node.withAppearance Appearance.Subtle
            |> Node.withTooltip (
              TextSource.Literal
                "Nothing leaves your browser – no server, no upload, no account, no key. Every page runs entirely client-side, and this origin's Content-Security-Policy permits no network calls beyond the site itself."
            )
            Fuaran.secondaryButton
              "ds-theme-toggle"
              { Defaults.button<'Msg> with
                  Label = TextSource.Literal(if dark then "☀" else "☾")
                  OnClick = Action.dispatch toggleMsg }
            |> Node.withAccessibility (
              Some
                { Defaults.Accessibility.empty with
                    Role = Some AriaRole.Button
                    Label = Some(Binding.Static(Some toggleLabel)) }
            )
            |> Node.withTooltip (TextSource.Literal toggleLabel)
            Fuaran.markdown "ds-brand-tagline" "The source for generative UI"
            |> Node.withRole StyleRole.Caption ] }
  |> Node.withSurface SurfaceRole.Chrome

/// Pure-Fuaran pillar navigation (`BoxRole.Navigation`, id `ds-nav`).
let pillarNavTree (current: Route) : Node<'Msg> =
  let activePillar =
    match current with
    | PillarPage x -> Some x
    | DemoPage id -> Registry.pageById id |> Option.map _.Pillar
    | _ -> None

  Fuaran.box
    "ds-nav"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Navigation
        Children =
          [ navItem "ds-nav-home" homeHash "Home" None (current = Home)
            for p in Pillars.allPillars do
              navItem
                ("ds-nav-" + Pillars.pillarSlug p)
                (pillarHash p)
                (Pillars.pillarNavLabel p)
                (Some(Pillars.pillarTitle p))
                (activePillar = Some p)
            navItem "ds-nav-evaluation" evaluationHash "Evaluation" None (current = EvaluationPage) ] }
  |> Node.withAccessibility (
    Some
      { Defaults.Accessibility.empty with
          Label = Some(Binding.Static(Some "Showcase sections")) }
  )
  |> Node.withSurface SurfaceRole.Chrome

// ─── landing (thesis + pillar map) ──────────────────────────────────────────

let private headingNode (id: string) (level: int) (text: string) : Node<'Msg> =
  Fuaran.heading
    id
    { Defaults.heading with
        Level = level
        Text = TextSource.Literal text }

let private headerTree () : Node<'Msg> =
  Fuaran.box
    "ds-header"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Children =
          [ Fuaran.markdown
              "ds-header-intro"
              "**Fuaran** is a language for generative UI – an interface is *data*, a typed tree with one canonical wire format rather than framework code. The same artefact renders across **nine host languages** (F#, C#, Visual Basic, TypeScript, Python, Go, Kotlin, Rust, and Swift), so what you see below is portable by construction."
            headingNode "ds-header-title" 1 "See what UI-as-data can do."
            |> Node.withVoice FontVoice.Display
            Fuaran.markdown
              "ds-header-thesis"
              "An app that is **data** can be scrubbed, branched, notarised, teleported, queried, re-projected, audited, and asserted against – because it is not code, it is a **value**. These are not so many features; they are a single design decision paying out again and again. Each page stages exactly a single consequence, end to end."
            Fuaran.callout
              "ds-header-exhibit"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "Exhibit zero – this site is a Fuaran app")
                  Body =
                    TextSource.Literal
                      "Every pixel here – this nav, these cards, this very callout, and each demo – is one app authored in F# and drawn by the exact Fuaran.UI.Renderer the demos showcase. There is no framework underneath. The site is not about UI-as-data; it is UI-as-data." }
            |> Node.withTone ToneVariant.Brand ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private pillarCardNode (p: Pillars.Pillar) : Node<'Msg> =
  let slug = Pillars.pillarSlug p
  let count = Registry.pageCountInPillar p

  let countLabel =
    if count = 1 then
      "1 exhibit"
    else
      sprintf "%d exhibits" count

  Fuaran.box
    ("ds-pc-" + slug)
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal(Pillars.pillarTitle p))
        Children =
          [ Fuaran.badge ("ds-pc-count-" + slug) { Label = TextSource.Literal countLabel }
            |> Node.withAppearance Appearance.Subtle
            Fuaran.markdown ("ds-pcb-" + slug) (Pillars.pillarBlurb p)
            Fuaran.link ("ds-pc-link-" + slug) (pillarHash p) ("Explore " + Pillars.pillarNavLabel p + " →") ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private featuredCardNode (d: Registry.Page) : Node<'Msg> =
  Fuaran.box
    ("ds-fc-" + d.Id)
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal d.Title)
        Children =
          [ Fuaran.badge ("ds-fc-pillar-" + d.Id) { Label = TextSource.Literal(Pillars.pillarNavLabel d.Pillar) }
            |> Node.withAppearance Appearance.Subtle
            Fuaran.markdown ("ds-fcw-" + d.Id) d.Wow
            Fuaran.link ("ds-fc-link-" + d.Id) (demoHash d) ("Open " + d.Title + " →") ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private featuredTourSection () : Node<'Msg> =
  Fuaran.box
    "ds-featured-section"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Children =
          [ headingNode "ds-featured-heading" 2 "Start here – one exhibit from each pillar"
            Fuaran.box
              "ds-featured-grid"
              { Defaults.box<'Msg> with
                  Layout = BoxLayout.Grid(3, Some "repeat(3, minmax(0, 1fr))", Some 16)
                  Role = BoxRole.Group
                  Children = [ for d in Registry.featuredPages -> featuredCardNode d ] } ] }

let private evaluationTileNode () : Node<'Msg> =
  Fuaran.box
    "ds-eval-tile"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Evaluation results")
        Children =
          [ Fuaran.badge "ds-eval-badge" { Label = TextSource.Literal "Live" }
            |> Node.withTone ToneVariant.Success
            Fuaran.markdown
              "ds-eval-blurb"
              "How reliably an AI turns a natural-language prompt into correct, conformant UI – read **live** from the published evaluation feed, with a link to the public source. Nothing hand-typed."
            Fuaran.link "ds-eval-link" evaluationHash "Open Evaluation results →" ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline
  |> Node.withTone ToneVariant.Brand

let private playgroundDoorNode () : Node<'Msg> =
  Fuaran.box
    "ds-door-card"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Try it yourself – the playground")
        Children =
          [ Fuaran.badge "ds-door-kicker" { Label = TextSource.Literal "The hands-on door →" }
            |> Node.withAppearance Appearance.Subtle
            Fuaran.markdown
              "ds-door-blurb"
              "Leave the zero-egress showcase for the hands-on half: **bring your own key** and prompt a model to emit live Fuaran UI. Your key is held in memory only and sent solely to your chosen provider – the one place on the site that talks to the outside world."
            Fuaran.link "ds-door-link" playgroundOrigin "Open the playground →" ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private docsDoorNode () : Node<'Msg> =
  Fuaran.box
    "ds-docs-door-card"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Read the docs – fuaran-ui.io")
        Children =
          [ Fuaran.badge "ds-docs-kicker" { Label = TextSource.Literal "The reference door →" }
            |> Node.withAppearance Appearance.Subtle
            Fuaran.markdown
              "ds-docs-door-blurb"
              "The language guide, the wire-format specification and conformance corpus, the live component reference, and get-started tracks for all nine host languages."
            Fuaran.linkSpec
              "ds-docs-link"
              { Defaults.link with
                  Href = Binding.Static(Some "https://fuaran-ui.io")
                  Label = TextSource.Literal "Read the docs →"
                  Target = Some "_blank"
                  Rel = Some "noreferrer" } ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

/// Pure-Fuaran showcase landing page tree.
let landingTree () : Node<'Msg> =
  Fuaran.box
    "ds-landing"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Group
        Children =
          [ headerTree ()
            Fuaran.box
              "ds-pillar-grid"
              { Defaults.box<'Msg> with
                  Layout = BoxLayout.Grid(3, Some "repeat(3, minmax(0, 1fr))", Some 16)
                  Role = BoxRole.Group
                  Children = [ for p in Pillars.allPillars -> pillarCardNode p ] }
            featuredTourSection ()
            evaluationTileNode ()
            playgroundDoorNode ()
            docsDoorNode () ] }

// ─── pillar page (its index, single card per exhibit, no double wrappers) ────

let private demoCardNode (d: Registry.Page) : Node<'Msg> =
  Fuaran.box
    ("ds-dt-" + d.Id)
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal d.Title)
        Children =
          [ Fuaran.markdown ("ds-dtw-" + d.Id) d.Wow
            Fuaran.link ("ds-dt-link-" + d.Id) (demoHash d) ("Open " + d.Title + " →") ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

/// Pure-Fuaran pillar index tree derived directly from `Registry`.
let pillarPageTree (p: Pillars.Pillar) : Node<'Msg> =
  let groups = Registry.groupedPagesInPillar p
  let count = Registry.pageCountInPillar p

  let renderGroup (idx: int) (groupTitle: string option, items: Registry.Page list) : Node<'Msg> =
    let grid =
      Fuaran.box
        (sprintf "ds-demo-grid-%s-%d" (Pillars.pillarSlug p) idx)
        { Defaults.box<'Msg> with
            Layout = BoxLayout.Grid(3, Some "repeat(auto-fit, minmax(260px, 1fr))", Some 16)
            Role = BoxRole.Group
            Children = [ for d in items -> demoCardNode d ] }
      |> Node.withExtraAttribute "data-ds-demo-grid" "true"

    match groupTitle with
    | Some title ->
      Fuaran.box
        (sprintf "ds-pillar-group-%s-%d" (Pillars.pillarSlug p) idx)
        { Defaults.box<'Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
            Role = BoxRole.Section
            Heading = Some(TextSource.Literal title)
            Children = [ grid ] }
    | None -> grid

  Fuaran.box
    "ds-pillar-page"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Group
        Children =
          [ Fuaran.box
              "ds-pillar-header"
              { Defaults.box<'Msg> with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ headingNode "ds-pp-title" 1 (Pillars.pillarTitle p)
                      |> Node.withVoice FontVoice.Display
                      Fuaran.badge "ds-pillar-page-count" { Label = TextSource.Literal(sprintf "%d exhibits" count) }
                      |> Node.withAppearance Appearance.Subtle ] }
            Fuaran.markdown "ds-pp-blurb" (Pillars.pillarBlurb p)
            yield! (groups |> List.mapi renderGroup) ] }

let notFoundTree (raw: string) : Node<'Msg> =
  Fuaran.box
    "ds-notfound"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Children =
          [ headingNode "ds-nf-title" 1 "Nothing here"
            Fuaran.markdown
              "ds-nf-body"
              (sprintf "No page matches `%s`. Head back to the [home page](%s)." raw homeHash) ] }

// ─── lazy route helpers & bridge metadata ───────────────────────────────────

/// Status of an unconverted ReactElement page fetched dynamically by chunk key.
[<RequireQualifiedAccess>]
type LegacyLoad =
  | Loading
  | Ready
  | Failed of string

/// The key a route's page is loaded under — None for shell-owned routes.
let pageKey (route: Route) : string option =
  match route with
  | DemoPage id -> Some id
  | EvaluationPage -> Some "evaluation"
  | ContactPage -> Some "contact"
  | Home
  | PillarPage _
  | NotFound _ -> None

/// Whether `key` resolves to a pure-Fuaran MVU child or a legacy ReactElement.
let targetOfKey (key: string) : Registry.PageTarget option =
  match key with
  | "evaluation" -> Some(Registry.PageTarget.Legacy Registry.loadEvaluation)
  | "contact" -> Some(Registry.PageTarget.Legacy Registry.loadContact)
  | id -> Registry.pageById id |> Option.map _.Target

/// Dynamic chunk loader for legacy ReactElement routes bridged in Phases 3183-3186.
let legacyLoader (key: string) : (unit -> JS.Promise<ReactElement>) option =
  match targetOfKey key with
  | Some(Registry.PageTarget.Legacy load) -> Some load
  | _ -> None

let loadingTree (id: string) : Node<'Msg> =
  Fuaran.box
    id
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Group
        Children =
          [ Fuaran.skeleton (id + "-skeleton") 4
            Fuaran.markdown (id + "-text") "Loading the page…" ] }
  |> Node.withExtraAttribute "aria-busy" "true"

let failedTree (reason: string) : Node<'Msg> =
  Fuaran.callout
    "ds-page-failed"
    { Defaults.callout with
        Heading = Some(TextSource.Literal "This page did not load")
        Body = TextSource.Literal("The page's code could not be fetched (" + reason + "). Reload to try again.") }
  |> Node.withTone ToneVariant.Critical

/// Temporary custom-node placeholder placing an already-loaded legacy ReactElement
/// inside the pure-Fuaran `<main>` landmark.
let legacyHostNode (key: string) : Node<'Msg> =
  Fuaran.custom ("ds-legacy-host-" + key) "showcase" "legacy-page" (Map [ "key", JStr key ]) None []

// ─── shared footer (`BoxRole.Footer`, id `ds-footer`) ───────────────────────

let footerTree () : Node<'Msg> =
  Fuaran.box
    "ds-footer"
    { Defaults.box<'Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Footer
        Children =
          [ Fuaran.box
              "ds-footer-links"
              { Defaults.box<'Msg> with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.linkSpec
                        "ds-footer-docs"
                        { Defaults.link with
                            Href = Binding.Static(Some "https://fuaran-ui.io")
                            Label = TextSource.Literal "Docs"
                            Target = Some "_blank"
                            Rel = Some "noreferrer" }
                      Fuaran.link "ds-footer-contact" contactHash "Contact"
                      Fuaran.linkSpec
                        "ds-footer-playground"
                        { Defaults.link with
                            Href = Binding.Static(Some playgroundOrigin)
                            Label = TextSource.Literal "Build your own → the playground"
                            Target = Some "_blank"
                            Rel = Some "noreferrer" } ] }
            Fuaran.markdown
              "ds-footer-credit"
              "Exhibit zero – the whole site is a Fuaran app: F#/Fable, drawn by the same Fuaran.UI.Renderer as every demo. No framework underneath."
            |> Node.withRole StyleRole.Caption ] }
  |> Node.withSurface SurfaceRole.Chrome
