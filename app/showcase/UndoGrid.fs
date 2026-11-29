module Fuaran.Showcase.UndoGrid

// ============================================================================
//  The Undo Grid — edit a grid, undo, redo, and replay the history (Phases
//  2395, 2757).
//
//  The claim is that an edit is DATA. Each cell edit becomes one columnar op
//  (`ColumnOp.SetCell`, Phase 1891), and the published edit log
//  (`GridEditLog`) does the rest: undo applies the op's inverse, redo applies
//  the op again, and every op, undos included, is appended to a hash-chained
//  record that replays from the starting table to the live one.
//
//  Since Phase 2757 the grid is DECLARED (Phase 2750's `editOpKey`): field-named
//  columns, the edit log's live table under the grid's own State key, and an
//  edit-record key the renderer writes each committed cell edit to as its
//  `GridEdit` payload. The tree the page renders is the one decoded from the
//  wire it shows, so it carries no code. The renderer types each edit by the
//  column it lands in and refuses one the column cannot hold before either
//  write. The page writes no edit handler: it reads the record, hands the op to
//  the log, and puts the log's live table back under the grid's key.
//
//  Data is deterministic and inline: five rows of a seed stall's stock, in
//  integer units and integer pence. Nothing is fetched.
// ============================================================================

open Feliz
open Fuaran.Core
open Fuaran.Compute
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.ServerDriven

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module Decode = Fuaran.UI.Ops.JsonDecode

// ─── the inline table ────────────────────────────────────────────────────────

let private stockRows: (string * string * int * int) list =
  [ "S-01", "Tomato seeds", 40, 250
    "S-02", "Basil seeds", 25, 180
    "S-03", "Sweet pea seeds", 18, 320
    "S-04", "Runner bean seeds", 30, 275
    "S-05", "Sunflower seeds", 12, 199 ]

/// The table the log starts from, as a real columnar `Fuaran.Core.Table`.
let stock: Table =
  let col build name values =
    build name (Vector.ofList values) AllValid

  { Schema =
      [ Field.create "sku" StringType
        Field.create "item" StringType
        Field.create "qty" IntType
        Field.create "price" IntType ]
    Columns =
      [ col Fuaran.Core.Column.ofStrs "sku" [ for s, _, _, _ in stockRows -> s ]
        col Fuaran.Core.Column.ofStrs "item" [ for _, i, _, _ in stockRows -> i ]
        col Fuaran.Core.Column.ofInts "qty" [ for _, _, q, _ in stockRows -> q ]
        col Fuaran.Core.Column.ofInts "price" [ for _, _, _, p in stockRows -> p ] ] }

/// The grid's own State source: it holds the edit log's live version.
[<Literal>]
let StockKey = "undo-grid.stock"

/// The grid's `editOpKey`: the renderer writes each committed edit here.
[<Literal>]
let RecordKey = "undo-grid.edit"

/// The grid's declared row identity, carried in every edit payload.
[<Literal>]
let RowKeyField = "sku"

// ─── the declared grid ───────────────────────────────────────────────────────

let private column (label: string) (field: string) (numeric: bool) (editable: bool) : ColumnErased<obj> =
  { Defaults.columnErased<obj> with
      Label = label
      Field = Some field
      Editable = Some editable
      Kind =
        if numeric then
          CellKindErased.Numeric
        else
          CellKindErased.Text
      Format =
        if numeric then
          CellFormat.Number(Some 0, None)
        else
          CellFormat.None }

/// The four columns, named by field. Quantity and price are editable.
let private columns (editable: bool) : ColumnErased<obj> list =
  [ column "SKU" "sku" false false
    column "Item" "item" false false
    column "Qty" "qty" true editable
    column "Price (p)" "price" true editable ]

let private withGrid (f: DataGridSpec<obj> -> DataGridSpec<obj>) (node: Node<obj>) : Node<obj> =
  match node.Kind with
  | NodeKind.DataGrid spec ->
    { node with
        Kind = NodeKind.DataGrid(f spec) }
  | _ -> node

