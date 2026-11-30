module Fuaran.Showcase.Testing.UndoGridProbes

// ============================================================================
//  TEST-ONLY. The headless surface of the Undo Grid page (Phases 2395, 2757).
//
//  Imported by test/undoGrid.test.ts from the Fable output and by nothing in
//  the app. A session is a list of gesture strings run from the page's own
//  `seed`, so the suite drives exactly the model and the store the page
//  renders. An edit drives the RENDERER's own cell commit
//  (`Render.gridCellCommit`, the closure an editable cell carries) over the
//  page's decoded grid and the store as the page left it; the page then reads
//  the record the renderer wrote, through its own `receive`:
//
//    edit:<sku>:<column>:<number>   a cell entry, as the grid's editor delivers it
//    edit:<sku>:<column>:"<text>"   a text entry in a cell
//    record:<json>                  a record arriving under the edit-record key
//                                   from elsewhere (a host, a server)
//    undo / redo
// ============================================================================

open Fable.Core
open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.ServerDriven

module UG = Fuaran.Showcase.UndoGrid
module Exhibit = Fuaran.Showcase.Exhibit

let private decoded: Node<obj> =
  match UG.decodedGrid with
  | Ok node -> node
  | Error why -> failwith ("the declaration did not decode: " + why)

let private spec: DataGridSpec<obj> =
  match decoded.Kind with
  | NodeKind.DataGrid spec -> spec
  | _ -> failwith "the declaration decoded to something other than a grid"

/// One cell entry through the renderer's own commit, then the page's `receive`.
let private cellEntry (sku: string) (column: string) (entry: CellValue) (model: UG.Model) : UG.Model =
  let sources =
    { BindingResolver.empty with
        State = StateStore.snapshot () }

  let ctx =
    { Render.RenderContext.create sources ignore decoded with
        Runtime = Exhibit.runtime }

  let rows =
    match BindingResolver.resolve sources spec.Source with
    | BindingResolver.Resolved rows -> List.ofSeq rows
    | _ -> failwith "the grid's source did not resolve"

  let index =
    rows
    |> List.findIndex (fun r -> Map.tryFind UG.RowKeyField r |> Option.map string = Some sku)

  match GridModel.editDestination spec.Editable spec.EditStateKey spec.Source with
  // Since 0.111.0 (Phase 2900) the displayed rows carry their source index; the
  // probe displays the rows in source order, unsorted and unpaged.
  | Some dest -> Render.gridCellCommit ctx spec rows (List.indexed rows) 0 dest index column entry
  | None -> failwith "the declared grid has no edit destination"

  defaultArg (UG.receive model) model

/// A record arriving under the edit-record key, as a JS value.
let private arrive (payload: string) (model: UG.Model) : UG.Model =
  StateStore.set UG.RecordKey (JS.JSON.parse payload)
  defaultArg (UG.receive model) model

let private apply (model: UG.Model) (text: string) : UG.Model =
  if text.StartsWith "record:" then
    arrive (text.Substring 7) model
  else
    match text.Split(':') |> List.ofArray with
    | [ "undo" ] -> UG.commit UG.Undo model
    | [ "redo" ] -> UG.commit UG.Redo model
    | [ "edit"; sku; column; value ] when value.StartsWith "\"" ->
      cellEntry sku column (CellValue.Text(value.Trim '"')) model
    | [ "edit"; sku; column; value ] -> cellEntry sku column (CellValue.Numeric(float value)) model
    | _ -> failwith ("unknown gesture: " + text)

/// The model after a session, from the page's own seeded store.
let private run (gestures: string array) : UG.Model =
  gestures |> Array.fold apply (UG.seed ())

/// A table as `k=v,…` rows in column order, joined by `;`.
let private flat (t: Table) : string =
  [ for i in 0 .. Table.rowCount t - 1 ->
      t.Columns
      |> List.map (fun c -> c.Name + "=" + UG.cellText (Fuaran.Core.Column.cell i c))
      |> String.concat "," ]
  |> String.concat ";"

/// The live table after the session.
let ugTable (gestures: string array) : string =
  flat (GridEditLog.table (run gestures).Log)

/// The table the starting rows replay to through the first `count` records.
let ugReplayTo (gestures: string array) (count: int) : string =
  match UG.replayTo count (run gestures) with
  | Ok t -> flat t
  | Error why -> "error:" + why

/// How many records the session appended.
let ugRecordCount (gestures: string array) : int =
  GridEditLog.records (run gestures).Log |> List.length

/// Each record's op on the columnar op codec's wire.
let ugRecordOps (gestures: string array) : string array =
  GridEditLog.records (run gestures).Log
  |> List.map (fun r -> ColumnOps.encode r.Op)
  |> Array.ofList

/// Each record's history line, as the page prints it.
let ugRecordLines (gestures: string array) : string array =
  GridEditLog.records (run gestures).Log
  |> List.map (fun r -> UG.describe r.Op)
  |> Array.ofList

/// `undo=<bool>,redo=<bool>` after the session.
let ugFlags (gestures: string array) : string =
  let log = (run gestures).Log

  "undo="
  + (if GridEditLog.canUndo log then "true" else "false")
  + ",redo="
  + if GridEditLog.canRedo log then "true" else "false"

/// The refusal the last gesture left, or "".
let ugRefusal (gestures: string array) : string = defaultArg (run gestures).Refusal ""

/// `intact`, or the index of the first broken record.
let ugIntegrity (gestures: string array) : string =
  match GridEditLog.verify (run gestures).Log with
  | None -> "intact"
  | Some broken -> "broken@" + string broken.Index

/// The last gesture's payload on the wire, or "".
let ugLastPayload (gestures: string array) : string =
  match (run gestures).Last with
  | Some edit -> GridEdit.encode edit
  | None -> ""

/// A payload decoded strictly by the published codec and re-encoded, or `error:<why>`.
let ugPayloadRoundTrip (payload: string) : string =
  match GridEdit.decode payload with
  | Ok edit -> GridEdit.encode edit
  | Error why -> "error:" + why

/// The grid's rows as the renderer resolves them from the store after the
/// session, flat: what the grid draws.
let ugGridRows (gestures: string array) : string =
  run gestures |> ignore

  match
    BindingResolver.resolve
      { BindingResolver.empty with
          State = StateStore.snapshot () }
      spec.Source
  with
  | BindingResolver.Resolved rows ->
    rows
    |> List.ofSeq
    |> List.map (fun r ->
      r
      |> Map.toList
      |> List.map (fun (k, v) -> k + "=" + string v)
      |> String.concat ",")
    |> String.concat ";"
  | _ -> "unresolved"

/// Whether a record is left under the edit-record key after the session.
let ugRecordPending (gestures: string array) : bool =
  run gestures |> ignore
  (StateStore.get UG.RecordKey).IsSome

/// The grid's declaration on the wire, as the page shows it.
let ugDeclaration () : string = UG.declaredWire

/// The page's decoded grid re-encoded: equal to the declaration when the
/// decode lost nothing.
let ugDeclarationRoundTrip () : string =
  Fuaran.UI.OpStream.Abstractions.CanonicalJson.encodeNode decoded
