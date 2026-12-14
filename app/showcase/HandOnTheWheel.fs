module Fuaran.Showcase.HandOnTheWheel

// ============================================================================
//  Hand on the Wheel – a module declares which of its fields an agent may set,
//  by name and by typed space, and the agent drives them directly. Pillar:
//  "the machine can see the UI" (its actuation face – the read/write twin of
//  The Typed Question's read-only contract).
//
//  What the agent does here is two things, no pixels involved:
//    1. INSPECT – reads the module's declared control surface: a machine-
//       readable list of field → space, so it never has to guess from a
//       screenshot which knobs exist or what they accept.
//    2. SET FIELD – sets one declared field by name. A value inside the
//       field's declared space lands (the row + the live module pulse); a
//       value outside it is refused with the space it violated; a name the
//       module never declared is refused with the list of names that exist.
//
//  Honest scope: this page is a SCRIPTED, zero-egress illustration. The real
//  mechanism – the declared-field control surface an agent reads and drives –
//  is a separately-shipped substrate wired into the hands-on tooling; here the
//  "agent's" turns are a canned sequence so the shape is legible with no key
//  and no network. Every value shown is checked against its declared space by
//  the page itself, mirroring the real contract: in-space lands, out-of-space
//  is `decoder-rejected` with the range, an undeclared name is `unknown-field`.
//
//  The pulse is the genuine Apache-tier surface: each live-module card carries
//  a real `data-ai-name` attribute (the address the mechanism targets) and the
//  set field lights up via the renderer's `Motion.PulseDuringLoad` hook.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

// ─── The declared control surface (what the agent is allowed to drive) ───────

type private Space =
  | IntRange of int * int
  | OneOf of string list

type private FieldDecl =
  { Name: string
    Space: Space
    Initial: string }

/// The module under the wheel: a rollout console with three declared fields.
let private fields: FieldDecl list =
  [ { Name = "environment"
      Space = OneOf [ "staging"; "production" ]
      Initial = "staging" }
    { Name = "replicas"
      Space = IntRange(1, 20)
      Initial = "2" }
    { Name = "canaryShare"
      Space = IntRange(0, 100)
      Initial = "5" } ]

let private spaceText (s: Space) : string =
  match s with
  | IntRange(lo, hi) -> sprintf "integer %d–%d" lo hi
  | OneOf opts -> "one of " + String.concat " | " opts

let private inSpace (s: Space) (v: string) : bool =
  match s with
  | IntRange(lo, hi) ->
    match System.Int32.TryParse v with
    | true, n -> n >= lo && n <= hi
    | _ -> false
  | OneOf opts -> List.contains v opts

// ─── The agent's canned session (a fixed script – no model, no network) ──────

type private Call =
  | Inspect
  | SetField of field: string * value: string

let private script: Call list =
  [ Inspect
    SetField("environment", "production")
    SetField("replicas", "6")
    SetField("canaryShare", "25")
    SetField("canaryShare", "250") // outside 0–100 → decoder-rejected
    SetField("adminOverride", "grant") ] // never declared → unknown-field

/// One resolved turn: the call, its machine-readable status + detail, the field
/// that should pulse (Some only on a successful set), and the module snapshot
/// AFTER the turn.
type private Turn =
  { Call: Call
    Status: string
    Detail: string
    Pulse: string option
    Values: Map<string, string> }

let private snapshotJson (values: Map<string, string>) : string =
  let body =
    fields
    |> List.map (fun f -> sprintf "    \"%s\": \"%s\"" f.Name (Map.find f.Name values))
    |> String.concat ",\n"

  sprintf "{\n  \"moduleId\": \"rollout-console\",\n  \"fields\": {\n%s\n  }\n}" body