/// The live grid, as data: its source is the State key the log's live table is
/// written to, and every committed cell edit is recorded under `RecordKey`.
let declaredGrid: Node<obj> =
  Fuaran.UI.Generated.mkDataGrid "undo-grid-live" (columns true) (Binding.State(StockKey, None))
  |> withGrid (fun spec ->
    { spec with
        Editable = true
        RowKeyField = Some RowKeyField
        EditOpKey = Some RecordKey })

/// The declaration as canonical wire bytes: what the page shows and decodes.
let declaredWire: string = CJson.encodeNode declaredGrid

/// The tree the page renders: the declaration decoded back from its wire, so
/// nothing in it was written in this page's code.
let decodedGrid: Result<Node<obj>, string> =
  match Decode.decodeNode declaredWire with
  | Ok wire -> Ok(Fuaran.UI.Ops.Types.WireTree.reify wire)
  | Error e -> Error e.Message

// ─── the model: a log, the last payload, the last refusal ────────────────────

/// One step the log takes: an edit record the grid wrote, or an undo or a redo.
type Gesture =
  | Received of GridEdit
  | Undo
  | Redo

type Model =
  {
    /// The published edit log: the live version, the undo / redo stacks and the
    /// hash-chained record.
    Log: GridEditLog
    /// The wire payload of the last gesture that applied (an undo's payload
    /// carries the inverse op: an undo is an edit).
    Last: GridEdit option
    /// Why the last record did not apply, in the substrate's own terms.
    Refusal: string option
  }

let initial: Model =
  { Log = GridEditLog.create (Actor.Human "visitor") LiveTransformDefaults.EditHistory stock
    Last = None
    Refusal = None }

/// A cell as text: what a history line and the replay grid print.
let cellText (c: Cell) : string =
  match c with
  | Cell.Int i -> string i
  | Cell.Float f -> string f
  | Cell.Bool b -> if b then "true" else "false"
  | Cell.Str s -> s
  | Cell.Date d -> d
  | Cell.Timestamp t -> t
  | Cell.Decimal d -> d
  | Cell.Null -> "null"

let private refusalText (r: EditRefusal) : string =
  match r with
  | Refused rejection -> "Refused: " + ColumnOps.rejectionString rejection + "."
  | NothingToUndo -> "Nothing to undo."
  | NothingToRedo -> "Nothing to redo."

/// Apply one gesture. The op is the record's; undo and redo are the log's.
let step (gesture: Gesture) (model: Model) : Model =
  let applied =
    match gesture with
    | Received edit when edit.Key <> StockKey ->
      Error(
        "Refused: the record names the State key '"
        + edit.Key
        + "', and this grid edits '"
        + StockKey
        + "'."
      )
    | Received edit -> GridEditLog.apply edit.Op model.Log |> Result.mapError refusalText
    | Undo -> GridEditLog.undo model.Log |> Result.mapError refusalText
    | Redo -> GridEditLog.redo model.Log |> Result.mapError refusalText

  match applied with
  | Ok(log, edit) ->
    { Log = log
      Last =
        Some
          { Key = StockKey
            RowKeyField = Some RowKeyField
            Op = edit.Op }
      Refusal = None }
  | Error why -> { model with Refusal = Some why }

/// Put the log's live version under the grid's own key, which is where the
/// renderer reads the rows and types the next edit from.
let publish (model: Model) : unit =
  StateStore.set StockKey (box (GridEditLog.current model.Log))

/// The store as a fresh page finds it: the starting table, and no record.
let seed () : Model =
  publish initial
  StateStore.remove RecordKey
  initial

/// Apply one gesture and publish the table it leaves.
let commit (gesture: Gesture) (model: Model) : Model =
  let next = step gesture model
  publish next
  next

/// Take the record the grid wrote, if there is one: decode it strictly, hand
/// its op to the log, and publish the result. `None` when there is no record.
let receive (model: Model) : Model option =
  match StateStore.get RecordKey with
  | None -> None
  | Some raw ->
    StateStore.remove RecordKey

    match GridEdit.decodeJson (Runtime.JsonBridge.jsToJVal raw) with
    | Ok edit -> Some(commit (Received edit) model)
    | Error why ->
      publish model

      Some
        { model with
            Refusal = Some("Refused: " + why + ".") }

