module Fuaran.Showcase.Exhibit

// ============================================================================
//  The shared shell every showcase page is drawn in.
//
//  Provides pure Fuaran.UI Node<'msg> builders (`frameTree`, `shellTree`,
//  `panelTree`, `wireDrawerTree`, `ledeTree`, `honestyTree`, `claimsTree`,
//  `pointsTree`) using BoxRole.Section / BoxRole.Group (never BoxRole.Main,
//  which the outer shell owns once per route), plus temporary Feliz-free
//  ReactElement compatibility wrappers for showcase exhibits still awaiting
//  individual conversion to Fuaran.MVU.
// ============================================================================

open System
open System.Collections.Generic
open Fable.React
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

[<Literal>]
let private LegacyModuleId = "exhibit"

[<Literal>]
let private LegacyComponentId = "legacy"

let private legacyElements = Dictionary<string, ReactElement>()

let private keyHash (s: string) : string =
  sprintf "%08x" (uint32 (s.GetHashCode()))

let private legacySlot (slotKey: string) (el: ReactElement) : Node<'msg> =
  legacyElements[slotKey] <- el
  Fuaran.custom slotKey LegacyModuleId LegacyComponentId (Map [ "key", JStr slotKey ]) None []

/// Register the temporary legacy-ReactElement Custom bridge on a BrowserRuntime
/// so compatibility wrappers (`panel`, `frame`, `honesty`, `ledeWith`) render
/// inside pure Fuaran trees without Feliz in this module.
let registerLegacyBridgeOn (br: BrowserRuntime.BrowserRuntime) : unit =
#if FABLE_COMPILER
  br.RegisterCustomRenderer(
    LegacyModuleId,
    LegacyComponentId,
    fun props ->
      match Map.tryFind "key" props with
      | Some(JStr k) ->
        match legacyElements.TryGetValue k with
        | true, el -> unbox<RenderedElement> el
        | _ -> unbox<RenderedElement> null
      | _ -> unbox<RenderedElement> null
  )
#else
  ignore br
#endif

/// The dispatch runtime the exhibit compatibility wrappers render under.
/// Permissive because showcase exhibit trees are authored in-repo; also
/// carries the legacy-ReactElement Custom bridge for unconverted pages.
let runtime: Runtime.IFuaranRuntime =
#if FABLE_COMPILER
  let br = BrowserRuntime.BrowserRuntime(None, true)
  registerLegacyBridgeOn br
  br :> Runtime.IFuaranRuntime
#else
  BrowserRuntime.createPermissive ()
#endif

/// Render a tree that binds no state — the ordinary leg.
let renderStatic (n: Node<'msg>) : ReactElement =
  Render.render
    { Render.RenderContext.create BindingResolver.empty ignore n with
        Runtime = runtime }
    n
  |> unbox<ReactElement>

/// Render a tree against the live `StateStore`, under a caller-supplied egress
/// policy.
let renderLiveWith (egress: Sanitize.EgressPolicy) (node: Node<obj>) : ReactElement =
  Render.render
    { Render.RenderContext.create
        { BindingResolver.empty with
            State = StateStore.snapshot () }
        ignore
        node with
        Runtime = runtime
        Policy =
          { RenderPolicy.defaults with
              Egress = egress } }
    node
  |> unbox<ReactElement>

/// The common case: a hand-authored tree whose destinations are this origin's
/// own assets.
let renderLive (node: Node<obj>) : ReactElement =
  renderLiveWith Sanitize.denyNonLocalEgress node

// ─── Page-declared egress ────────────────────────────────────────────────────
//
// A pure child is drawn inside its host's `Mount`, and the renderer's guest
// INHERITS the host's render policy: it cannot widen the egress it renders
// under. A page that needs a destination the shell does not declare therefore
// names it here, the registry attaches the declaration to the page
// (`Registry.pageEgress`), and the shell lays it over its own policy only while
// that page is the route. The page reads the same declaration for anything it
// prints about the gate, so what it says and what the frames do cannot drift.

[<Fable.Core.Emit("window.location.hostname")>]
let private pageHostname: string = Fable.Core.Util.jsNative

/// This origin's own host declared for the `Embed` class, over `egress`.
let sameHostEmbed (egress: Sanitize.EgressPolicy) : Sanitize.EgressPolicy =
  egress
  |> Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost pageHostname) [ Sanitize.EgressClass.Embed ]