/// Fold the script into resolved turns, threading the live value map. The same
/// space check the real decoder runs decides ok / decoder-rejected here.
let private turns: Turn list =
  let initial = fields |> List.map (fun f -> f.Name, f.Initial) |> Map.ofList

  let step (values: Map<string, string>, acc: Turn list) (call: Call) =
    match call with
    | Inspect ->
      values,
      { Call = call
        Status = "inspected"
        Detail = snapshotJson values
        Pulse = None
        Values = values }
      :: acc
    | SetField(name, v) ->
      match fields |> List.tryFind (fun f -> f.Name = name) with
      | None ->
        let available = fields |> List.map (fun f -> f.Name) |> String.concat ", "

        values,
        { Call = call
          Status = "unknown-field"
          Detail = sprintf "no field named \"%s\" – the module declares: %s" name available
          Pulse = None
          Values = values }
        :: acc
      | Some d ->
        if inSpace d.Space v then
          let next = Map.add name v values

          next,
          { Call = call
            Status = "ok"
            Detail = sprintf "%s ← %s" name v
            Pulse = Some name
            Values = next }
          :: acc
        else
          values,
          { Call = call
            Status = "decoder-rejected"
            Detail = sprintf "value \"%s\" is outside the declared space (%s)" v (spaceText d.Space)
            Pulse = None
            Values = values }
          :: acc

  List.fold step (initial, []) script |> snd |> List.rev

// ─── The page ────────────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Msg =
  | Advance
  | Reset

let private lastIx = List.length turns - 1

let private init (_flags: string) : int * Step<Msg, NoEffect> list = 0, []

let private update (msg: Msg) (step: int) : int * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Advance -> min lastIx (step + 1), []
  | Msg.Reset -> 0, []

let private muted (id: string) (text: string) : Node<Msg> =
  Fuaran.markdown id text |> Node.withRole StyleRole.Caption

// ── the declared control surface (a machine-readable field → space list) ──
let private controlSurface (current: Turn) : Node<Msg> =
  Exhibit.panelTree
    "how-surface"
    "The declared control surface"
    "What the agent reads before it touches anything: the fields this module declares an agent may set, each with the typed space it accepts. No screenshot, no guessing which knobs exist – the surface is data, addressed by name."
    [ Fuaran.tableWithColumns
        "how-table"
        [ TableColumn.text "field"
          TableColumn.text "declared space"
          TableColumn.text "value now"
          TableColumn.tonedPill "this turn" (Map [ "set", ToneVariant.Success ]) ToneVariant.Default ]
        { Defaults.table<Msg> with
            Headers =
              [ "field"; "declared space"; "value now"; "this turn" ]
              |> List.map TextSource.Literal
            Rows =
              [ for f in fields ->
                  [ TextSource.Literal f.Name
                    TextSource.Literal(spaceText f.Space)
                    TextSource.Literal(Map.find f.Name current.Values)
                    TextSource.Literal(if current.Pulse = Some f.Name then "set" else "") ] ] } ]

// ── the live module (real Fuaran nodes; the set field pulses) ──
let private moduleCard (current: Turn) (f: FieldDecl) : Node<Msg> =
  let baseNode =
    Fuaran.card
      ("how-fld-" + f.Name)
      { Defaults.card with
          Heading = Some(TextSource.Literal f.Name)
          Children = [ Fuaran.markdown ("how-fldv-" + f.Name) (sprintf "**%s**" (Map.find f.Name current.Values)) ] }
    |> Node.withExtraAttribute "data-ai-name" f.Name

  if current.Pulse = Some f.Name then
    { baseNode with
        Motion = Some Motion.PulseDuringLoad }
    |> Node.withTone ToneVariant.Success
  else
    baseNode

let private liveModule (current: Turn) : Node<Msg> =
  Exhibit.panelTree
    "how-module"
    "The module, right now"
    "The rollout console as it stands after the agent's turns so far – a real Fuaran tree, re-rendered each step. Each card carries a data-ai-name attribute: that is the address the agent set, and what lights up when it does."
    [ Fuaran.box
        "how-module-cards"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 12)
            Role = BoxRole.Group
            Children = [ for f in fields -> moduleCard current f ] } ]

