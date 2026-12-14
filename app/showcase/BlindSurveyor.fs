module Fuaran.Showcase.BlindSurveyor

// ============================================================================
//  The Blind Surveyor – layout is read, not looked at. Pillar: "the machine can
//  see the UI".
//
//  A four-tile dashboard renders inside a viewport rig (a width slider). Beside
//  it, a layout ledger shows each tracked node's DECLARED layout (the typed
//  fields from the tree – cols, min track, wrap) against its OBSERVED geometry
//  (scroll/client width + the shipped LayoutObserver's real `OverflowHorizontal`
//  derivation over the measured DOM). Drag the rig narrow and the observer
//  raises overflow – the visitor finds the break by reading, not looking.
//
//  The hero beat: an opaque shutter blacks out the preview. Measurement keeps
//  running (an overlay hides pixels; it does not remove the element from
//  layout), so the "inspect_layout" answer – the real scroll/client numbers and
//  the derived flag – is produced with the screen black. Then a blind fix swaps
//  the grid to a wrapping track template; the observed column goes green while
//  still shuttered; lifting the shutter only reveals what the data already knew.
// ============================================================================

open Fable.Core
open Fable.Core.JsInterop
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.LayoutObserver

module LFlags = Fuaran.UI.LayoutObserver.Flags

// ─── The surveyed app – one overflow-prone grid, faulted per `patched` ─────────

let private brokenTemplate = "repeat(4, minmax(200px, 1fr))"
let private fixedTemplate = "repeat(auto-fit, minmax(150px, 1fr))"

let private tile (nid: string) (label: string) (value: string) : Node<unit> =
  Fuaran.card
    nid
    { Defaults.card with
        Heading = Some(TextSource.Literal label)
        Children = [ Fuaran.markdown (nid + "-v") value ] }

let private appTree (patched: bool) : Node<unit> =
  Fuaran.box
    "bs-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Regional revenue")
        Children =
          [ Fuaran.callout
              "bs-note"
              { Defaults.callout with
                  Heading = None
                  Body = TextSource.Literal "Four regional tiles. Drag the rig – the ledger reads the geometry." }
            |> Node.withTone ToneVariant.Info
            Fuaran.box
              "bs-grid"
              { Defaults.box with
                  Layout = LayoutMode.Grid(4, Some(if patched then fixedTemplate else brokenTemplate), Some 12)
                  Role = BoxRole.Group
                  Children =
                    [ tile "bs-emea" "EMEA" "£5,900"
                      tile "bs-apac" "APAC" "£4,200"
                      tile "bs-amer" "Americas" "£6,750"
                      tile "bs-afr" "Africa" "£1,480" ] } ] }

// ─── The layout ledger – declared (from the tree) vs observed (measured) ─────

let private measureNodes: string[] -> obj =
  import "measureNodes" "./surveyor-measure.ts"

type private Observed =
  { Found: bool
    ScrollW: float
    ClientW: float
    Overflow: bool }

let private emptyObserved =
  { Found = false
    ScrollW = 0.0
    ClientW = 0.0
    Overflow = false }

/// Measure the grid node and run the SHIPPED LayoutObserver derivation over its
/// real geometry – the same `OverflowHorizontal` flag the orchestrator's
/// `inspect_layout` tool reads.
let private observeGrid () : Observed =
  let m = measureNodes [| "bs-grid" |]
  let g = m?("bs-grid")
  let found: bool = g?found

  if not found then
    emptyObserved
  else
    let scrollW: float = g?scrollW
    let clientW: float = g?clientW
    let ox: string = g?overflowX
    let w: float = g?w
    let h: float = g?h

    let input =
      { LFlags.LayoutInput.empty w h with
          ScrollWidth = Some scrollW
          ClientWidth = Some clientW
          OverflowX = Some ox }

    let overflow =
      LFlags.derive LayoutObserverOptions.defaults input
      |> List.exists (fun f ->
        match f with
        | LayoutFlag.OverflowHorizontal -> true
        | _ -> false)

    { Found = true
      ScrollW = scrollW
      ClientW = clientW
      Overflow = overflow }

let private declaredText (patched: bool) : string =
  if patched then
    "grid · auto-fit · min 150px · wraps"
  else
    "grid · 4 fixed cols · min 200px"

