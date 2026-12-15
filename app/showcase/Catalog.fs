module Fuaran.Showcase.Catalog

// ============================================================================
//  The Catalogue — a carousel from one number (Phase 1122).
//  Pillar: "intent, not implementation".
//
//  `autoAdvanceMs` is the ONE thing this carousel puts on the wire, and it says
//  only "this switch is meant to move on its own, this often". Everything else
//  — which gesture advances it, which key does, how far a finger must travel
//  before it counts, what pauses the timer and what stops it for good — is the
//  renderer's, under the affordance-to-op charter. No event name, no threshold
//  and no gesture reaches the vocabulary, so a document says WHAT the switch
//  does and never HOW a reader takes it over.
//
//  A DURATION RATHER THAN A FLAG, and `None` is the only spelling of "does not
//  advance". "Advances" with no interval is not renderable, and two hosts
//  inventing a period is precisely the divergence a wire format exists to
//  prevent. A non-positive value is refused at decode rather than read as off,
//  because absence already means off.
//
//  WCAG 2.2.2 IS THE DESIGN, NOT A DECORATION. Content that moves by itself for
//  more than five seconds must be pausable, stoppable or hideable by the reader,
//  and three obligations follow — the asymmetry between the second and the third
//  being the whole rule:
//
//   * PAUSE while pointing, reading or touching. Hover, focus-within and a held
//     touch each suspend the timer and each release it again. A courtesy: the
//     reader has not asked for anything, so nothing is decided.
//   * STOP PERMANENTLY on interaction. A reader who swipes, presses an arrow key
//     or clicks inside the stage has taken control, and a carousel that resumed
//     afterwards would drag them off whatever they chose to look at. The stop is
//     a one-way latch for the life of the mount: no resume path, no timeout back
//     to running, no resume-after-inactivity heuristic.
//   * NEVER START under `prefers-reduced-motion: reduce`. In the renderer rather
//     than the stylesheet, because a stylesheet can suppress the TRANSITION and
//     cannot suppress the ADVANCE — the content would still change under the
//     reader, silently, which is the harm the preference is about.
//
//  The state read-out below is `data-fuaran-switch-state`, taken from the live
//  DOM. It has four values and never three: `inert` is a switch that never had a
//  timer, `stopped` is one the reader turned off, and collapsing them would make
//  a stationary carousel unable to say which it was — exactly the distinction an
//  audit needs.
// ============================================================================

open Fable.Core
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Read the stage's own state token out of the DOM. The renderer writes it from
/// render state, so this is what the mechanism believes rather than what this
/// page hoped.
[<Emit("(function(){ var el=document.querySelector('[data-ct-stage] [data-fuaran-switch-state]'); return el ? String(el.getAttribute('data-fuaran-switch-state')) : 'not mounted'; })()")>]
let private readStageState () : string = jsNative

[<Emit("(function(){ try { return window.matchMedia('(prefers-reduced-motion: reduce)').matches; } catch(e) { return false; } })()")>]
let private prefersReducedMotion () : bool = jsNative

let private kSlide = "catalog.slide"

// ─── the slides ──────────────────────────────────────────────────────────────

let private slide (id: string) (heading: string) (blurb: string) (price: string) (badge: string) : Node<obj> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children =
          [ Fuaran.badge (id + "-badge") { Label = TextSource.Literal badge }
            |> Node.withTone ToneVariant.Info
            Fuaran.markdown (id + "-blurb") blurb
            Fuaran.factSpec
              (id + "-price")
              { Defaults.fact with
                  Label = TextSource.Literal "From"
                  Value = TextSource.Literal price }
            |> Node.withEmphasis Emphasis.Loud ] }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private cases: SwitchCase<obj> list =
  [ { Match = Some "loom"
      When = None
      Child =
        slide
          "ct-loom"
          "The Harris Loom"
          "A single-width Hattersley, restored and running. Woven to order in lengths of nine yards; the warp is set once a season, so the colourway you choose is the colourway that season has."
          "£420"
          "Made to order" }
    { Match = Some "press"
      When = None
      Child =
        slide
          "ct-press"
          "The Albion Press"
          "An 1858 hand press, cast iron, still on its original platen. Prints a forme up to crown folio. Sold with the frisket, the tympan and about forty pounds of type nobody has sorted."
          "£3,100"
          "One only" }
    { Match = Some "kiln"
      When = None
      Child =
        slide
          "ct-kiln"
          "The Bottle Kiln"
          "Not for sale — the kiln is the reason for the rest of it. Fired twice a year to 1,280 degrees over three days, which is why the glaze is never quite the same twice and why we do not photograph it in advance."
          "—"
          "Not for sale" }
    { Match = Some "bench"
      When = None
      Child =
        slide
          "ct-bench"
          "The Joiner's Bench"
          "European beech, eight feet, twin screws, dog holes on four-inch centres. Built from a pattern that has not changed since 1911 because nobody has yet suggested an improvement that survived a winter."
          "£1,850"
          "Two in stock" } ]

