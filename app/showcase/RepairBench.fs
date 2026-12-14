module Fuaran.Showcase.RepairBench

// ============================================================================
//  The Repair Bench — deliberate, audited repair of malformed canonical JSON
//  (WIRE_FORMAT §28). Pillar: "the machine can see the UI".
//
//  Claims the reader can check directly on screen:
//
//   * STRICT BY DEFAULT. `Fuaran.UI.Ops.JsonDecode.decodeNodeObjWithOutcome`
//     under `DecodePolicy.admitAll` (`Recovery.Off`) refuses every malformed
//     emission with its exact `DecodeErrorCode` and offset message — zero
//     silent fixups, zero guesswork.
//   * OPT-IN, AUDITED REPAIR. `Fuaran.UI.Ops.JsonDecode.repair` applies a
//     closed, versioned catalogue (`Repair.CatalogueVersion = 2`) covering
//     bracket-structure defects only (`implied-node-close`,
//     `over-close-unique`, `wrong-type-close`), names every rule applied in
//     order, and hands the repaired text back to the strict decoder before
//     rendering or re-encoding canonically.
//   * FAILS CLOSED ON AMBIGUITY & NON-BRACKET DEFECTS. When two surplus-closer
//     deletions or two wrong-type-close readings both yield valid documents,
//     `repair` refuses by name (`over-close-ambiguous`,
//     `wrong-type-close-ambiguous`) rather than guessing field ownership.
//     Markdown fences, trailing commas, and other non-bracket defects are
//     refused as `not-in-catalogue`.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.KindPolicy
open Fuaran.UI.MVU

module Decode = Fuaran.UI.Ops.JsonDecode
module Repair = Fuaran.UI.Ops.Repair
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── curated malformed-JSON presets ──────────────────────────────────────────

type Preset =
  { Id: string
    Label: string
    Category: string
    Summary: string
    Payload: string }

