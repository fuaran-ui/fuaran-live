module Fuaran.Showcase.Embedded

// ============================================================================
//  Embedded — a third-party document, locked by default (Phase 1111).
//  Pillar: "the machine can see the UI".
//
//  `Embed` frames a document that is not yours and that will not cooperate with
//  you. It is a separate kind from `Mount` on exactly that point: `Mount`
//  composes a COOPERATING guest — a scope id, a declared message channel, a
//  capability request list, a host-side loader that produced the guest tree —
//  and a third-party page has none of those and could not acquire them.
//  Widening `Mount` to admit an uncooperative third party would weaken every
//  guarantee `Mount` makes.
//
//  TWO GATES, and the page shows both because they are genuinely different
//  questions:
//
//   1. The SCHEME FLOOR. `Embed`'s source does not ride the ordinary accept
//      set: the embed egress class admits `https` and NOTHING else — no other
//      scheme, and no schemeless reference either, because a relative reference
//      names a same-origin document, which is precisely the shape where
//      allowing scripts together with same-origin lets the framed document
//      reach its own sandbox attribute and take it off.
//   2. The DESTINATION POLICY. Having survived the floor, the host still asks
//      whether it declared this origin for this class. A refused source drops
//      the `src` attribute entirely and records the refusal in the markup: an
//      `<iframe>` with no source is a well-defined empty frame that fetches
//      nothing, where a refusal URL in the src would be a frame rendering a
//      page the author never named.
//
//  `permissions` is the closed relaxation list, omitted at EMPTY — and empty is
//  TOTAL DENIAL, so the wire-cheapest document is also the safest one. The
//  default a careless author gets is the locked one.
//
//  WHO DECLARES THE HOST. This page is a pure child of the gallery shell, and
//  a child renders under its host's policy, which it cannot widen. So the
//  declaration of this origin for the embed class is the page's own
//  (`Exhibit.sameHostEmbed`), attached to it in the registry and laid over the
//  shell's policy only while this page is the route. The verdict table reads the
//  same declaration, so the table and the frames cannot disagree.
//
//  WHY THE GUEST IS SAME-ORIGIN. The showcase's Content-Security-Policy is
//  `default-src 'self'` with no frame-src relaxation, so a genuine third-party
//  frame is refused by the browser before the sandbox is ever consulted. The
//  posture is not weakened for a demo. Framing this origin's own static
//  `guest.html` costs nothing the exhibit needs: the guest is uncooperative by
//  construction (plain HTML, its own inline script, its own form, imported by
//  nothing here) and it REPORTS ON ITSELF, so the sandbox is visible biting
//  rather than asserted in a caption.
// ============================================================================

open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU
open Fuaran.MVU
open Fuaran.UI.OpStream.Abstractions

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

[<Emit("window.location.origin")>]
let private pageOrigin: string = jsNative

[<Emit("window.location.hostname")>]
let private pageHost: string = jsNative

/// The guest's absolute URL at THIS origin. Absolute because the embed class
/// refuses a schemeless reference by design; derived at runtime because the
/// origin is only known where the page is served.
let private guestUrl: string = pageOrigin + "/embedded/guest.html"

/// The policy this page's gate is judged under: this origin declared for the
/// embed class and nothing else. Not `permissiveEgress` — a page whose subject is
/// the gate should not be rendered with the gate switched off. The shell lays
/// the same declaration over its own policy while this page is the route.
let private policy: Sanitize.EgressPolicy =
  Exhibit.sameHostEmbed Sanitize.denyNonLocalEgress

// ─── the three frames ────────────────────────────────────────────────────────

let private frame (id: string) (permissions: EmbedPermission list) : Node<unit> =
  Fuaran.embedSpec
    id
    { Defaults.embed with
        Src = Some(Binding.Static(Some guestUrl))
        Title = TextSource.Literal "A guest document reporting on its own sandbox"
        AspectRatio = ImageAspect.SixteenNine
        Permissions = permissions }

let private locked: Node<unit> = frame "embed-locked" []

let private scripted: Node<unit> =
  frame "embed-scripted" [ EmbedPermission.AllowScripts ]