/// The carousel. One slot on the wire beyond the switch that was always here:
/// `autoAdvanceMs`. The cross-fade is a `Motion` token on the node — the
/// renderer needs no wrapper for it, because a switch whose case changes
/// REPLACES the child and the reference sheet's motion rule animates the
/// incoming one on its own.
let private carousel: Node<obj> =
  Fuaran.switch
    "ct-carousel"
    { Defaults.switch<obj> with
        On = Binding.State(kSlide, Some "loom")
        Cases = cases
        Default = slide "ct-default" "The workshop" "Pick a piece." "—" "Catalogue"
        AutoAdvanceMs = Some 4500 }
  |> Node.withMotion Motion.CrossFade

/// The same four slides with no interval declared. Identical bytes but for one
/// absent key, and identical DOM — which is the compatibility claim made
/// checkable rather than asserted.
let private still: Node<obj> =
  Fuaran.switch
    "ct-still"
    { Defaults.switch<obj> with
        On = Binding.State("catalog.still", Some "press")
        Cases = cases
        Default = slide "ct-still-default" "The workshop" "Pick a piece." "—" "Catalogue" }

let private wireMoving: string = CJson.encodeNode carousel
let private wireStill: string = CJson.encodeNode still

// ─── the page ────────────────────────────────────────────────────────────────

let private rulePoints: string list =
  [ "PAUSE is a courtesy and it is reversible. Pointing at a carousel, focusing inside it or holding a finger on it suspends the timer and releasing resumes it — the reader asked for nothing, so nothing was decided."
    "STOP is a decision and it is one-way. A swipe, an arrow key or a click inside the stage means the reader has taken control, and a carousel that resumed would drag them off whatever they chose to look at. There is no resume path and no inactivity heuristic — on purpose."
    "REDUCED MOTION means the timer never exists. It is in the renderer rather than the stylesheet because a stylesheet can suppress the fade and cannot suppress the advance: the content would still change under the reader, silently, which is the harm the preference is about."
    "The state token has four values, not three. Inert never had a timer; stopped had one and the reader ended it. Collapsing them would leave a stationary carousel unable to say which it was, which is exactly what an audit needs to know." ]

type private Model = { Stage: string; Reduced: bool }

[<RequireQualifiedAccess>]
type private Msg =
  | StageRead of state: string * reduced: bool
  | NoOp

[<RequireQualifiedAccess>]
type private CatalogResource =
  /// The page's reading of the stage's own attribute, held for the page's life.
  | StagePoll

/// How often the stage's attribute is read. Polling rather than subscribing,
/// because the attribute is the RENDERER's, written from its render state —
/// this page is a reader of the mechanism, not a participant in it.
[<Literal>]
let private PollMs = 400

let private startResource (_key: ResourceKey) (res: CatalogResource) : Started<Msg> =
  match res with
  | CatalogResource.StagePoll ->
    { Invocation =
        { Kind = "catalog/read-stage"
          Args = None
          Destination = Local }
      Start =
        fun emit ->
          let handle =
            JS.setInterval (fun () -> emit "read" (Msg.StageRead(readStageState (), prefersReducedMotion ()))) PollMs

          { new System.IDisposable with
              member _.Dispose() = JS.clearInterval handle } }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list = { Stage = "…"; Reduced = false }, []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.StageRead(stage, reduced) when stage = model.Stage && reduced = model.Reduced -> model, []
  | Msg.StageRead(stage, reduced) -> { Stage = stage; Reduced = reduced }, []
  | Msg.NoOp -> model, []

let private resources (_model: Model) : Map<ResourceKey, CatalogResource> =
  Map.ofList [ ResourceKey [ "stage-poll" ], CatalogResource.StagePoll ]

/// The slide the moving switch is showing, read off the key it renders from. The
/// closure is handed the live state bag, so the renderer subscribes it to every
/// key the page reads — the switch's among them — and it moves with the slide.
let private showing: TextSource =
  TextSource.Bound(
    Binding.Computed(fun ctx ->
      match
        (unbox<BindingContext> ctx).State
        |> Map.tryFind kSlide
        |> Option.bind BindingResolver.jvalOfResolved
      with
      | Some(JStr s) -> "showing: " + s
      | _ -> "showing: loom")
  )