let presets: Preset list =
  [ { Id = "implied-bracket"
      Label = "Dropped } before ]"
      Category = "Repairable · implied-node-close"
      Summary =
        "The second Metric inside children[] closed its Static value and kind, stopping one brace short before ]. The catalogue inserts the single owed node closer."
      Payload =
        "{\"id\":\"rb-pulse\",\"kind\":{\"$type\":\"Box\",\"role\":\"Card\",\"heading\":\"Service pulse\",\"layout\":{\"$type\":\"Flex\",\"direction\":\"Horizontal\",\"wrap\":true},\"children\":[{\"id\":\"rb-m1\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Uptime %\",\"value\":{\"$type\":\"Static\",\"value\":99.98},\"tone\":\"Success\"}},{\"id\":\"rb-m2\",\"kind\":{\"$type\":\"Metric\",\"label\":\"P99 latency (ms)\",\"value\":{\"$type\":\"Static\",\"value\":42},\"tone\":\"Info\"}]}}" }
    { Id = "implied-comma"
      Label = "Dropped } before ,"
      Category = "Repairable · implied-node-close"
      Summary =
        "Between two siblings in children[], the first node wrapper missed its closing brace before ,{\"id\":...}. The separator signature closes the owed wrapper deterministically."
      Payload =
        "{\"id\":\"rb-status\",\"kind\":{\"$type\":\"Box\",\"role\":\"Card\",\"heading\":\"Release check\",\"layout\":{\"$type\":\"Auto\"},\"children\":[{\"id\":\"rb-m1\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Checks passed\",\"value\":{\"$type\":\"Static\",\"value\":48},\"tone\":\"Success\"},{\"id\":\"rb-note\",\"kind\":{\"$type\":\"Callout\",\"tone\":\"Info\",\"heading\":\"Ready\",\"body\":\"All release gates green.\"}}]}}" }
    { Id = "over-close-unique"
      Label = "Surplus } (unique match)"
      Category = "Repairable · over-close-unique"
      Summary =
        "One surplus closing brace (}}}} where }}} was owed) at a children[] boundary. Bounded deletion enumerates every candidate and accepts only because exactly one decodes clean."
      Payload =
        "{\"id\":\"rb-budget\",\"kind\":{\"$type\":\"Box\",\"role\":\"Card\",\"heading\":\"Quarter snapshot\",\"layout\":{\"$type\":\"Flex\",\"direction\":\"Horizontal\",\"wrap\":true},\"children\":[{\"id\":\"rb-rev\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Revenue\",\"value\":{\"$type\":\"Static\",\"value\":1420}}}},{\"id\":\"rb-cost\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Cost\",\"value\":{\"$type\":\"Static\",\"value\":870}}}]}}" }
    { Id = "wrong-type-close"
      Label = "Wrong } for children[]"
      Category = "Repairable · wrong-type-close"
      Summary =
        "An inner Box dropped the ] closing its children[] array so a } met the array instead. The two owed readings converge on one unique document."
      Payload =
        "{\"id\":\"rb-outer\",\"kind\":{\"$type\":\"Box\",\"role\":\"Group\",\"layout\":{\"$type\":\"Auto\"},\"children\":[{\"id\":\"rb-inner\",\"kind\":{\"$type\":\"Box\",\"role\":\"Card\",\"heading\":\"Orders\",\"layout\":{\"$type\":\"Auto\"},\"children\":[{\"id\":\"rb-ord\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Active orders\",\"value\":{\"$type\":\"Static\",\"value\":37}}}}},{\"id\":\"rb-msg\",\"kind\":{\"$type\":\"Callout\",\"tone\":\"Success\",\"heading\":\"Queue clear\",\"body\":\"Zero backlog across workers.\"}}]}}" }
    { Id = "composed-eof"
      Label = "Wrong } + short EOF"
      Category = "Repairable · 2 rules composed"
      Summary =
        "Both defects together: children[] lost its ] to a } AND the root node stopped one brace short at EOF. wrong-type-close composes with implied-node-close in order — the only stated composition in catalogue v2."
      Payload =
        "{\"id\":\"rb-eof\",\"kind\":{\"$type\":\"Box\",\"role\":\"Card\",\"heading\":\"Daily revenue\",\"layout\":{\"$type\":\"Auto\"},\"children\":[{\"id\":\"rb-m1\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Revenue\",\"value\":{\"$type\":\"Static\",\"value\":1420}}}}" }
    { Id = "over-close-ambiguous"
      Label = "Ambiguous surplus } (refused)"
      Category = "Refused · over-close-ambiguous"
      Summary =
        "One surplus } where two distinct deletions both decode clean: one attaches tone and subtext to the Metric, the other leaves them on the outer Node wrapper. Rather than guess ownership, repair refuses by name."
      Payload =
        "{\"id\":\"rb-amb\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Revenue\",\"value\":{\"$type\":\"Static\",\"value\":1420}},\"tone\":\"Success\",\"subtext\":\"Q3\"}}" }
    { Id = "wrong-type-ambiguous"
      Label = "Ambiguous } ownership (refused)"
      Category = "Refused · wrong-type-close-ambiguous"
      Summary =
        "Members follow a } that met children[]: inserting ] assigns role to the root Node, while replacing } assigns role to the Box spec. Two distinct documents survive, so repair refuses."
      Payload =
        "{\"id\":\"rb-wt-amb\",\"kind\":{\"$type\":\"Box\",\"layout\":{\"$type\":\"Auto\"},\"children\":[{\"id\":\"rb-m1\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Revenue\",\"value\":{\"$type\":\"Static\",\"value\":1420}}}},\"role\":\"Card\"}" }
    { Id = "not-in-catalogue"
      Label = "Markdown fence & trailing comma (refused)"
      Category = "Refused · not-in-catalogue"
      Summary =
        "Real LLM formatting mistakes outside the bracket-only catalogue: a markdown code fence and a trailing comma. Repair never strips prose or invents/edits tokens, so this stays a visible refusal."
      Payload =
        "```json\n{\"id\":\"rb-fence\",\"kind\":{\"$type\":\"Metric\",\"label\":\"Revenue\",\"value\":{\"$type\":\"Static\",\"value\":1420},}}\n```" } ]

