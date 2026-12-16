module Fuaran.Showcase.Exhibit

// ============================================================================
//  The shared shell every showcase page is drawn in.
//
//  Provides pure Fuaran.UI Node<'msg> builders (`frameTree`, `shellTree`,
//  `panelTree`, `wireDrawerTree`, `ledeTree`, `honestyTree`, `claimsTree`,
//  `pointsTree`) using BoxRole.Section / BoxRole.Group (never BoxRole.Main,
//  which the outer shell owns once per route).
// ============================================================================

open System
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer

/// A permissive dispatch runtime for rendering an in-repo authored tree outside
/// the shell (the undo grid's test probe drives the renderer's own commit
/// through it).
let runtime: Runtime.IFuaranRuntime =
#if FABLE_COMPILER
  BrowserRuntime.BrowserRuntime(None, true) :> Runtime.IFuaranRuntime
#else
  BrowserRuntime.createPermissive ()
#endif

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

/// Name which part of a page a node is (`data-px`). `app.css` keeps the site's
/// own type, rules and spacing on these names: the renderer's defaults for a
/// section, a caption or a badge are a different design from this site's. The
/// frame's parts have plain names (`title`, `panel`); a page's own parts carry
/// its prefix (`bz-stall`), so one rule never reaches another page. Names add
/// up, space-separated, so a rule matches one with `[data-px~='name']`.
let part (name: string) (node: Node<'msg>) : Node<'msg> =
  let names =
    match node.ExtraAttributes |> Option.bind (Map.tryFind "data-px") with
    | Some current -> current + " " + name
    | None -> name

  node |> Node.withExtraAttribute "data-px" names

/// Collapsible canonical wire JSON drawer built purely from `Fuaran.disclosure`
/// and `Fuaran.codeBlock`.
let wireDrawerTree (id: string) (label: string) (json: string) : Node<'msg> =
  Fuaran.disclosure
    id
    { Defaults.disclosure<'msg> with
        Heading = TextSource.Literal label
        Children = [ Fuaran.codeBlock (id + "-code") "json" json ] }
  |> part "wire"

/// Pure `Fuaran.list` node for plain bulleted notes.
let pointsTree (id: string) (items: string list) : Node<'msg> = Fuaran.list id items |> part "points"

/// Introductory lede paragraph styled with `StyleRole.Lede`.
let ledeTree (id: string) (text: string) : Node<'msg> =
  Fuaran.markdown id text |> Node.withRole StyleRole.Lede |> part "lede"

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
            |> part "claim-tag"
            Fuaran.markdown (sprintf "%s-text-%d" prefix idx) body ] }
  |> part "claim"

/// Pure `Fuaran.UI` honesty panel over typed `Claim` entries.
let claimsTree (id: string) (claims: Claim list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "How honest is this?")
        Children = claims |> List.mapi (claimRow id) }
  |> part "honesty"

/// Pure `Fuaran.UI` honesty panel over a custom heading and plain-text notes.
let honestyTree (id: string) (heading: string) (notes: string list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.list (id + "-notes") notes ] }
  |> part "honesty"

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
  |> part "honesty"

/// Pure `Fuaran.UI` titled panel (`BoxRole.Section`, `SurfaceRole.Region`,
/// `Appearance.Outline`) — the unit every showcase exhibit builds its body from.
let panelTree (id: string) (title: string) (note: string) (children: Node<'msg> list) : Node<'msg> =
  let allChildren =
    if String.IsNullOrWhiteSpace note then
      children
    else
      (Fuaran.markdown (id + "-note") note |> part "note") :: children

  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal title)
        Children = allChildren }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline
  |> part "panel"

/// A titled part of a page that draws no frame: a heading over its children.
/// A panel is a raised card; a section only groups.
let sectionTree (id: string) (title: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal title)
        Children = children }
  |> part "section"

/// `sectionTree` with a quiet note under its heading, as `panelTree` has.
let sectionNoteTree (id: string) (title: string) (note: string) (children: Node<'msg> list) : Node<'msg> =
  sectionTree id title ((Fuaran.markdown (id + "-note") note |> part "note") :: children)

let private tiles (repeat: string) (id: string) (minRem: float) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout =
          BoxLayout.Grid(1, Some(sprintf "repeat(%s, minmax(min(100%%, %srem), 1fr))" repeat (string minRem)), Some 12)
        Role = BoxRole.Group
        Children = children }
  |> part "tiles"

/// Equal tiles in a row: as many `minRem`-wide columns as fit, each stretched to
/// share the width. A short last row keeps the columns of the rows above it.
let tilesTree (id: string) (minRem: float) (children: Node<'msg> list) : Node<'msg> =
  tiles "auto-fill" id minRem children

/// Equal tiles in a row, as `tilesTree`, except that fewer tiles than columns
/// stretch to fill the row.
let fitTilesTree (id: string) (minRem: float) (children: Node<'msg> list) : Node<'msg> =
  tiles "auto-fit" id minRem children

/// A paragraph of a panel's running text: quiet, and narrow enough to read.
let proseTree (id: string) (text: string) : Node<'msg> = Fuaran.markdown id text |> part "prose"

/// How many rows of each table a derivation disclosure shows: Show Your
/// Working's stepped view, and the renderer's own disclosure the shell switches
/// on over that page (`Registry.pageDerivationTrace`).
let derivationRowLimit: int = 12

/// A self-contained HTML document a page projects (an email digest), drawn as
/// its recipient sees it in the renderer's inline-document `Embed`: a sealed
/// frame (`sandbox=""`, no scripts, an opaque origin) whose document the
/// renderer has stripped of scripts, frames, forms and event attributes. The
/// frame's height is set on its node id in `app.css` (`<id>-frame`), so the
/// document reads without a scroll inside a scroll.
let inlineDocumentTree (id: string) (title: string) (html: string) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.markdown (id + "-note") title |> part "note"
            Fuaran.embedHtml (id + "-frame") html title ] }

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
            |> part "title"
            ledeNode
            Fuaran.box
              ("px-body-" + slug)
              { Defaults.box<'msg> with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
                  Role = BoxRole.Group
                  Children = body }
            |> part "body"
            honestyNode ] }
  |> part "page"

/// Pure `Fuaran.UI` exhibit frame with a literal lede and typed `Claim`s.
let shellTree
  (slug: string)
  (title: string)
  (ledeText: string)
  (body: Node<'msg> list)
  (claims: Claim list)
  : Node<'msg> =
  frameTree slug title (ledeTree ("px-lede-" + slug) ledeText) body (claimsTree ("px-honesty-" + slug) claims)