/// The record replayed from the log's base through its first `count` ops.
let replayTo (count: int) (model: Model) : Result<Table, string> =
  GridEditLog.records model.Log
  |> List.truncate count
  |> OpStream.replay ColumnOps.streamWitness (GridEditLog.baseTable model.Log)
  |> Result.mapError (fun (i, r) -> "record " + string i + ": " + ColumnOps.rejectionString r)

/// One history line: what the op did, in words.
let describe (op: ColumnOp) : string =
  match op with
  | SetCell(column, row, value) -> "set " + column + " of row " + string row + " to " + cellText value
  | other -> ColumnOps.encode other

// ─── the replay grid ─────────────────────────────────────────────────────────

/// A table's rows as plain values: numbers as floats, text as text.
let rowsOf (t: Table) : Row list =
  [ for i in 0 .. Table.rowCount t - 1 ->
      t.Columns
      |> List.map (fun c ->
        let value: obj =
          match Fuaran.Core.Column.cell i c with
          | Cell.Int n -> box (float n)
          | Cell.Float f -> box f
          | other -> box (cellText other)

        c.Name, value)
      |> Map.ofList ]

/// The replayed table, read-only, over the same declared columns.
let replayGrid (t: Table) : Node<obj> =
  Fuaran.UI.Generated.mkDataGrid "undo-grid-replay" (columns false) (Binding.Static(Some(Seq.ofList (rowsOf t))))
  |> withGrid (fun spec ->
    { spec with
        RowKeyField = Some RowKeyField })

// ─── the page ────────────────────────────────────────────────────────────────

let private shortHash (h: string) : string =
  if h.Length > 10 then h.Substring(0, 10) + "…" else h