let presetById (id: string) : Preset option =
  presets |> List.tryFind (fun p -> p.Id = id)

// ─── pure evaluation against shipped JsonDecode + Repair ─────────────────────

[<RequireQualifiedAccess>]
type StrictVerdict =
  | Accepted of Node: Node<obj> * CanonicalWire: string
  | Refused of Error: Decode.DecodeError

[<RequireQualifiedAccess>]
type RepairVerdict =
  | RepairedAndDecoded of RepairedText: string * Applied: string list * Node: Node<obj> * CanonicalWire: string
  | RepairedButSchemaRefused of RepairedText: string * Applied: string list * SchemaError: Decode.DecodeError
  | NotRepairable of Reason: string

type BenchResult =
  { Input: string
    CatalogueVersion: int
    Strict: StrictVerdict
    Repaired: RepairVerdict }

let describeRepairId (id: string) : string =
  if id = Repair.RepairId.ImpliedNodeClose then
    "Inserted owed closing brace(s) at a children[] / cases[] boundary or clean EOF."
  elif id = Repair.RepairId.OverCloseUnique then
    "Deleted 1–2 surplus closing brackets after proving exactly one distinct candidate decodes clean."
  elif id = Repair.RepairId.WrongTypeClose then
    "Resolved a } that met a children[] / cases[] array because all surviving readings agreed on one document."
  else
    "Applied catalogue repair rule."

let describeRefusal (reason: string) : string =
  if reason = Repair.Refusal.OverCloseAmbiguous then
    "Two or more distinct surplus-closer deletions decode clean, assigning trailing members to different owners. Refused rather than guessed."
  elif reason = Repair.Refusal.OverCloseNoCleanCandidate then
    "Over-closed by 1–2 brackets, but no deletion produces a document that passes strict schema decoding."
  elif reason = Repair.Refusal.OverCloseBounds then
    "Over-closed document exceeded the bounded enumeration ceiling (length, closer count, deletion sets, or distinct candidates)."
  elif reason = Repair.Refusal.WrongTypeCloseAmbiguous then
    "The insert-] and replace-} readings yield two distinct documents with different field ownership. Refused rather than guessed."
  elif reason = Repair.Refusal.WrongTypeCloseNoCandidate then
    "A } met children[] / cases[], but an independent defect prevented any reading from parsing."
  elif reason = Repair.Refusal.LimitExceeded then
    "Input breached a wire resource limit (depth, length, or size); resource limits are never repaired."
  elif reason = Repair.Refusal.NotInCatalogue then
    "No rule in the closed bracket-structure catalogue applies (e.g. markdown fence, trailing comma, truncated string, or defect outside children[] / cases[])."
  else
    "Not repairable under the closed repair catalogue."

/// Run both the strict default decoder (`Recovery.Off`) and deliberate audited
/// repair (`JsonDecode.repair` followed by strict `JsonDecode.decodeNodeObj`).
let evaluate (input: string) : BenchResult =
  let strictOutcome = Decode.decodeNodeObjWithOutcome DecodePolicy.admitAll input

  let strictVerdict =
    match strictOutcome.Result with
    | Ok node -> StrictVerdict.Accepted(node, CJson.encodeNode node)
    | Error err -> StrictVerdict.Refused err

  let repairVerdict =
    match Decode.repair input with
    | Repair.RepairOutcome.NotRepairable reason -> RepairVerdict.NotRepairable reason
    | Repair.RepairOutcome.Repaired(repairedText, applied) ->
      match Decode.decodeNodeObj repairedText with
      | Ok node -> RepairVerdict.RepairedAndDecoded(repairedText, applied, node, CJson.encodeNode node)
      | Error schemaErr -> RepairVerdict.RepairedButSchemaRefused(repairedText, applied, schemaErr)

  { Input = input
    CatalogueVersion = Repair.CatalogueVersion
    Strict = strictVerdict
    Repaired = repairVerdict }