// The recorded inspect_layout tool exchange shown during the blackout – the
// numbers are the live measured geometry, so the transcript is never stale.
let private inspectJson (o: Observed) : string =
  sprintf
    "_platform.ui.inspect_layout({ node: \"bs-grid\" })\n→ { \"overflow_horizontal\": %b,\n    \"scroll_width\": %.0f,\n    \"client_width\": %.0f }"
    o.Overflow
    o.ScrollW
    o.ClientW

// ─── The page ────────────────────────────────────────────────────────────────

let private initialWidth = 960

type private Model =
  {
    /// The rig width (px).
    RigWidth: int
    /// Whether the blind fix has been applied.
    Patched: bool
    Blackout: bool
    /// The geometry as last measured, and the (width, patched) it was read at.
    Observed: Observed
    Run: int
  }

[<RequireQualifiedAccess>]
type private Msg =
  | SetWidth of float
  | ToggleShutter
  | Fix
  | Reset
  | Measured of run: int * Observed
  | NoOp

[<RequireQualifiedAccess>]
type private SurveyEffect =
  /// Measure the grid once the stage has painted at the current rig width.
  | Measure of run: int

// Two animation frames: the first lands after React commits the stage, the
// second after the browser has laid it out.
[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private handle (eff: SurveyEffect) : Handled<Msg> =
  match eff with
  | SurveyEffect.Measure run ->
    { Invocation =
        { Kind = "blind-surveyor/measure"
          Args = Some(string run)
          Destination = Local }
      Perform =
        fun _ -> Reply(fun deliver -> afterPaint (fun () -> deliver "measured" (Msg.Measured(run, observeGrid ())))) }

/// Every change to the tree or the rig re-measures it.
let private remeasure (model: Model) : Model * Step<Msg, SurveyEffect> list =
  let run = model.Run + 1
  { model with Run = run }, [ Do(SurveyEffect.Measure run) ]

let private init (_flags: string) : Model * Step<Msg, SurveyEffect> list =
  remeasure
    { RigWidth = initialWidth
      Patched = false
      Blackout = false
      Observed = emptyObserved
      Run = 0 }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, SurveyEffect> list =
  match msg with
  | Msg.SetWidth w -> remeasure { model with RigWidth = int w }
  | Msg.ToggleShutter ->
    { model with
        Blackout = not model.Blackout },
    []
  | Msg.Fix -> remeasure { model with Patched = true }
  | Msg.Reset ->
    remeasure
      { model with
          RigWidth = initialWidth
          Patched = false
          Blackout = false }
  | Msg.Measured(run, o) when run = model.Run -> { model with Observed = o }, []
  | Msg.Measured _ -> model, []
  | Msg.NoOp -> model, []

// The stage is sized by a container-scoped custom property the page's own rule
// reads, and the shutter is a box laid over it; both are marked by attribute.
[<Literal>]
let private WidthVar = "--fuaran-bs-rig-width"

let private stage (model: Model) : Node<Msg> =
  let shutter =
    Fuaran.box
      "bs-shutter"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ Fuaran.text "bs-shutter-label" "preview shuttered – measurement continues" ] }
    |> Node.withExtraAttribute "data-bs-shutter" "true"

  Fuaran.box
    "bs-stage-wrap"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Group
        Children =
          [ yield
              Fuaran.box
                "bs-stage"
                { Defaults.box<Msg> with
                    Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                    Role = BoxRole.Group
                    Children = [ appTree model.Patched |> Node.mapMsg (fun () -> Msg.NoOp) ] }
              |> Node.withExtraAttribute "data-bs-stage" "true"
            if model.Blackout then
              yield shutter ] }
  // The scope sits on the wrap so the stage inside it inherits the width.
  |> Fuaran.withThemeScope [ WidthVar, sprintf "%dpx" model.RigWidth ]
  |> Node.withExtraAttribute "data-bs-stage-wrap" "true"

let private rig (model: Model) : Node<Msg> =
  Fuaran.filters
    "bs-rig"
    [ { Name = "rig-width"
        Label = TextSource.Literal(sprintf "Viewport rig – %d px" model.RigWidth)
        Kind =
          FormFieldKind.sliderControl (
            Binding.Static(Some(float model.RigWidth)),
            320.0,
            1040.0,
            Msg.SetWidth >> Action.dispatch,
            10.0,
            "px"
          ) } ]

