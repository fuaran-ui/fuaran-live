module Fuaran.Showcase.Briefing

// ============================================================================
//  The Briefing — a media node that carries its own accessibility (Phase 1110).
//  Pillar: "intent, not implementation".
//
//  Converted to pure-Fuaran MVU (`TreeView<unit>`, zero Feliz, zero Html.*,
//  zero React hooks).
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

let private transcriptText =
  "**What changed.** The platform-baseline release closes the gaps a reader hits in the first five minutes: media that carries its own captions, embeds that are sandboxed by default, hints on the affordances that need them, and a form vocabulary wide enough for an ordinary intake form.\n\n"
  + "**Where it lands.** Every one of them is a slot on the wire, so a tree written by a model on one host renders the same way on the next. Nothing here is a renderer feature with a document that cannot say it.\n\n"
  + "**What to check.** Open the wire under any exhibit on this site. If the capability is not in the bytes, it is not in the language — it is a host doing something the document never asked for.\n\n"
  + "**Close.** Every page here is itself a Fuaran tree, drawn by the same renderer. The site is exhibit zero."

let private track (kind: TrackKind) (label: string) (lang: string) (src: string) (isDefault: bool) : TrackEntry =
  { Kind = kind
    Label = TextSource.Literal label
    SrcLang = lang
    Src = Binding.Static(Some src)
    Default = isDefault }

let private briefing: Node<unit> =
  Fuaran.mediaSpec
    "briefing-media"
    { Defaults.media with
        Kind = MediaKind.Audio
        Src = Binding.Static(Some "./briefing/briefing.wav")
        Label = TextSource.Literal "Release briefing — four chapters, 24 seconds"
        Tracks =
          [ track TrackKind.Captions "English captions" "en" "./briefing/captions-en.vtt" true
            track TrackKind.Subtitles "Sous-titres français" "fr" "./briefing/subtitles-fr.vtt" false
            track TrackKind.Chapters "Chapters" "en" "./briefing/chapters.vtt" false ]
        Transcript = Some(TextSource.Literal transcriptText) }

let private readingPane: Node<unit> =
  Fuaran.box
    "briefing-read"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "The same briefing, read")
        Children = [ Fuaran.markdown "briefing-read-body" transcriptText ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private wire: string = CJson.encodeNode briefing

let private vocabularyPoints =
  [ "`label` is mandatory and has no decorative case. An image can honestly declare an empty alt and leave the accessibility tree; a media element is a transport — always an interactive control — and one with no name is announced as \"audio\" and nothing more."
    "`controls` defaults to TRUE and is omitted from the wire at that default. A media element with no transport cannot be paused, seeked or muted by a keyboard user at all, so the accessible value is the default and switching it off is what a document has to spell out."
    "There is one media kind carrying a variant, not a Video kind beside an Audio kind. Everything the two share — the source, the label, the transport, the loop, the tracks, the transcript — sits in one record, so a page that swaps a recording for a film changes one field."
    "Autoplay does not exist on the audio variant. Not off by default — absent, because a slot that defaults to off is one a caller can switch on, and there is no document this language wants to be able to state in which a page begins making sound unbidden." ]

let private claims: Exhibit.Claim list =
  [ Exhibit.Claim.Verified
      "The player is the shipped renderer's own Media rendering, driven by the tree above — not an embedded widget. The track menu you open is the browser's, populated from the node's tracks list."
    Exhibit.Claim.Verified
      "The three tracks are real WebVTT files served from this origin, of two different kinds: captions carry the sound for a reader who cannot hear it, subtitles carry the words for a reader who does not read the language."
    Exhibit.Claim.Verified
      "The chapter boundaries in chapters.vtt are the tone changes in the audio, because both come from one table in the generator script."
    Exhibit.Claim.Limit
      "The audio is SYNTHESISED — one low tone per chapter — not a recording of anyone. This site fetches nothing off-origin, and borrowing a stock clip would have put a third party inside the one surface whose whole claim is that it does not."
    Exhibit.Claim.Limit
      "Descriptions is the fourth track kind and is not used here. It narrates what is on screen for a reader who cannot see it, and there is no picture on this page to narrate — a description track over an audio-only node would be a slot filled to look complete." ]

let private pageTree: Node<unit> =
  let playPanel =
    Exhibit.panelTree
      "briefing-play-panel"
      "Press play"
      "Three tracks ride this one node: English captions, French subtitles, and chapter marks. Open the transport's track menu to switch between them; the chapter boundaries are the tone changes you can hear."
      [ briefing ]

  let readPanel =
    Exhibit.panelTree
      "briefing-read-panel"
      "The words, without pressing anything"
      "This pane and the node's own transcript slot are the SAME authored string. A transcript kept in a sibling element drifts from its recording the first time either is edited; carried on the node, it cannot."
      [ readingPane ]

  let vocabularyPanel =
    Exhibit.panelTree
      "briefing-vocab-panel"
      "What the vocabulary insists on"
      ""
      [ Exhibit.pointsTree "briefing-points" vocabularyPoints
        Exhibit.wireDrawerTree "briefing-wire" "Show the wire — the whole exhibit is this node" wire ]

  Exhibit.shellTree
    "briefing"
    "The Briefing"
    "Play it, or read it — it is one node either way. A Fuaran media element carries its own caption, subtitle and chapter tracks and its own transcript, so the words are on the wire whether or not anyone presses play."
    [ playPanel; readPanel; vocabularyPanel ]
    claims

let private componentSpec: Component<string, unit, unit, NoEffect, NoResource, TreeView<unit>> =
  Component.plain (fun _ -> (), []) (fun () () -> (), []) (fun () -> Map.empty) (fun () -> TreeView.ofTree pageTree)

/// Manifest declared eagerly by the registry before lazy chunk load.
let manifest: ChildManifest = ChildManifest.usingHost "briefing" []

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
