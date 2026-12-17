module Fuaran.Showcase.DesignIndependence

// ============================================================================
//  Design independence, measured (Phase 3189): `#/demo/design-independence`.
//
//  The claim: a restyle from the Design Studio changes how the gallery looks and
//  nothing it is. This page measures it in four projections, again on every
//  design the shell applies:
//
//    1. The tree. The Drag the Points page and the Rosetta page, as the trees
//       their views build for the state below, encoded by the canonical wire
//       encoder (`CanonicalJson.encodeNode`) and hashed. The figure is a Drawing
//       whose paint is `var(--fuaran-...)` tokens, so it is in the tree too.
//    2. The state. The specimens' own state, written as canonical JSON here
//       (`Fuaran.Core.Canonical`, floats as their bit patterns) and hashed; and
//       the steps taken so far, replayed from the start under the new design,
//       must arrive at the same state.
//    3. The design. The applied recipe (`DesignRecipe.encode`) and the theme it
//       compiled to (`ResolvedTheme.encode`), hashed: these MUST change when the
//       design does, and only then.
//    4. The page. The browser's computed colours under `main`, through the shipped
//       WCAG derivation (`ContrastReadBack`, over `Fuaran.UI.StyleObserver`); the
//       applied theme's chart palette through `ChartPalette.validate`; and every
//       resource the page has loaded, from `performance`, against this origin.
//
//  The design arrives from the shell (`StudioDrawer.watchApplied`): the shell
//  announces each design it applies on the committed path, and this page never
//  restyles anything itself.
// ============================================================================

open System
open Fable.Core
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU
open Fuaran.UI.ColourDesigner

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson
module G = Fuaran.Showcase.Geometry
module R = Fuaran.Showcase.Rosetta
module X = Fuaran.Showcase.ExhibitPatterns

// ─── the specimens' state, and its canonical encoding ───────────────────────

/// The state this page drives: the seven points of Drag the Points, and the six
/// holes and the selected host tab of Rosetta.
type Specimens =
  { Points: G.Pt list
    Holes: R.Holes
    Lang: int }

let initialSpecimens: Specimens =
  { Points = G.initialPoints
    Holes = R.defaultHoles
    Lang = 0 }

/// A move on the specimens, as recorded for the replay.
[<RequireQualifiedAccess>]
type Move =
  | Points of G.Pt list
  | NudgeValueA
  | NextTab

let private hostCount = List.length R.hostNames

let applyMove (s: Specimens) (move: Move) : Specimens =
  match move with
  | Move.Points pts -> { s with Points = pts }
  | Move.NudgeValueA ->
    { s with
        Holes =
          { s.Holes with
              ValueA = s.Holes.ValueA + 1.0 } }
  | Move.NextTab ->
    { s with
        Lang = (s.Lang + 1) % hostCount }

let private bits (x: float) : JVal = JStr(G.bitsOf x)

/// The specimens' state as canonical JSON: members in ordinal order (the
/// writer sorts them), every float as its IEEE bit pattern, so two states are
/// one text exactly when they are one state.
let stateJson (s: Specimens) : string =
  let h = s.Holes

  JObj
    [ "points", JArr [ for x, y in s.Points -> JArr [ bits x; bits y ] ]
      "holes",
      JObj
        [ "labelA", JStr h.LabelA
          "valueA", bits h.ValueA
          "labelB", JStr h.LabelB
          "valueB", bits h.ValueB
          "labelC", JStr h.LabelC
          "valueC", bits h.ValueC ]
      "lang", JInt s.Lang ]
  |> Canonical.write Rendering.CrossHost

let stateHash (s: Specimens) : string = Hash.sha256Hex (stateJson s)

/// Projection 1: the two pages' trees for this state, as canonical wire.
let geometryWire (s: Specimens) : string =
  CJson.encodeNode (G.specimenTree s.Points)

let rosettaWire (s: Specimens) : string =
  CJson.encodeNode (R.specimenTree s.Holes s.Lang)