let private ledger (model: Model) : Node<Msg> =
  let o = model.Observed

  let measure =
    if o.Found then
      sprintf "scroll %.0f · client %.0f" o.ScrollW o.ClientW
    else
      "–"

  Exhibit.panelTree
    "bs-ledger"
    "Layout ledger – read, not looked at"
    ""
    [ Fuaran.tableWithColumns
        "bs-ledger-table"
        [ TableColumn.text "node"
          TableColumn.text "declared"
          TableColumn.text "observed"
          TableColumn.tonedPill
            "flag"
            (Map [ "OverflowHorizontal", ToneVariant.Critical; "fits ✓", ToneVariant.Success ])
            ToneVariant.Default ]
        { Defaults.table<Msg> with
            Headers = [ "node"; "declared"; "observed"; "flag" ] |> List.map TextSource.Literal
            Rows =
              [ [ TextSource.Literal "bs-grid"
                  TextSource.Literal(declaredText model.Patched)
                  TextSource.Literal measure
                  TextSource.Literal(if o.Overflow then "OverflowHorizontal" else "fits ✓") ] ] } ]

let private blindPanel (model: Model) : Node<Msg> =
  Exhibit.panelTree
    "bs-blind"
    "Ask the machine – screen blacked out"
    ""
    [ if model.Blackout then
        Fuaran.codeBlock "bs-inspect" "text" (inspectJson model.Observed)

        Fuaran.callout
          "bs-blind-verdict"
          { Defaults.callout with
              Body =
                TextSource.Literal(
                  if model.Observed.Overflow then
                    "“bs-grid overflows – its four fixed tracks need more width than the rig gives.” No pixels were consulted; there were none."
                  else
                    "“bs-grid fits at this width.” Answered from the measured geometry, screen still black."
                ) }
        |> Node.withTone (
          if model.Observed.Overflow then
            ToneVariant.Critical
          else
            ToneVariant.Success
        )
      else
        Fuaran.markdown
          "bs-blind-hint"
          "Shutter the preview, then ask whether it fits. The answer comes from the geometry, with no pixels on screen."
        |> Node.withRole StyleRole.Caption ]

let private controls (model: Model) : Node<Msg> =
  let button (id: string) make (label: string) (enabled: bool) (msg: Msg) : Node<Msg> =
    make
      id
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          Disabled = (if enabled then None else Some(Binding.Static(Some true)))
          OnClick = Action.dispatch msg }

  Fuaran.box
    "bs-controls"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 10)
        Role = BoxRole.Group
        Children =
          [ yield
              button
                "bs-shutter-btn"
                Fuaran.primaryButton
                (if model.Blackout then
                   "Lift the shutter"
                 else
                   "Black out the preview")
                true
                Msg.ToggleShutter
            yield
              button
                "bs-fix-btn"
                Fuaran.secondaryButton
                "Apply the blind fix"
                (not model.Patched && model.Observed.Overflow)
                Msg.Fix
            if model.Patched || model.RigWidth <> initialWidth || model.Blackout then
              yield button "bs-reset-btn" Fuaran.tertiaryButton "Reset" true Msg.Reset ] }

let private honestyNotes: string list =
  [ "The observed column is real: the node's scroll/client width is measured from the laid-out DOM and fed to the shipped LayoutObserver derivation, which returns a typed OverflowHorizontal flag – the same signal the orchestrator's inspect_layout tool reads."
    "The blackout is an opaque overlay: it hides the pixels but leaves the element in layout, so measurement is identical shuttered or not. The answer during the blackout is computed from those live numbers, not a screenshot."
    "The blind fix swaps the grid to a wrapping track template – a real layout change; the observed column goes green before the shutter lifts. On a phone-width browser the responsive renderer already wraps the grid, so the overflow is a desktop-rig demonstration of the observer, caught before any breakpoint."
    "This is the layout half of the [machine-can-see-the-UI](#/pillar/machine) story – geometry as typed data on both ends." ]

let private view (model: Model) : TreeView<Msg> =
  Exhibit.frameTree
    "bs"
    "The Blind Surveyor"
    (Exhibit.ledeTree
      "px-lede-bs"
      "Black out the screen and ask whether the dashboard fits on a phone. It answers – naming the node that overflows – because layout in Fuaran is read, not looked at.")
    [ Exhibit.panelTree "bs-survey" "The survey" "" [ rig model; stage model ]
      ledger model
      blindPanel model
      controls model ]
    (Exhibit.honestyMarkdownTree "px-honesty-bs" "No pixels were consulted" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, SurveyEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