let private scriptedForms: Node<unit> =
  frame "embed-forms" [ EmbedPermission.AllowScripts; EmbedPermission.AllowForms ]

// ─── the source gate, run live by the shipped sanitiser ──────────────────────
//
// Not a table of what the floor WOULD do — the actual shipped function, called
// in this page over each candidate, with whatever it returns printed. The FIRST
// row is the source the three frames above use, so the table and the frames cannot
// disagree — which also means that on a plain-http origin the first row refuses
// and the frames are empty, together.
//
// The SECOND row exists so the ALLOW path is visible wherever this page is
// served. It is the same document at the same host over https: the scheme floor
// accepts it and the policy declares that host for the embed class, so it
// resolves to `framed:` even while the page itself is being served over http and
// the frames above are empty. Without it a reader on localhost would see five
// refusals and no evidence that anything is ever admitted.

let private candidates: (string * string) list =
  [ guestUrl, "the source the three frames above actually use — this origin's own guest"
    "https://" + pageHost + "/embedded/guest.html", "the same document at the same host, over https"
    "http://" + pageHost + "/embedded/guest.html", "the same document over plain http"
    "./embedded/guest.html", "a schemeless, same-origin reference"
    "https://example.invalid/widget.html", "https, but an origin this page never declared"
    "javascript:alert(1)", "a script URL" ]

[<Literal>]
let private Framed = "framed"

[<Literal>]
let private Dropped = "src dropped"

let private verdictRow (url: string, why: string) : TextSource list =
  let emitted, markers = Sanitize.sanitizeEmbedSrcForEgress policy url

  let verdict, detail =
    match emitted with
    | Some safe -> Framed, safe
    | None ->
      match markers with
      | (_, value) :: _ -> Dropped, value
      | [] -> Dropped, ""

  [ url; why; verdict; detail ] |> List.map TextSource.Literal

// ─── the panels ──────────────────────────────────────────────────────────────

let private frameCard (id: string) (heading: string) (note: string) (node: Node<unit>) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.text (id + "-note") note |> Node.withRole StyleRole.Caption; node ] }

let private framesPanel: Node<unit> =
  Exhibit.panelTree
    "eb-frames-panel"
    "One guest, three permission sets"
    "Every frame below carries the same source and the same title. The only thing that differs is the permissions list — a closed vocabulary of four relaxations, omitted from the wire when empty."
    [ Fuaran.box
        "eb-frames"
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 16)
            Role = BoxRole.Group
            Children =
              [ frameCard
                  "eb-card-locked"
                  "permissions: [] — total denial"
                  "The default a careless author gets. No script runs, so the guest's static fallback text is what you see, and its form cannot submit."
                  locked
                frameCard
                  "eb-card-scripted"
                  "permissions: [AllowScripts]"
                  "Script runs — the guest overwrites its own fallback. Its origin reads back opaque: it has been given an origin of its own that matches nothing, so it shares no storage, no cookies and no same-origin access with this page."
                  scripted
                frameCard
                  "eb-card-forms"
                  "permissions: [AllowScripts, AllowForms]"
                  "Now the submit navigates the frame. Two relaxations, each named, each one thing — that is the whole of what widening a sandbox looks like here."
                  scriptedForms ] } ]

let private verdictTones: Map<string, ToneVariant> =
  Map.ofList [ Framed, ToneVariant.Success; Dropped, ToneVariant.Critical ]

let private gatePanel: Node<unit> =
  Exhibit.panelTree
    "eb-gate-panel"
    "What the source gate does, run live"
    "Each row below is this page calling the SHIPPED sanitiser on that URL, under the policy this page renders with, and printing what came back. The first row is the source the three frames above use, so the table and the frames cannot disagree — including when they are all empty. The second row is the same document over https, so the admitted case is visible wherever this page is served."
    [ Fuaran.tableWithColumns
        "eb-table"
        [ TableColumn.text "Candidate source"
          TableColumn.text "What it is"
          TableColumn.tonedPill "Verdict" verdictTones ToneVariant.Default
          TableColumn.text "Emitted source, or the refusal recorded" ]
        { Defaults.table<unit> with
            Headers =
              [ "Candidate source"
                "What it is"
                "Verdict"
                "Emitted source, or the refusal recorded" ]
              |> List.map TextSource.Literal
            Rows = candidates |> List.map verdictRow } ]