[<ReactComponent>]
let private UndoGridView () : ReactElement =
  StateStore.useStateKeys (Set.ofList [ StockKey; RecordKey ]) |> ignore
  let model, setModel = React.useState (fun () -> seed ())
  let scrub, setScrub = React.useState (None: int option)
  let record = StateStore.get RecordKey

  React.useEffect (
    (fun () ->
      match receive model with
      | Some next -> setModel next
      | None -> ()),
    [| box record |]
  )

  let records = GridEditLog.records model.Log
  let count = List.length records
  let at = scrub |> Option.map (fun k -> min k count) |> Option.defaultValue count
  let live = GridEditLog.table model.Log

  let button (label: string) (enabled: bool) (gesture: Gesture) =
    Html.button
      [ prop.className "ug-action"
        prop.disabled (not enabled)
        prop.text label
        prop.onClick (fun _ -> setModel (commit gesture model)) ]

  let editPanel =
    Exhibit.panel
      "Edit, then undo"
      "Change a quantity or a price. Each change is recorded as one op that names the cell. Undo applies that op's inverse; redo applies the op again. A fractional quantity never reaches the record: the renderer types each edit by its column and refuses one the column cannot hold."
      [ Html.div
          [ prop.className "ug-actions"
            prop.children
              [ button "Undo" (GridEditLog.canUndo model.Log) Undo
                button "Redo" (GridEditLog.canRedo model.Log) Redo ] ]
        match model.Refusal with
        | Some why -> Html.p [ prop.className "ug-refusal"; prop.role "status"; prop.text why ]
        | None -> Html.none
        Html.div
          [ prop.className "ug-stage"
            prop.children
              [ match decodedGrid with
                | Ok grid -> Exhibit.renderLive grid
                | Error why ->
                  Html.p
                    [ prop.className "ug-refusal"
                      prop.text ("The declaration did not decode: " + why) ] ] ]
        match model.Last with
        | Some edit -> Exhibit.wireDrawer "The last gesture, as the payload a host would send" (GridEdit.encode edit)
        | None -> Html.none ]

  let declarationPanel =
    Exhibit.panel
      "The grid, as data"
      "The grid above is this declaration, decoded from these bytes. Its columns are named by field, its rows are read from a State key, and editOpKey names the key each committed edit is recorded under. The page supplies no edit handler: the renderer writes the record, and the page hands the record's op to the edit log."
      [ Exhibit.wireDrawer "The grid's declaration, as wire" declaredWire ]

  let historyPanel =
    let line (r: OpRecord<ColumnOp>) =
      Html.li
        [ prop.className (
            if r.Seq < at then
              "ug-record"
            else
              "ug-record ug-record-after"
          )
          prop.children
            [ Html.span [ prop.className "ug-seq"; prop.text ("#" + string r.Seq) ]
              Html.span [ prop.className "ug-op"; prop.text (describe r.Op) ]
              Html.code [ prop.className "ug-hash"; prop.text (shortHash r.Hash) ] ] ]

    let integrity =
      match GridEditLog.verify model.Log with
      | None -> "Chain intact: every record's hash recomputes and links to the one before it."
      | Some broken -> "Chain broken at record " + string broken.Index + "."

    Exhibit.panel
      "The record"
      "Every op is appended, undos included: an undo does not delete a line, it adds the inverse. Each line carries a hash over the op and the line before it."
      [ if count = 0 then
          Html.p [ prop.className "ug-empty"; prop.text "No edits yet. Change a cell above." ]
        else
          Html.ol [ prop.className "ug-records"; prop.children (records |> List.map line) ]
        Html.p [ prop.className "ug-integrity"; prop.text integrity ] ]

  let replayPanel =
    let replayed = replayTo at model
    let noRecords = List.isEmpty records

    let verdict =
      match replayed with
      | Error why -> "Replay refused at " + why + "."
      | Ok t when at = count && rowsOf t = rowsOf live ->
        "Replaying all " + string count + " ops reproduces the live table."
      | Ok _ when at = count -> "Replaying every op did NOT reproduce the live table."
      | Ok _ -> "The table as it stood after op " + string at + " of " + string count + "."

    Exhibit.panel
      "Replay"
      "Move the slider to replay the record from the starting table. Nothing here was saved along the way: each table is rebuilt from the ops."
      [ Html.div
          [ prop.className "ug-scrub"
            prop.children
              [ Html.label
                  [ prop.htmlFor "ug-scrub"
                    prop.text ("Ops replayed: " + string at + " of " + string count) ]
                Html.input
                  [ prop.id "ug-scrub"
                    prop.type'.range
                    prop.min 0
                    prop.max count
                    prop.value at
                    prop.disabled noRecords
                    prop.onChange (fun (v: int) -> setScrub (if v >= count then None else Some v)) ] ] ]
        Html.p [ prop.className "ug-verdict"; prop.text verdict ]
        match replayed with
        | Ok t ->
          Html.div
            [ prop.className "ug-stage"
              prop.children [ Exhibit.renderStatic (replayGrid t) ] ]
        | Error _ -> Html.none ]

  Exhibit.shell
    "undo-grid"
    "The Undo Grid"
    "Edit a grid, undo it and replay the history. The grid is a declaration with no code in it, and the page has no undo code: every edit is an op, and undo, redo and the replayable record come from the published edit log."
    [ editPanel; declarationPanel; historyPanel; replayPanel ]
    [ Exhibit.Claim.Verified
        "The grid is rendered from its own wire bytes, shown above. It declares editOpKey, so the renderer records each committed cell edit as the op that names that cell; the page supplies no edit handler."
      Exhibit.Claim.Verified
        "Undo, redo, the hashed record and the replay are the published edit log's. The page hands each recorded op to the log and puts the log's live table back under the grid's State key."
      Exhibit.Claim.Verified
        "The last gesture is shown as the edit payload a host would send: the State key, the grid's row-identity column and the op. An undo's payload carries the inverse op."
      Exhibit.Claim.Limit
        "The grid commits on every keystroke, so typing 120 over 40 records three edits (1, 12, 120). The record shows exactly what the grid sent."
      Exhibit.Claim.Limit
        "An entry the column cannot hold, such as a fractional quantity, is refused by the renderer before it writes anything, so it never reaches the page or the record, and the page does not say why."
      Exhibit.Claim.Limit
        "The record is bounded at the log's default depth. Past it the oldest op folds into the starting table, which stays replayable from where the fold left it." ]

let page: ReactElement = UndoGridView()