let wireHash (s: Specimens) : string =
  Hash.sha256Hex (geometryWire s + "\n" + rosettaWire s)

/// Projection 3: the design's two hashes.
let recipeHash (recipe: DesignRecipe) : string =
  Hash.sha256Hex (DesignRecipe.encode recipe)

let resolvedHash (resolved: ResolvedTheme) : string =
  Hash.sha256Hex (ResolvedTheme.encode resolved)

/// Replay `moves` (oldest first) from the start.
let replay (moves: Move list) : Specimens =
  List.fold applyMove initialSpecimens moves

// ─── projection 4: the page as the browser drew it ──────────────────────────

[<Emit("Array.from(performance.getEntriesByType('resource'), e => e.name)")>]
let private resourceNames () : string array = jsNative

[<Emit("location.origin")>]
let private pageOrigin () : string = jsNative

[<Emit("new URL($0, location.href).origin")>]
let private originOf (url: string) : string = jsNative

[<Emit("requestAnimationFrame(() => requestAnimationFrame(() => $0()))")>]
let private afterTwoFrames (callback: unit -> unit) : unit = jsNative

type Audit =
  { Checked: bool
    Breaches: string list
    PaletteFindings: string list
    Resources: int
    OffOrigin: string list }

let private emptyAudit =
  { Checked = false
    Breaches = []
    PaletteFindings = []
    Resources = 0
    OffOrigin = [] }

let private isBreach (flag: Fuaran.UI.StyleObserver.StyleFlag) : bool =
  match flag with
  | Fuaran.UI.StyleObserver.StyleFlag.ContrastBelowAA _
  | Fuaran.UI.StyleObserver.StyleFlag.InvisibleText _ -> true
  | _ -> false

let private audit (theme: Theme) : Audit =
  let names = resourceNames () |> List.ofArray
  let here = pageOrigin ()

  { Checked = true
    Breaches =
      ContrastReadBack.audit "main"
      |> List.filter (snd >> isBreach)
      |> List.map (fun (label, flag) -> sprintf "%s: %s" label (ContrastReadBack.flagText flag))
    PaletteFindings = ChartPalette.validate theme.Charts |> List.map ChartPalette.describe
    Resources = List.length names
    OffOrigin = names |> List.filter (fun n -> originOf n <> here) }

// ─── the page component ─────────────────────────────────────────────────────

/// One measured moment: what caused it, the design, and the four projections.
type Row =
  { Cause: string
    Recipe: string
    Resolved: string
    Wire: string
    State: string
    Replayed: bool }

type Model =
  { ScopeId: string
    Specimens: Specimens
    Moves: Move list
    Design: StudioDrawer.AppliedDesign option
    Rows: Row list
    Audit: Audit
    AuditGeneration: int }

[<RequireQualifiedAccess>]
type Msg =
  | DesignApplied of StudioDrawer.AppliedDesign
  | PointsMoved of G.Pt list
  | NudgeValueA
  | NextTab
  | Audited of generation: int * Audit
  | NoOp

[<RequireQualifiedAccess>]
type DiEffect = Audit of generation: int * theme: Theme

[<RequireQualifiedAccess>]
type private DiResource =
  | Handles of scopeId: string
  | Design

let private auditKind: EffectKind =
  { Id = "design-independence/audit"
    Shape = Call
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [ "audited" ] }

let private handlesKind: EffectKind =
  { Id = "design-independence/handles"
    Shape = Stream
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [ "handles" ] }

let private designKind: EffectKind =
  { Id = "design-independence/design"
    Shape = Stream
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [ "design" ] }

let private row (cause: string) (model: Model) : Row list =
  match model.Design with
  | None -> model.Rows
  | Some d ->
    { Cause = cause
      Recipe = recipeHash d.Recipe
      Resolved = resolvedHash d.Resolved
      Wire = wireHash model.Specimens
      State = stateHash model.Specimens
      Replayed = stateHash (replay (List.rev model.Moves)) = stateHash model.Specimens }
    :: model.Rows