// ─── pure Fuaran.UI composition helpers ──────────────────────────────────────

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCard (id: string) (heading: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private uiButton
  (id: string)
  (label: string)
  (ctor: string -> ButtonSpec<'msg> -> Node<'msg>)
  (msg: 'msg)
  : Node<'msg> =
  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

let private uiBadge (id: string) (label: string) (tone: ToneVariant) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiFact (id: string) (label: string) (value: string) (tone: ToneVariant) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> Node.withTone tone
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

let private uiCallout (id: string) (tone: ToneVariant) (heading: string) (body: string) : Node<'msg> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private uiTable (id: string) (headers: string list) (rows: string list list) : Node<'msg> =
  Fuaran.table
    id
    { Defaults.table<'msg> with
        Headers = headers |> List.map TextSource.Literal
        Rows = rows |> List.map (List.map TextSource.Literal) }

// ─── side-by-side comparison tree (pure Fuaran.UI) ───────────────────────────

let private appliedTable (id: string) (applied: string list) : Node<'msg> =
  let rows =
    if List.isEmpty applied then
      [ [ "—"; "(none)"; "Input already parses cleanly; repair is the identity." ] ]
    else
      applied
      |> List.mapi (fun idx ruleId -> [ string (idx + 1); ruleId; describeRepairId ruleId ])

  uiTable id [ "Step"; "RepairId"; "Action taken" ] rows

/// Build the side-by-side comparison `Fuaran.UI` tree for `result`:
/// left card = Strict default (`Recovery.Off`);
/// right card = Audited deliberate repair (`JsonDecode.repair` + strict re-decode).
let comparisonTree (result: BenchResult) : Node<unit> =
  let strictCard =
    match result.Strict with
    | StrictVerdict.Accepted(_, wire) ->
      uiCard
        "rb-strict-card"
        "1 · Strict default (Recovery.Off)"
        [ uiRow
            "rb-strict-badges"
            8
            [ uiBadge "rb-strict-mode" "Recovery.Off" ToneVariant.Info
              uiBadge "rb-strict-status" "ACCEPTED" ToneVariant.Success ]
          uiRow
            "rb-strict-facts"
            12
            [ uiFact "rb-strict-code" "DecodeErrorCode" "none (valid)" ToneVariant.Success true
              uiFact "rb-strict-bytes" "Canonical wire" (sprintf "%d chars" wire.Length) ToneVariant.Default false ]
          uiCallout
            "rb-strict-msg"
            ToneVariant.Success
            "Accepted without repair"
            "The input already parsed strictly under DecodePolicy.admitAll (Recovery.Off)." ]
    | StrictVerdict.Refused err ->
      let detail =
        match err.ExpectedShape with
        | Some shape -> sprintf "%s (expected: %s)" err.Message shape
        | None -> err.Message

      uiCard
        "rb-strict-card"
        "1 · Strict default (Recovery.Off)"
        [ uiRow
            "rb-strict-badges"
            8
            [ uiBadge "rb-strict-mode" "Recovery.Off" ToneVariant.Info
              uiBadge "rb-strict-status" "REFUSED" ToneVariant.Critical ]
          uiRow
            "rb-strict-facts"
            12
            [ uiFact "rb-strict-code" "DecodeErrorCode" err.Code ToneVariant.Critical true
              uiFact "rb-strict-path" "Path" err.Path ToneVariant.Default false ]
          uiCallout "rb-strict-msg" ToneVariant.Critical (sprintf "%s at %s" err.Code err.Path) detail ]

  let catFact =
    uiFact "rb-repair-cat" "CatalogueVersion" (sprintf "v%d" result.CatalogueVersion) ToneVariant.Brand true

  let repairCard =
    match result.Repaired with
    | RepairVerdict.RepairedAndDecoded(_, applied, _, canonicalWire) ->
      let badgeLabel, badgeVar, heading, summary =
        if List.isEmpty applied then
          "IDENTITY (NO-OP)",
          ToneVariant.Info,
          "Already well-formed",
          "JsonDecode.repair returned the input unchanged with 0 rules applied."
        else
          "REPAIRED & DECODED",
          ToneVariant.Success,
          sprintf "Recovered via %d catalogue rule(s)" applied.Length,
          "Repaired text passed strict JsonDecode.decodeNodeObj and re-encoded to canonical wire bytes."

      uiCard
        "rb-repair-card"
        "2 · Audited repair (JsonDecode.repair)"
        [ uiRow
            "rb-repair-badges"
            8
            [ uiBadge "rb-repair-status" badgeLabel badgeVar
              uiBadge "rb-repair-ver" (sprintf "Catalogue v%d" result.CatalogueVersion) ToneVariant.Brand ]
          uiRow
            "rb-repair-facts"
            12
            [ catFact
              uiFact "rb-repair-count" "Applied rules" (string applied.Length) ToneVariant.Success true ]
          uiCallout "rb-repair-msg" ToneVariant.Success heading summary
          appliedTable "rb-applied-table" applied
          Fuaran.heading
            "rb-canon-heading"
            { Defaults.heading with
                Level = 4
                Text = TextSource.Literal "Canonical re-encoded wire JSON" }
          Fuaran.codeBlock "rb-canon-code" "json" canonicalWire ]
    | RepairVerdict.RepairedButSchemaRefused(_, applied, schemaErr) ->
      uiCard
        "rb-repair-card"
        "2 · Audited repair (JsonDecode.repair)"
        [ uiRow
            "rb-repair-badges"
            8
            [ uiBadge "rb-repair-status" "SCHEMA REFUSED" ToneVariant.Warning
              uiBadge "rb-repair-ver" (sprintf "Catalogue v%d" result.CatalogueVersion) ToneVariant.Brand ]
          uiRow
            "rb-repair-facts"
            12
            [ catFact
              uiFact "rb-repair-schema-code" "Post-repair decode" schemaErr.Code ToneVariant.Warning true ]
          uiCallout
            "rb-repair-msg"
            ToneVariant.Warning
            (sprintf "Syntax repaired, then refused: %s at %s" schemaErr.Code schemaErr.Path)
            (sprintf
              "Repair never bypasses schema validation. Strict decode still refused the repaired JSON: %s"
              schemaErr.Message)
          appliedTable "rb-applied-table" applied ]
    | RepairVerdict.NotRepairable reason ->
      uiCard
        "rb-repair-card"
        "2 · Audited repair (JsonDecode.repair)"
        [ uiRow
            "rb-repair-badges"
            8
            [ uiBadge "rb-repair-status" "NOT REPAIRABLE" ToneVariant.Critical
              uiBadge "rb-repair-ver" (sprintf "Catalogue v%d" result.CatalogueVersion) ToneVariant.Brand ]
          uiRow
            "rb-repair-facts"
            12
            [ catFact
              uiFact "rb-repair-refusal" "Typed Refusal" reason ToneVariant.Critical true ]
          uiCallout "rb-repair-msg" ToneVariant.Critical (sprintf "Refused: %s" reason) (describeRefusal reason) ]

  Fuaran.box
    "rb-compare-grid"
    { Defaults.box with
        Layout = BoxLayout.Grid(2, Some "repeat(auto-fit, minmax(20rem, 1fr))", Some 16)
        Role = BoxRole.Group
        Children = [ strictCard; repairCard ] }

let private catalogueReferenceTree: Node<unit> =
  let rows =
    Repair.RepairId.catalogue
    |> List.mapi (fun i ruleId -> [ string (i + 1); ruleId; describeRepairId ruleId ])

  uiStack
    "rb-cat-ref"
    10
    [ uiRow
        "rb-cat-facts"
        12
        [ uiFact "rb-cat-ver" "CatalogueVersion" (string Repair.CatalogueVersion) ToneVariant.Brand true
          uiFact "rb-cat-rules" "Closed rules" (string Repair.RepairId.catalogue.Length) ToneVariant.Info false
          uiFact
            "rb-cat-ceiling"
            "Over-close length ceiling"
            (sprintf "%d UTF-16 units" Repair.MaxOverCloseLength)
            ToneVariant.Default
            false ]
      uiTable "rb-cat-table" [ "Order"; "RepairId"; "Bounded rule & fail-closed gate" ] rows ]

// ─── interactive showcase view (100% pure Fuaran.UI) ─────────────────────────

type private Model = { SelectedId: string; Input: string }

[<RequireQualifiedAccess>]
type private Msg =
  | SelectPreset of string
  | SetInput of string
  | ResetPreset
  | AdoptCanonical of string
  | NoOp

let private firstPreset = presets.Head

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { SelectedId = firstPreset.Id
    Input = firstPreset.Payload },
  []

let private activePresetOf (model: Model) : Preset =
  presetById model.SelectedId |> Option.defaultValue firstPreset

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SelectPreset id ->
    match presetById id with
    | Some p -> { SelectedId = p.Id; Input = p.Payload }, []
    | None -> model, []
  | Msg.SetInput text -> { model with Input = text }, []
  | Msg.ResetPreset ->
    { model with
        Input = (activePresetOf model).Payload },
    []
  | Msg.AdoptCanonical wire -> { model with Input = wire }, []
  | Msg.NoOp -> model, []

let private view (model: Model) : TreeView<Msg> =
  let activePreset = activePresetOf model
  let result = evaluate model.Input
  let compareNode = comparisonTree result

  let presetButtons =
    presets
    |> List.map (fun p ->
      let variant =
        if p.Id = model.SelectedId then
          Fuaran.primaryButton
        elif p.Category.StartsWith "Refused" then
          Fuaran.tertiaryButton
        else
          Fuaran.secondaryButton

      uiButton ("rb-preset-" + p.Id) p.Label variant (Msg.SelectPreset p.Id))

  let canonicalAdoptRow =
    match result.Repaired with
    | RepairVerdict.RepairedAndDecoded(_, applied, _, canonicalWire) when not applied.IsEmpty ->
      [ uiRow
          "rb-adopt-row"
          8
          [ uiButton
              "rb-adopt-canon"
              "Load canonical output as input (test idempotence)"
              Fuaran.secondaryButton
              (Msg.AdoptCanonical canonicalWire) ] ]
    | _ -> []

  let editorForm: Node<Msg> =
    Fuaran.form
      "rb-editor-form"
      { Defaults.form<Msg> with
          SubmitLabel = TextSource.Literal "Reset to selected preset"
          OnSubmit = Action.dispatch Msg.ResetPreset
          Fields =
            [ { Defaults.formField<Msg> with
                  Id = "rb-json-input"
                  Label = TextSource.Literal "Malformed or canonical wire JSON"
                  Help =
                    Some(
                      TextSource.Literal
                        "Edit live to test any bracket defect, ambiguity, or non-JSON syntax. Both strict decode and deliberate repair re-run on every edit."
                    )
                  Kind =
                    FormFieldKind.textAreaControl (
                      Binding.Static(Some model.Input),
                      6,
                      fun text -> Action.dispatch (Msg.SetInput text)
                    ) } ] }

  let inputPanel =
    Exhibit.panelTree
      "rb-input-panel"
      "Choose a malformed emission — or type your own"
      "Every preset is a real malformed wire payload exercising a distinct rule or typed refusal in Fuaran.UI.Ops.Repair."
      ([ uiRow "rb-presets-row" 8 presetButtons
         uiCallout "rb-preset-story" ToneVariant.Info activePreset.Category activePreset.Summary
         editorForm ]
       @ canonicalAdoptRow)

  let comparePanel =
    Exhibit.panelTree
      "rb-compare-panel"
      "Strict default vs. audited deliberate repair"
      "Left: the default decoder (Recovery.Off). Right: explicit JsonDecode.repair followed by strict JsonDecode.decodeNodeObj."
      [ compareNode |> Node.mapMsg (fun () -> Msg.NoOp) ]

  let previewContent: Node<Msg> =
    match result.Repaired with
    | RepairVerdict.RepairedAndDecoded(_, _, recoveredNode, _) -> recoveredNode |> Node.mapMsg (fun _ -> Msg.NoOp)
    | RepairVerdict.RepairedButSchemaRefused(_, _, schemaErr) ->
      uiCallout
        "rb-preview-schema-refused"
        ToneVariant.Warning
        "No preview rendered — schema decode refused"
        (sprintf
          "Bracket repair succeeded, but strict schema validation refused the tree (%s at %s), so nothing reached the renderer."
          schemaErr.Code
          schemaErr.Path)
    | RepairVerdict.NotRepairable reason ->
      uiCallout
        "rb-preview-not-repairable"
        ToneVariant.Subdued
        "No preview rendered — refused by catalogue"
        (sprintf
          "JsonDecode.repair declined with %s. Refused payloads never become a Fuaran.UI node and never reach the renderer."
          reason)

  let previewPanel =
    Exhibit.panelTree
      "rb-preview-panel"
      "Live rendered preview of the recovered node"
      "Drawn as a child of this page's own tree from the strictly decoded post-repair Node — never from raw or unchecked JSON."
      [ previewContent ]

  let cataloguePanel =
    Exhibit.panelTree
      "rb-catalogue-panel"
      "The closed repair catalogue (WIRE_FORMAT §28)"
      "Every admissible repair has a stable RepairId, a bounded gate, and a fail-closed refusal token."
      [ catalogueReferenceTree |> Node.mapMsg (fun () -> Msg.NoOp) ]

  let drawerLabel, drawerWire =
    match result.Repaired with
    | RepairVerdict.RepairedAndDecoded(_, _, _, canonicalWire) ->
      "Canonical re-encoded wire JSON of the recovered node", canonicalWire
    | _ -> "The comparison panel itself, as canonical wire JSON", CJson.encodeNode compareNode

  Exhibit.shellTree
    "repair-bench"
    "The Repair Bench"
    "Fuaran's wire decoder is strict by default (Recovery.Off): malformed JSON is refused with a typed DecodeErrorCode rather than silently patched. When a caller explicitly invokes JsonDecode.repair, a small, closed, versioned catalogue fixes measured bracket-structure defects deterministically — citing every RepairId applied — and refuses ambiguous or out-of-catalogue inputs by name."
    [ inputPanel
      comparePanel
      previewPanel
      cataloguePanel
      Exhibit.wireDrawerTree "rb-wire" drawerLabel drawerWire ]
    [ Exhibit.Claim.Verified
        "Strict decoding runs the shipped Fuaran.UI.Ops.JsonDecode.decodeNodeObjWithOutcome under DecodePolicy.admitAll (Recovery.Off) and displays its verbatim DecodeErrorCode, path, and message."
      Exhibit.Claim.Verified
        "Deliberate repair runs the shipped Fuaran.UI.Ops.JsonDecode.repair (catalogue v2), lists every applied RepairId in order, strictly re-decodes the repaired text, draws the live Node inside this page's tree, and re-encodes it via CanonicalJson.encodeNode."
      Exhibit.Claim.Verified
        "Ambiguous over-closures (over-close-ambiguous), ambiguous wrong-type closers (wrong-type-close-ambiguous), and non-bracket defects such as markdown fences or trailing commas (not-in-catalogue) are refused by name rather than guessed."
      Exhibit.Claim.Verified
        "Every preset button, editable textarea, verdict callout, applied-rules table, and code block on this page is rendered as a typed Fuaran.UI node through Fuaran.UI.Renderer."
      Exhibit.Claim.Limit
        "The catalogue repairs closing-bracket structure only: it never strips markdown fences, removes trailing commas, invents keys, or coerces values, so non-bracket defects stay visible errors."
      Exhibit.Claim.Limit
        "All decoding and repair run locally in your browser with zero network egress and no model call; edits stay in this tab's state." ]
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