let private wirePanel: Node<unit> =
  Exhibit.panelTree
    "eb-wire-panel"
    "The wire"
    "Note what is NOT in the locked frame's bytes: there is no permissions key at all. Empty is total denial, so the shortest document is the locked one."
    [ Exhibit.wireDrawerTree "eb-wire-locked" "Show the locked frame's wire" (CJson.encodeNode locked)
      Exhibit.wireDrawerTree "eb-wire-forms" "Show the two-relaxation frame's wire" (CJson.encodeNode scriptedForms) ]

let private notAMountPanel: Node<unit> =
  Exhibit.panelTree
    "eb-not-mount-panel"
    "Why this is not a Mount"
    ""
    [ Fuaran.markdown
        "eb-not-mount-1"
        "Mount composes a guest that COOPERATES: it has a scope id, a declared message channel, a capability request list, and a host-side loader that produced its tree. A third-party page has none of those and could not acquire them. Widening Mount to admit an uncooperative third party would weaken every guarantee Mount makes, so the two contracts stay two kinds — bidirectional cooperation on one side, default-deny isolation on the other."
      Fuaran.markdown
        "eb-not-mount-2"
        "It is equally not a Media variant. Media fetches an asset and DISPLAYS it; Embed fetches a document and lets it EXECUTE. That is a different question about trust, and it gets a different kind and its own egress class."
      Fuaran.markdown
        "eb-not-mount-3"
        "Four relaxations, closed. A top-level-navigation relaxation would let a framed document navigate the page that framed it — the drive-by redirect — and a downloads relaxation would put a file-save prompt in a third party's hands. Neither is admitted and neither is reserved. Popups, modals, pointer lock, presentation and orientation lock have no recorded demand and ARE reserved, as names a later admission would take. That is why this is an enum and not a bag of booleans." ]

// ─── the page ────────────────────────────────────────────────────────────────

let private claims: Exhibit.Claim list =
  [ Exhibit.Claim.Verified
      "The three frames are the shipped renderer's own Embed rendering of the three trees above. The differences between them are the browser enforcing the sandbox attributes the permissions list produced — the guest is one file, served once."
    Exhibit.Claim.Verified
      "The verdict table calls the shipped sanitiser in this page, under the same declaration the frames render with. The refusal strings are the ones the renderer would put in the markup."
    Exhibit.Claim.Limit
      "The guest is served from THIS origin, not a third party. The showcase's Content-Security-Policy is default-src 'self' with no frame-src relaxation, so a genuine off-origin frame is refused by the browser before the sandbox is consulted — and this site does not weaken that posture to make a demo look better. The guest is uncooperative in every way that matters here: plain HTML with its own script and its own form, imported by nothing in the bundle."
    Exhibit.Claim.Limit
      "On a plain-http origin — local development — every frame here is empty and the table's first row refuses, because the embed class admits https and nothing else. That is the floor working rather than the page breaking; the published site is https."
    Exhibit.Claim.Limit
      "AllowFullscreen is the fourth relaxation and is not shown. It maps to a permissions-policy directive rather than a sandbox token, and a fullscreen guest inside a scrolling exhibit would demonstrate the browser's fullscreen UI rather than anything about the vocabulary." ]

let private pageTree: Node<unit> =
  Exhibit.shellTree
    "embedded"
    "Embedded"
    "The same guest document, framed three times with three different relaxations. It reports on itself, so you are watching the sandbox bite rather than reading a caption that says it did. An embed that asks for nothing gets nothing — the wire-cheapest document is the safest one."
    [ framesPanel; gatePanel; wirePanel; notAMountPanel ]
    claims

let private componentSpec: Component<string, unit, unit, NoEffect, NoResource, TreeView<unit>> =
  Component.plain (fun _ -> (), []) (fun () () -> (), []) (fun () -> Map.empty) (fun () -> TreeView.ofTree pageTree)

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
