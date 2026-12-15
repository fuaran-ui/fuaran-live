module Fuaran.Showcase.Roster

// ============================================================================
//  The Roster Board — rows that move between grids, and rows you can take away
//  (Phases 1123 / 1125). Pillar: "the app is a value".
//
//  TWO KEYS, NOT ONE SYMMETRIC SLOT. A grid may RELEASE rows onto a named State
//  key (`transferOutKey`) and a grid may ACCEPT rows arriving on one
//  (`transferInKey`). They are separate declarations because they are separate
//  permissions: a list that hands work out is not thereby a list that takes
//  work back, and a single symmetric flag would make every participating grid a
//  destination the moment it became a source. A grid declaring both does each,
//  and both lists on the board do: a card moved into the sprint can come back.
//
//  REORDER IS A THIRD DECLARATION (`reorderable`), and it is the list's own:
//  both lists declare it, so a card can be put in order where it sits.
//
//  The key is what pairs them. Two grids naming the same key are two ends of one
//  channel; two grids naming different keys cannot exchange a row however
//  adjacent they look on screen, which is the point — adjacency is layout, and
//  a permission that came from layout would be a permission nobody granted.
//
//  EXPORT NAMES NO KEY, and it is the only grid behaviour that does not. Sort,
//  page, edit and transfer all write something back into the document's own
//  state; an export writes nothing anywhere — it hands the reader the rows the
//  client already holds, as RFC 4180 CSV, and the tree is unchanged afterwards.
//  So `exportable` is a bare declaration: the rows are the reader's to take.
//
//  Both halves are declarations rather than affordances. There is no "drag
//  handle" slot and no "download button" slot, because a document that could
//  author the control without the behaviour would be authoring a lie.
// ============================================================================

open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── state ───────────────────────────────────────────────────────────────────

let private kBacklog = "roster.backlog"
let private kSprint = "roster.sprint"
let private kChannel = "roster.move"

let private card (id: string) (title: string) (owner: string) (points: float) : Row =
  Map.ofList [ "id", box id; "title", box title; "owner", box owner; "points", box points ]

let private backlogSeed: Row list =
  [ card "FU-412" "Chapter marks on the media kind" "Ailsa" 3.0
    card "FU-418" "Sandbox relaxations, closed set" "Ruaridh" 5.0
    card "FU-425" "Hint trait on every node" "Ailsa" 2.0
    card "FU-431" "Combobox free-text polarity" "Mhairi" 3.0
    card "FU-437" "Token field suggestion source" "Ruaridh" 2.0
    card "FU-444" "Tree roving tabindex" "Iona" 8.0 ]

let private sprintSeed: Row list =
  [ card "FU-401" "Print-break declarations" "Iona" 5.0
    card "FU-406" "Export as the reader's own rows" "Mhairi" 3.0 ]

let private rowText (field: string) (r: Row) : string =
  defaultArg (Map.tryFind field r |> Option.map string) ""

let private rowFloat (field: string) (r: Row) : float =
  match Map.tryFind field r with
  | Some v -> unbox<float> v
  | None -> 0.0

let private columns: Column<obj> list =
  [ Column.text "Ref" (rowText "id")
    Column.text "Work" (rowText "title")
    Column.text "Owner" (rowText "owner")
    Column.numeric "Points" (rowFloat "points") ]

/// The backlog. It declares BOTH transfer keys on the board's channel, so it
/// hands a row out and takes one back, and it is `reorderable`, so its rows can
/// be put in order in place.
let private backlog: Node<obj> =
  Fuaran.grid
    "rs-backlog"
    id
    { Defaults.grid<Row, obj> with
        Source = Binding.State(kBacklog, Some(Seq.ofList backlogSeed))
        RowKey = rowText "id"
        TransferInKey = Some kChannel
        TransferOutKey = Some kChannel
        Reorderable = true
        Columns = columns }