let private move (mv: Move) (cause: string) (model: Model) : Model =
  let m =
    { model with
        Specimens = applyMove model.Specimens mv
        Moves = mv :: model.Moves }

  { m with Rows = row cause m }

let private auditStep (model: Model) : Model * Step<Msg, DiEffect> list =
  match model.Design with
  | Some d ->
    let g = model.AuditGeneration + 1
    { model with AuditGeneration = g }, [ Do(DiEffect.Audit(g, d.Theme)) ]
  | None -> model, []

let init (scopeId: string) : Model * Step<Msg, DiEffect> list =
  { ScopeId = scopeId
    Specimens = initialSpecimens
    Moves = []
    Design = None
    Rows = []
    Audit = emptyAudit
    AuditGeneration = 0 },
  []

let update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, DiEffect> list =
  match msg with
  | Msg.DesignApplied d ->
    let m = { model with Design = Some d }
    auditStep { m with Rows = row "design applied" m }
  | Msg.PointsMoved pts when pts <> model.Specimens.Points -> move (Move.Points pts) "a point dragged" model, []
  | Msg.PointsMoved _ -> model, []
  | Msg.NudgeValueA -> move Move.NudgeValueA "Metric A edited" model, []
  | Msg.NextTab -> move Move.NextTab "host tab selected" model, []
  | Msg.Audited(g, a) when g = model.AuditGeneration -> { model with Audit = a }, []
  | Msg.Audited _
  | Msg.NoOp -> model, []

let private handle (eff: DiEffect) : Handled<Msg> =
  match eff with
  | DiEffect.Audit(g, theme) ->
    { Invocation =
        { Kind = auditKind.Id
          Args = Some(string g)
          Destination = Local }
      Perform =
        fun _ -> Reply(fun deliver -> afterTwoFrames (fun () -> deliver "audited" (Msg.Audited(g, audit theme)))) }

let private startResource (_key: ResourceKey) (res: DiResource) : Started<Msg> =
  match res with
  | DiResource.Handles scopeId ->
    { Invocation =
        { Kind = handlesKind.Id
          Args = Some scopeId
          Destination = Local }
      Start =
        fun emit ->
          let inst = StateStore.forScope scopeId

          let unsub =
            inst.SubscribeKeys(G.handleKeySet, fun () -> emit "handles" (Msg.PointsMoved(G.readPointsFromStore inst)))

          { new IDisposable with
              member _.Dispose() = unsub () } }
  | DiResource.Design ->
    { Invocation =
        { Kind = designKind.Id
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          // The current design arrives while the resource is starting: hand it
          // on after the start returns, as every later one is.
          StudioDrawer.watchApplied (fun d -> JS.setTimeout (fun () -> emit "design" (Msg.DesignApplied d)) 0 |> ignore) }

let private resources (model: Model) : Map<ResourceKey, DiResource> =
  Map
    [ ResourceKey [ "handles"; model.ScopeId ], DiResource.Handles model.ScopeId
      ResourceKey [ "design" ], DiResource.Design ]

// ─── the view ───────────────────────────────────────────────────────────────

let private short (hash: string) : string =
  if hash.Length > 16 then
    hash.Substring(0, 16) + "…"
  else
    hash

let private fact (id: string) (label: string) (value: string) : Node<Msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }

let private verdict (id: string) (ok: bool) (text: string) : Node<Msg> =
  Fuaran.badge id { Label = TextSource.Literal text }
  |> Node.withTone (if ok then ToneVariant.Success else ToneVariant.Critical)

/// The page's three verdicts over every row measured so far: one tree per
/// state, one theme per recipe, and every replay at the state it replayed.
type Verdicts =
  { Trees: bool
    Themes: bool
    Replays: bool }

let private onePer (key: Row -> string) (value: Row -> string) (rows: Row list) : bool =
  rows
  |> List.groupBy key
  |> List.forall (fun (_, rs) -> rs |> List.map value |> List.distinct |> List.length = 1)

let verdicts (rows: Row list) : Verdicts =
  { Trees = onePer _.State _.Wire rows
    Themes = onePer _.Recipe _.Resolved rows
    Replays = rows |> List.forall _.Replayed }