// ── the agent's session (a scripted inspect → set-field walkthrough) ──
let private turnView (i: int) (t: Turn) : Node<Msg> =
  let tool, note =
    match t.Call with
    | Inspect -> "inspect", "reads the declared fields – structure, not pixels"
    | SetField(f, v) -> "set_field", sprintf "%s = %s" f v

  let head =
    Fuaran.box
      (sprintf "how-turn-head-%d" i)
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Children =
            [ Fuaran.badge (sprintf "how-tool-%d" i) { Label = TextSource.Literal tool }
              |> Node.withTone ToneVariant.Brand
              Fuaran.text (sprintf "how-turn-note-%d" i) note ] }

  match t.Status with
  | "inspected" ->
    Fuaran.box
      (sprintf "how-turn-%d" i)
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
          Role = BoxRole.Group
          Children = [ head; Fuaran.codeBlock (sprintf "how-turn-wire-%d" i) "json" t.Detail ] }
  | "ok" ->
    Fuaran.callout
      (sprintf "how-turn-%d" i)
      { Defaults.callout with
          Heading = Some(TextSource.Literal "✓ set")
          Body = TextSource.Literal t.Detail }
    |> Node.withTone ToneVariant.Success
  | status ->
    // decoder-rejected | unknown-field – the machine-readable refusal the
    // agent can read and self-correct from.
    Fuaran.box
      (sprintf "how-turn-%d" i)
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
          Role = BoxRole.Group
          Children =
            [ head
              Fuaran.callout
                (sprintf "how-refusal-%d" i)
                { Defaults.callout with
                    Heading = Some(TextSource.Literal status)
                    Body = TextSource.Literal t.Detail }
              |> Node.withTone ToneVariant.Critical ] }

let private session (step: int) : Node<Msg> =
  let button (id: string) make (label: string) (enabled: bool) (msg: Msg) : Node<Msg> =
    make
      id
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          Disabled = (if enabled then None else Some(Binding.Static(Some true)))
          OnClick = Action.dispatch msg }

  Exhibit.panelTree
    "how-session"
    "The agent's session"
    "A scripted sequence of the agent's turns – inspect the surface, then drive fields by name. Advance it a turn at a time: watch a good value land, an out-of-range value get refused with the space it broke, and an undeclared name get refused with the names that exist."
    [ Fuaran.box
        "how-controls"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
            Role = BoxRole.Group
            Children =
              [ button "how-advance" Fuaran.primaryButton "Advance a turn" (step < lastIx) Msg.Advance
                button "how-reset" Fuaran.secondaryButton "Reset" (step > 0) Msg.Reset
                muted "how-step-count" (sprintf "turn %d / %d" (step + 1) (lastIx + 1)) ] }
      Fuaran.box
        "how-turns"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
            Role = BoxRole.Group
            Children = List.truncate (step + 1) turns |> List.mapi turnView } ]

let private honestyNotes: string list =
  [ "The declared control surface is the point: a module says which fields an agent may set, each with a typed space. An agent reads that list and drives the fields by name – it never interprets a screenshot."
    "Every value here is checked against its declared space, exactly as the real contract does: in-space lands, out-of-space is refused with the range, an undeclared name is refused with the names that exist. A refusal is machine-readable – the agent can read it and correct itself."
    "Honest scope: this page's agent is a canned script so the shape is legible with zero egress – no key, no network. The live mechanism that lets a real agent read and drive a module's declared fields is a separately-shipped substrate wired into the hands-on tooling; here you are watching its shape, not a live agent."
    "The pulse is genuine: each live-module card carries a real data-ai-name attribute – the address the mechanism targets – and the set field lights up through the renderer's motion hook. Inspect the element and the machine-addressable name is right there." ]

let private view (step: int) : TreeView<Msg> =
  let current = List.item step turns

  Exhibit.frameTree
    "how"
    "Hand on the Wheel"
    (Exhibit.ledeTree
      "px-lede-how"
      "An agent shouldn't drive your interface by guessing at pixels. Here a module declares which of its fields an agent may set – by name, each with a typed space – and the agent reads that list, then turns the knobs directly. Good values land; bad ones are refused with the reason.")
    [ controlSurface current; liveModule current; session step ]
    (Exhibit.honestyTree "px-honesty-how" "A scripted view of a real mechanism" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, int, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