/// One claim in a page's honesty section. `Verified` is a claim this page can
/// demonstrate on screen; `Limit` is something the page does NOT do, said
/// plainly.
[<RequireQualifiedAccess>]
type Claim =
  | Verified of string
  | Limit of string

// ─── pure Fuaran.UI tree builders (never BoxRole.Main) ──────────────────────

/// Collapsible canonical wire JSON drawer built purely from `Fuaran.disclosure`
/// and `Fuaran.codeBlock`.
let wireDrawerTree (id: string) (label: string) (json: string) : Node<'msg> =
  Fuaran.disclosure
    id
    { Defaults.disclosure<'msg> with
        Heading = TextSource.Literal label
        Children = [ Fuaran.codeBlock (id + "-code") "json" json ] }

/// Pure `Fuaran.list` node for plain bulleted notes.
let pointsTree (id: string) (items: string list) : Node<'msg> = Fuaran.list id items

/// Introductory lede paragraph styled with `StyleRole.Lede`.
let ledeTree (id: string) (text: string) : Node<'msg> =
  Fuaran.markdown id text |> Node.withRole StyleRole.Lede

let private claimRow (prefix: string) (idx: int) (c: Claim) : Node<'msg> =
  let tagText, tone, body =
    match c with
    | Claim.Verified text -> "shown", ToneVariant.Success, text
    | Claim.Limit text -> "not shown", ToneVariant.Critical, text

  Fuaran.box
    (sprintf "%s-claim-%d" prefix idx)
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, false, Some 10)
        Role = BoxRole.Group
        Children =
          [ Fuaran.badge (sprintf "%s-tag-%d" prefix idx) { Label = TextSource.Literal tagText }
            |> Node.withTone tone
            Fuaran.markdown (sprintf "%s-text-%d" prefix idx) body ] }

/// Pure `Fuaran.UI` honesty panel over typed `Claim` entries.
let claimsTree (id: string) (claims: Claim list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "How honest is this?")
        Children = claims |> List.mapi (claimRow id) }
  |> Node.withSurface SurfaceRole.Sunken
  |> Node.withAppearance Appearance.Subtle

/// Pure `Fuaran.UI` honesty panel over a custom heading and plain-text notes.
let honestyTree (id: string) (heading: string) (notes: string list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.list (id + "-notes") notes ] }
  |> Node.withSurface SurfaceRole.Sunken
  |> Node.withAppearance Appearance.Subtle

/// Pure `Fuaran.UI` honesty panel whose notes are markdown (so a note may carry
/// an in-site link), rendered as one bulleted markdown list.
let honestyMarkdownTree (id: string) (heading: string) (notes: string list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.markdown (id + "-notes") (notes |> List.map (fun n -> "- " + n) |> String.concat "\n") ] }
  |> Node.withSurface SurfaceRole.Sunken
  |> Node.withAppearance Appearance.Subtle

/// Pure `Fuaran.UI` titled panel (`BoxRole.Section`, `SurfaceRole.Region`,
/// `Appearance.Outline`) — the unit every showcase exhibit builds its body from.
let panelTree (id: string) (title: string) (note: string) (children: Node<'msg> list) : Node<'msg> =
  let allChildren =
    if String.IsNullOrWhiteSpace note then
      children
    else
      (Fuaran.markdown (id + "-note") note |> Node.withRole StyleRole.Caption)
      :: children

  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal title)
        Children = allChildren }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

/// A self-contained HTML document a page projects (an email digest), shown as
/// the bytes its recipient receives. The renderer's inline-document `Embed`
/// would isolate and draw it, but under this site's Trusted Types policy the
/// renderer's plain-string `srcdoc` is refused and the whole page unmounts, so
/// the document is shown as source until the renderer mints it through its
/// policy. Its one place, so both pages move back to the `Embed` together.
let inlineDocumentTree (id: string) (title: string) (html: string) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.markdown (id + "-note") title |> Node.withRole StyleRole.Caption
            Fuaran.codeBlock (id + "-source") "html" (html.Replace("><", ">\n<")) ] }