/// The sprint. The same three declarations as the backlog — it accepts rows,
/// hands them back, and can be put in order — each a separate decision. It is
/// also `exportable`: what is in this sprint is the team's to take away.
let private sprint: Node<obj> =
  Fuaran.grid
    "rs-sprint"
    id
    { Defaults.grid<Row, obj> with
        Source = Binding.State(kSprint, Some(Seq.ofList sprintSeed))
        RowKey = rowText "id"
        TransferInKey = Some kChannel
        TransferOutKey = Some kChannel
        Reorderable = true
        Exportable = true
        Columns = columns }

/// A third grid, deliberately unable to participate. Same shape, same layout,
/// adjacent on screen — and it names a different channel, so nothing can be
/// dropped into it. Adjacency is layout; a permission that came from layout
/// would be a permission nobody granted.
let private archive: Node<obj> =
  Fuaran.grid
    "rs-archive"
    id
    { Defaults.grid<Row, obj> with
        Source = Binding.Static(Some(Seq.ofList [ card "FU-388" "Retired: table kind" "—" 0.0 ]))
        RowKey = rowText "id"
        TransferInKey = Some "roster.archive"
        Exportable = true
        Columns = columns }

let private wireBacklog: string = CJson.encodeNode backlog
let private wireSprint: string = CJson.encodeNode sprint

// ─── the page ────────────────────────────────────────────────────────────────

/// The rows a key holds right now, read off the live state bag the closure is
/// handed: the seed until a grid writes the key, the written rows after.
let private rowsAt (key: string) (ctx: obj) : JVal list =
  match
    (unbox<BindingContext> ctx).State
    |> Map.tryFind key
    |> Option.bind BindingResolver.jvalOfResolved
  with
  | Some(JArr rows) -> rows
  | _ -> []

let private pointsOf (row: JVal) : float =
  match row with
  | JObj fields ->
    match fields |> List.tryFind (fun (k, _) -> k = "points") with
    | Some(_, JInt n) -> float n
    | Some(_, JFloat f) -> f
    | _ -> 0.0
  | _ -> 0.0

/// A count derived from the State keys the grids write. A `Computed` binding is
/// handed the whole state bag, so the renderer subscribes it to every key the
/// page reads — both grids' keys among them — and it moves when a row moves.
let private counter (id: string) (label: string) (derive: obj -> string) : Node<obj> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Bound(Binding.Computed derive) }

let private sources: BindingSources =
  { BindingSources.empty with
      State = Map.ofList [ kBacklog, box (Seq.ofList backlogSeed); kSprint, box (Seq.ofList sprintSeed) ] }

let private pane (id: string) (heading: string) (grid: Node<obj>) : Node<obj> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Heading = Some(TextSource.Literal heading)
        Children = [ grid ] }