let private lede =
  "Restyle the gallery from the Design Studio in the masthead – a preset, a face, a separation policy – and this page measures what changed. Four projections are taken again on every design the gallery applies: the trees two exhibits draw, their state, the design itself, and the page as the browser painted it. The design's own hashes move; the trees and the state do not."

let private claims: Exhibit.Claim list =
  [ Exhibit.Claim.Verified
      "The trees are the Drag the Points and Rosetta pages' own views, built for the state on this page and encoded by the canonical wire encoder the gallery ships; the figure is a Drawing whose paint is var(--fuaran-…) tokens, so a restyle that reached the tree would change these bytes."
    Exhibit.Claim.Verified
      "The state hash is over a canonical encoding of the specimens' state written for this page (every float as its bit pattern), and the moves taken so far are replayed from the start under each new design."
    Exhibit.Claim.Verified
      "The recipe and resolved-theme hashes are over the Studio's own canonical encodings of the design the gallery applied, announced by the shell on its committed path."
    Exhibit.Claim.Verified
      "The contrast audit reads the browser's computed colours under the page's main region through the shipped StyleObserver derivation, and the request count is the browser's own resource timing list."
    Exhibit.Claim.Limit
      "The trees measured are the two pages' views as built here, not read back from the pages while they are open; their own pages draw the same view functions."
    Exhibit.Claim.Limit
      "A design is measured when the gallery commits it (a preset, an import, a revert, or a pause after a slider drag), not on every frame of a drag." ]