/// Pure `Fuaran.UI` exhibit frame (`BoxRole.Section`, never `BoxRole.Main`).
let frameTree
  (slug: string)
  (title: string)
  (ledeNode: Node<'msg>)
  (body: Node<'msg> list)
  (honestyNode: Node<'msg>)
  : Node<'msg> =
  Fuaran.box
    ("px-page-" + slug)
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Section
        Children =
          [ Fuaran.heading
              ("px-title-" + slug)
              { Defaults.heading with
                  Level = 1
                  Text = TextSource.Literal title }
            |> Node.withVoice FontVoice.Display
            ledeNode
            Fuaran.box
              ("px-body-" + slug)
              { Defaults.box<'msg> with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
                  Role = BoxRole.Group
                  Children = body }
            honestyNode ] }

/// Pure `Fuaran.UI` exhibit frame with a literal lede and typed `Claim`s.
let shellTree
  (slug: string)
  (title: string)
  (ledeText: string)
  (body: Node<'msg> list)
  (claims: Claim list)
  : Node<'msg> =
  frameTree slug title (ledeTree ("px-lede-" + slug) ledeText) body (claimsTree ("px-honesty-" + slug) claims)

// ─── Temporary Feliz-free compatibility wrappers for unconverted pages ────────

/// Rendered wire drawer compatibility wrapper.
let wireDrawer (label: string) (json: string) : ReactElement =
  wireDrawerTree ("px-wire-" + keyHash label) label json |> renderStatic

/// Rendered panel compatibility wrapper.
let panel (title: string) (note: string) (children: ReactElement list) : ReactElement =
  let prefix = "p:" + keyHash title

  let childNodes =
    children |> List.mapi (fun i el -> legacySlot (sprintf "%s:%d" prefix i) el)

  panelTree ("px-panel-" + keyHash title) title note childNodes |> renderStatic

/// Rendered inline-children lede compatibility wrapper.
let ledeWith (children: ReactElement list) : ReactElement =
  let childNodes =
    children |> List.mapi (fun i el -> legacySlot (sprintf "lw:%d" i) el)

  Fuaran.box
    "px-lede-with"
    { Defaults.box<unit> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 4)
        Role = BoxRole.Group
        Children = childNodes }
  |> Node.withRole StyleRole.Lede
  |> renderStatic

/// Rendered plain-text lede compatibility wrapper.
let lede (text: string) : ReactElement =
  ledeTree ("px-lede-" + keyHash text) text |> renderStatic

/// Rendered honesty section compatibility wrapper for prose notes.
let honesty (heading: string) (notes: ReactElement list) : ReactElement =
  let prefix = "h:" + keyHash heading

  let noteNodes =
    notes |> List.mapi (fun i el -> legacySlot (sprintf "%s:%d" prefix i) el)

  Fuaran.box
    ("px-honesty-" + keyHash heading)
    { Defaults.box<unit> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = noteNodes }
  |> Node.withSurface SurfaceRole.Sunken
  |> Node.withAppearance Appearance.Subtle
  |> renderStatic

/// Rendered frame compatibility wrapper.
let frame
  (slug: string)
  (title: string)
  (ledeEl: ReactElement)
  (body: ReactElement list)
  (honestyEl: ReactElement)
  : ReactElement =
  let ledeNode = legacySlot (sprintf "f:%s:lede" slug) ledeEl

  let bodyNodes =
    body |> List.mapi (fun i el -> legacySlot (sprintf "f:%s:b:%d" slug i) el)

  let honestyNode = legacySlot (sprintf "f:%s:honesty" slug) honestyEl
  frameTree slug title ledeNode bodyNodes honestyNode |> renderStatic

/// Rendered shell compatibility wrapper with typed `Claim`s.
let shell
  (slug: string)
  (title: string)
  (ledeText: string)
  (body: ReactElement list)
  (claims: Claim list)
  : ReactElement =
  let bodyNodes =
    body |> List.mapi (fun i el -> legacySlot (sprintf "s:%s:b:%d" slug i) el)

  frameTree slug title (ledeTree ("px-lede-" + slug) ledeText) bodyNodes (claimsTree ("px-honesty-" + slug) claims)
  |> renderStatic