let private pageTree: Node<obj> =
  let counts =
    Fuaran.box
      "rs-counts"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 24)
          Role = BoxRole.Group
          Children =
            [ counter "rs-count-backlog" "in the backlog" (fun ctx -> string (List.length (rowsAt kBacklog ctx)))
              counter "rs-count-sprint" "in the sprint" (fun ctx -> string (List.length (rowsAt kSprint ctx)))
              counter "rs-count-points" "points committed" (fun ctx ->
                string (rowsAt kSprint ctx |> List.sumBy pointsOf)) ] }

  let board =
    Fuaran.gridLayoutTemplated
      "rs-board"
      "repeat(auto-fit, minmax(min(19rem, 100%), 1fr))"
      { Defaults.gridLayout<obj> with
          Cols = 2
          Children =
            [ pane "rs-pane-backlog" "Backlog — accepts, releases, and reorders" backlog
              pane "rs-pane-sprint" "Sprint — accepts, releases, reorders, and exports" sprint ] }

  let how =
    Fuaran.markdown
      "rs-how"
      ("**With a mouse.** Drag a row's handle (⣿) onto a row in either list: it lands at that row's place. While you drag, each list shows “Drop here to add to the end”; an empty list shows it all the time.\n\n"
       + "**With a keyboard.** Tab to a handle. The up and down arrow keys move the row within its list. To move it to the other list, press Ctrl+X on the handle to pick the row up, tab to the other list's “Drop here to add to the end” and press Enter, then use the arrow keys to position it.")

  let boardPanel =
    Exhibit.panelTree
      "rs-board-panel"
      "Move a row between the two grids"
      "Drag a row by its handle into the other list, or back again, or up and down within its own list to put it in order. Nothing here is a drag-and-drop library: both lists declare the same channel key and that they can be reordered, and the renderer draws the handle because the declarations are there."
      [ counts
        board
        how
        Fuaran.markdown
          "rs-note"
          "The counts above are read from the two State keys the grids write, not from anything this page kept in step. Move a row and they move."
        |> Node.withRole StyleRole.Caption ]

  let refusalPanel =
    Exhibit.panelTree
      "rs-refusal-panel"
      "The grid that cannot take a row, and looks exactly like one that can"
      "Same kind, same columns, sitting right beside the board. It declares a DIFFERENT channel key, so nothing from the backlog can be dropped here however close it is. Adjacency is layout; the permission is a name."
      [ archive ]

  let exportPanel =
    Exhibit.panelTree
      "rs-export-panel"
      "Export names no key, and it is the only behaviour that does not"
      "Use the export control on the sprint grid: it serialises the rows the client already holds to RFC 4180 CSV and hands them to you. Nothing is written back into the document, and the tree is unchanged afterwards."
      [ Exhibit.pointsTree
          "rs-points"
          [ "Sort, page, edit and transfer each write something into the document's own state, so each of them names the State key it writes. An export writes nothing anywhere — so exportable is a bare declaration and not a key."
            "What is exported is what the CLIENT holds. On a grid whose rows arrive a page at a time that is the page in hand, and the control says so rather than pretending to a completeness it cannot have."
            "There is no download-button slot in the vocabulary. A document that could author the control without the behaviour would be authoring a lie, so the affordance is the renderer's and the declaration is the document's." ]
        Exhibit.wireDrawerTree "rs-wire-backlog" "The backlog's wire — both keys, and reorderable" wireBacklog
        Exhibit.wireDrawerTree "rs-wire-sprint" "The sprint's wire — both keys, reorderable and exportable" wireSprint ]

  Exhibit.shellTree
    "roster"
    "The Roster Board"
    "Two grids that exchange rows because they name the same channel, one that cannot because it names another, and a table whose rows the reader is allowed to take away. Three declarations on the wire; no drag library and no download button anywhere."
    [ boardPanel; refusalPanel; exportPanel ]
    [ Exhibit.Claim.Verified
        "Both lists are the shipped renderer's own DataGrid rendering. The move handle appears because a transfer key or reorderable is declared, and it would disappear if you removed the declarations."
      Exhibit.Claim.Verified
        "The counts and the committed points are resolved from the two State keys the grids write. They are the same values the grids render from, not a copy this page maintains."
      Exhibit.Claim.Verified
        "The archive grid genuinely refuses. It is not disabled and not styled differently — it simply names a channel nothing else names, which is the whole mechanism."
      Exhibit.Claim.Verified
        "The export writes a real CSV of the rows in hand. Open it: it is the resolved cell text, quoted per RFC 4180."
      Exhibit.Claim.Limit
        "Nothing is persisted. The two keys live in this tab's store, so a reload puts every card back where it started — which is what a page with no backend should do." ]

let private componentSpec: Component<string, unit, unit, NoEffect, NoResource, TreeView<obj>> =
  Component.plain (fun _ -> (), []) (fun () () -> (), []) (fun () -> Map.empty) (fun () ->
    TreeView.create sources pageTree)

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> = ChildBody.erasePlain componentSpec