let view (model: Model) : TreeView<Msg> =
  let s = model.Specimens
  let pts = Array.ofList s.Points
  let circle = G.circleThrough pts.[0] pts.[1] pts.[2]
  let side = circle |> Option.bind (G.sideOf pts.[3])
  let rows = model.Rows

  let geometryHash = Hash.sha256Hex (geometryWire s)
  let rosettaHash = Hash.sha256Hex (rosettaWire s)
  let held = verdicts rows
  let treesHold = held.Trees
  let themesHold = held.Themes
  let replayHolds = held.Replays
  let designs = rows |> List.map _.Recipe |> List.distinct |> List.length

  let specimens =
    X.region
      "di-specimens"
      "The specimens"
      "Drag D across the circle: the figure is the Drag the Points page's own Drawing, and its paint is theme tokens. Under it, the one rendered app from Rosetta."
      [ G.figure s.Points |> Node.mapMsg (fun _ -> Msg.NoOp)
        Fuaran.text "di-side" ("D is " + G.sideWord side + " the circle through A, B and C.")
        R.exemplarTree s.Holes |> Node.mapMsg (fun _ -> Msg.NoOp) ]

  let bench =
    [ Exhibit.sectionTree
        "di-act"
        "Act on the specimens"
        [ Exhibit.proseTree
            "di-act-note"
            "Each move is recorded, so it can be replayed from the start under every design that follows."
          Fuaran.secondaryButton
            "di-nudge"
            { Defaults.button with
                Label = TextSource.Literal "Add 1 to Rosetta's Metric A"
                OnClick = Action.dispatch Msg.NudgeValueA }
          Fuaran.secondaryButton
            "di-next-tab"
            { Defaults.button with
                Label = TextSource.Literal(sprintf "Select the next host tab (now %s)" (List.item s.Lang R.hostNames))
                OnClick = Action.dispatch Msg.NextTab } ]
      Exhibit.sectionTree
        "di-restyle"
        "Restyle the gallery"
        [ Exhibit.proseTree
            "di-restyle-note"
            "Open **Design Studio** in the masthead and pick a preset, change the faces or the separation policy. Each design the gallery commits adds a row below. For one tree drawn by five whole design systems at once, see [Infinite Skins](#/demo/infinite-skins)." ] ]

  let treeRegion =
    X.region
      "di-p1"
      "1 · The tree"
      "SHA-256 of each page's canonical wire for the state on this page."
      [ fact "di-p1-geometry" "Drag the Points page" (short geometryHash)
        fact "di-p1-rosetta" "Rosetta page" (short rosettaHash)
        verdict
          "di-p1-verdict"
          treesHold
          (if treesHold then
             sprintf "One tree per state, over %d design(s)" designs
           else
             "A state drew two trees") ]

  let stateRegion =
    X.region
      "di-p2"
      "2 · The state"
      "SHA-256 of the specimens' state, and the moves replayed under each design."
      [ fact "di-p2-state" "State" (short (stateHash s))
        fact "di-p2-moves" "Moves recorded" (string (List.length model.Moves))
        verdict
          "di-p2-verdict"
          replayHolds
          (if replayHolds then
             "Every replay reached the same state"
           else
             "A replay reached another state") ]

  let designRegion =
    let recipe, resolved =
      match model.Design with
      | Some d -> short (recipeHash d.Recipe), short (resolvedHash d.Resolved)
      | None -> "waiting for the gallery's design", "–"

    X.region
      "di-p3"
      "3 · The design"
      "SHA-256 of the applied recipe and of the theme it compiled to. These move with the design."
      [ fact "di-p3-recipe" "Recipe" recipe
        fact "di-p3-resolved" "Resolved theme" resolved
        verdict
          "di-p3-verdict"
          themesHold
          (if themesHold then
             sprintf "%d design(s), one theme each" designs
           else
             "One recipe compiled to two themes") ]

  let pageRegion =
    let a = model.Audit

    X.region
      "di-p4"
      "4 · The page"
      "The browser's computed colours under the main region, the theme's chart palette, and every request the page has made."
      [ if a.Checked then
          fact "di-p4-breaches" "WCAG contrast breaches" (string (List.length a.Breaches))
          fact "di-p4-palette" "Chart palette findings" (string (List.length a.PaletteFindings))
          fact "di-p4-requests" "Requests / off this origin" (sprintf "%d / %d" a.Resources (List.length a.OffOrigin))

          verdict
            "di-p4-verdict"
            (List.isEmpty a.Breaches && List.isEmpty a.OffOrigin)
            (if List.isEmpty a.Breaches && List.isEmpty a.OffOrigin then
               "No breach, nothing off this origin"
             else
               "See the findings below")

          if
            not (
              List.isEmpty a.Breaches
              && List.isEmpty a.PaletteFindings
              && List.isEmpty a.OffOrigin
            )
          then
            Exhibit.pointsTree "di-p4-findings" (a.Breaches @ a.PaletteFindings @ a.OffOrigin)
        else
          Fuaran.text "di-p4-waiting" "Measured once the gallery's design is applied." ]

  let log =
    X.evidenceLedger
      "di-log"
      "Every design and every move, measured"
      "Newest first. A design row changes the last two columns and no other; a move changes the tree and the state and leaves the design."
      [ Fuaran.table
          "di-log-table"
          { Defaults.table with
              Headers =
                [ TextSource.Literal "Cause"
                  TextSource.Literal "Recipe"
                  TextSource.Literal "Resolved"
                  TextSource.Literal "Tree"
                  TextSource.Literal "State" ]
              Rows =
                [ for r in List.truncate 12 rows ->
                    [ TextSource.Literal r.Cause
                      TextSource.Literal(short r.Recipe)
                      TextSource.Literal(short r.Resolved)
                      TextSource.Literal(short r.Wire)
                      TextSource.Literal(short r.State) ] ] }
        |> Exhibit.part "table table-compact"
        Exhibit.wireDrawerTree
          "di-wire"
          "The Drag the Points page, as the canonical bytes hashed above"
          (geometryWire s) ]

  Exhibit.shellTree
    "design-independence"
    "Design Independence, Measured"
    lede
    [ X.interactiveWorkbench "di-bench" specimens bench
      X.comparativePlate "di-projections" [ treeRegion; stateRegion; designRegion; pageRegion ]
      log ]
    claims
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, DiEffect, DiResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = resources
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase handle startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