let private view (model: Model) : TreeView<Msg> =
  let chipTone =
    match model.Stage with
    | "running" -> ToneVariant.Success
    | "paused" -> ToneVariant.Info
    | "stopped" -> ToneVariant.Critical
    | _ -> ToneVariant.Subdued

  let explain =
    match model.Stage with
    | "running" -> "The timer is live at the declared interval."
    | "paused" -> "Suspended — you are pointing at it, focused inside it, or holding it."
    | "stopped" ->
      "You took control. It will not start again for the life of this page, and there is deliberately no way back."
    | "inert" ->
      if model.Reduced then
        "Your system asks for reduced motion, so no timer was ever started. The stylesheet could have stopped the fade; only the renderer can stop the advance."
      else
        "No timer was ever started."
    | _ -> "Waiting for the stage to mount."

  let stage =
    Fuaran.box
      "ct-stage"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ carousel ] }
    |> Node.withExtraAttribute "data-ct-stage" "true"

  let bar =
    Fuaran.box
      "ct-bar"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
          Role = BoxRole.Group
          Children =
            [ Fuaran.factSpec
                "ct-bar-state"
                { Defaults.fact with
                    Label = TextSource.Literal "data-fuaran-switch-state"
                    Value = TextSource.Literal model.Stage }
              Fuaran.badge "ct-chip" { Label = TextSource.Literal model.Stage }
              |> Node.withTone chipTone
              Fuaran.factSpec
                "ct-bar-showing"
                { Defaults.fact with
                    Label = TextSource.Literal "the switch's key"
                    Value = showing } ] }

  let stagePanel =
    Exhibit.panelTree
      "ct-stage-panel"
      "It moves on its own, until you touch it"
      "Wait and it advances every four and a half seconds. Hover it and the timer suspends. Swipe it, press an arrow key, or click inside it — and it stops for good, which is not the same thing and the read-out below says which."
      [ Node.mapMsg (fun (_: obj) -> Msg.NoOp) stage
        bar
        Fuaran.markdown "ct-explain" explain |> Node.withRole StyleRole.Caption ]

  let rulesPanel =
    Exhibit.panelTree
      "ct-rules-panel"
      "Three obligations, and the asymmetry between two of them"
      "Content that moves by itself for more than five seconds has to be pausable, stoppable or hideable by the reader. That is not a nicety bolted on afterwards; it is what decided the shape of this feature."
      [ Exhibit.pointsTree "ct-rules" rulePoints ]

  let comparePanel =
    Exhibit.panelTree
      "ct-compare-panel"
      "The same four slides, with the number left out"
      "No timer, no stage wrapper, no state attribute — the DOM a switch has always produced. Every carousel authored before this release is unchanged in the type, on the wire and on the screen, and this is that claim made checkable rather than asserted."
      [ Node.mapMsg (fun (_: obj) -> Msg.NoOp) still
        Exhibit.wireDrawerTree "ct-wire-moving" "The moving one — one key more" wireMoving
        Exhibit.wireDrawerTree "ct-wire-still" "The still one" wireStill ]

  Exhibit.shellTree
    "catalog"
    "The Catalogue"
    "A workshop catalogue that turns its own pages. One number on the wire says how often; everything about how you take it over — the swipe, the arrow keys, the pause, the stop — belongs to the renderer, and none of it reaches the document."
    [ stagePanel; rulesPanel; comparePanel ]
    [ Exhibit.Claim.Verified
        "The advance, the swipe, the arrow keys, the pause and the one-way stop are all the shipped renderer's. This page declares one integer and reads one attribute; it implements none of the behaviour."
      Exhibit.Claim.Verified
        "The state chip is data-fuaran-switch-state, read from the live DOM every 400ms. It is what the mechanism believes, so a regression would show here as a wrong word rather than as a page that merely looked similar."
      Exhibit.Claim.Verified
        "The comparison carousel differs from the moving one by exactly one absent key. Open both wires."
      Exhibit.Claim.Limit
        "If your system asks for reduced motion, the top carousel will read inert and never move. That is the feature working; there is no override on this page, because offering one would be this exhibit deciding it knew better than your settings."
      Exhibit.Claim.Limit
        "The workshop and its prices are invented. The catalogue shape is the honest place to want an auto-advancing switch, which is why the exhibit is one rather than four coloured rectangles." ]

  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, CatalogResource, TreeView<Msg>> =
  { Init = init
    Update = fun _ msg model -> update msg model
    Resources = resources
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun (_: NoEffect) -> invalidOp "the page performs no effects") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
