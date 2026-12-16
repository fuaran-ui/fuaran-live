module Fuaran.Showcase.App

// ============================================================================
//  The showcase (F#) – browser entry built cleanly on Fuaran.MVU +
//  Fuaran.UI.MVU + Fuaran.MVU.Browser.
//
//  Every landmark (topbar Header, pillar Navigation, single route Main,
//  conformance Section, shared Footer) renders as a pure Fuaran.UI Node tree
//  mounted via `Fuaran.UI.MVU.Live.treesWith`. Converted pilot exhibits load
//  lazily via `Fuaran.MVU.Linking` and place scoped subtrees via
//  `Children.placeLinked`.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Browser.Dom
open Fuaran.MVU
open Fuaran.MVU.Browser
open Fuaran.MVU.React
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU
open Fuaran.Showcase

module Brand = Fuaran.Live.Brand
module ThemeMount = Fuaran.Live.ThemeMount

importSideEffects "@fuaran-ui/renderer/css"
importSideEffects "katex/dist/katex.min.css"
importSideEffects "../brand/fuaran-brand.css"
importSideEffects "./app.css"
importSideEffects "../icon-glyphs.css"

// ─── child host seams ───────────────────────────────────────────────────────

let private showcaseHost = ChildHost "showcase"
let private childTable = ChildTable<string, TreeView<obj>>()

let private tryExtractHost (url: string) : string option =
  let idx = url.IndexOf "://"

  if idx < 0 then
    None
  else
    let afterScheme = url.Substring(idx + 3)
    let slashIdx = afterScheme.IndexOf '/'

    let hostPort =
      if slashIdx >= 0 then
        afterScheme.Substring(0, slashIdx)
      else
        afterScheme

    let colonIdx = hostPort.IndexOf ':'

    let host =
      if colonIdx >= 0 then
        hostPort.Substring(0, colonIdx)
      else
        hostPort

    if String.IsNullOrWhiteSpace host then None else Some host

let private showcaseRenderPolicy: RenderPolicy =
  let basePolicy =
    Sanitize.denyNonLocalEgress
    |> Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost "fuaran-ui.io") [ Sanitize.EgressClass.Hyperlink ]

  let egress =
    match tryExtractHost Pages.playgroundOrigin with
    | Some h -> Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost h) [ Sanitize.EgressClass.Hyperlink ] basePolicy
    | None -> basePolicy

  { RenderPolicy.defaults with
      Egress = egress }

let private baseRuntime: Runtime.IFuaranRuntime =
#if FABLE_COMPILER
  BrowserRuntime.BrowserRuntime(None, true) :> Runtime.IFuaranRuntime
#else
  BrowserRuntime.createPermissive ()
#endif

let private childRuntime: Runtime.IFuaranRuntime =
  Children.install ()
  Children.runtime baseRuntime

// ─── host MVU state, messages, effects & resources ──────────────────────────

type HostModel =
  {
    Route: Pages.Route
    Children: ChildrenState
    Links: ChildLinks
    Conformance: Conformance.PanelState
    Dark: bool
    /// The Design Studio drawer (Phase 3188) and the theme it applies.
    Studio: StudioDrawer.Model
    /// The newest drag's number: a settle that answers an older one is stale.
    SettleToken: int
  }

[<RequireQualifiedAccess>]
type HostMsg =
  | BrowserAnswer of StandardAnswer
  | ChildMsg of ChildValue
  | ChildLoadMsg of ChildLoad
  | ConformanceResult of Conformance.PanelState
  | ToggleDark
  | Studio of StudioDrawer.Msg
  | StudioSettled of token: int

[<RequireQualifiedAccess>]
type HostEffect =
  | Browser of StandardEffect
  | Child of ChildValue
  | LoadChild of string
  | LoadConformance
  | ApplyTheme of dark: bool * theme: Theme
  | PersistDark of dark: bool
  /// The fast path: diffed custom properties, next animation frame.
  | Restyle of theme: Theme
  /// The committed path: queued properties now, then the chart style.
  | CommitTheme of theme: Theme
  /// A drag's settle: answers `StudioSettled token` once the drag pauses.
  | Settle of token: int
  /// Save: the recipe's JSON into the one storage key.
  | PersistRecipe of json: string
  /// Reset to Mineral & Copper: forget the save, re-apply the brand whole.
  | ResetToBrand of dark: bool
  /// The design just applied, announced to whoever measures it.
  | AnnounceDesign of design: StudioDrawer.AppliedDesign

[<RequireQualifiedAccess>]
type HostResource =
  | Browser of StandardResource
  | Child of ChildValue
  | MathObserver

let private childCases: ChildCases<HostMsg, HostEffect, HostResource> =
  { Msg = HostMsg.ChildMsg
    TryMsg =
      function
      | HostMsg.ChildMsg v -> Some v
      | _ -> None
    Effect = HostEffect.Child
    TryEffect =
      function
      | HostEffect.Child v -> Some v
      | _ -> None
    Resource = HostResource.Child
    TryResource =
      function
      | HostResource.Child v -> Some v
      | _ -> None }

let private loadCases: LoadCases<HostMsg, HostEffect> =
  { Msg = HostMsg.ChildLoadMsg
    TryMsg =
      function
      | HostMsg.ChildLoadMsg l -> Some l
      | _ -> None
    Effect = HostEffect.LoadChild
    TryEffect =
      function
      | HostEffect.LoadChild id -> Some id
      | _ -> None }

let private composition: Composition<string, HostModel, HostMsg, HostEffect, HostResource, TreeView<obj>> =
  Composition.create
    { Cases = childCases
      Registrations = Registry.childManifests |> List.map ChildRegistration.manifestOnly
      Get = _.Children
      Set = fun c m -> { m with Children = c }
      Flags = fun m id -> showcaseHost.ScopeOf(id, ChildrenState.incarnation id m.Children + 1)
      Admit = fun m id -> Pages.pageKey m.Route = Some id
      OnUninitialised = UninitialisedPolicy.Refuse
      OnInitFailed = fun _ _ -> [] }

let private showcaseLinking: Linking<string, HostModel, HostMsg, HostEffect, HostResource, TreeView<obj>> =
  Linking.create loadCases _.Links (fun l m -> { m with Links = l }) childTable composition

// ─── navigation & initialisation ────────────────────────────────────────────

let private startRoute (route: Pages.Route) (model: HostModel) : HostModel * Step<HostMsg, HostEffect> list =
  match Pages.pageKey route with
  | Some key ->
    match Pages.targetOfKey key with
    | Some(Registry.PageTarget.Child _) ->
      match ChildrenState.status key model.Children with
      | ChildStatus.Uninitialised -> Linking.initChild showcaseLinking key model
      | ChildStatus.Failed _ ->
        let resetModel =
          { model with
              Children = ChildrenState.drop key model.Children }

        Linking.initChild showcaseLinking key resetModel
      | ChildStatus.Ready _ -> model, []
    | None -> model, []
  | None -> model, []

let private enterRoute (nextRoute: Pages.Route) (model: HostModel) : HostModel * Step<HostMsg, HostEffect> list =
  if nextRoute = model.Route then
    model, []
  else
    let afterLeave =
      match Pages.pageKey model.Route with
      | Some prevId ->
        match Pages.targetOfKey prevId with
        | Some(Registry.PageTarget.Child _) ->
          { model with
              Children = ChildrenState.drop prevId model.Children }
        | None -> model
      | None -> model

    startRoute nextRoute { afterLeave with Route = nextRoute }

let private init (initialHref: string) : HostModel * Step<HostMsg, HostEffect> list =
  let dark = Brand.initialDark ()
  let initialRoute = Pages.parseHref initialHref

  let studio =
    StudioDrawer.init (StudioDrawer.readSaved ()) (StudioDrawer.tokenOfHref initialHref)

  let seed =
    { Route = initialRoute
      Children = ChildrenState.empty
      Links = ChildLinks.empty
      Conformance = Conformance.PanelState.Pending
      Dark = dark
      Studio = studio
      SettleToken = 0 }

  let routeModel, routeSteps = startRoute initialRoute seed

  routeModel,
  [ Do(HostEffect.ApplyTheme(dark, StudioDrawer.theme dark studio))
    Do(HostEffect.AnnounceDesign(StudioDrawer.applied dark studio))
    Do HostEffect.LoadConformance ]
  @ routeSteps

/// The pause after the last drag change that counts as its release: the
/// slider carries one change channel, so the committed path keys on the pause.
[<Literal>]
let private SettleMs = 160

/// The shell's steps for what the drawer's update asked for.
let private studioSteps
  (outcome: StudioDrawer.Outcome)
  (model: HostModel)
  : HostModel * Step<HostMsg, HostEffect> list =
  let themeNow () =
    StudioDrawer.theme model.Dark model.Studio

  let announce (dark: bool) =
    Do(HostEffect.AnnounceDesign(StudioDrawer.applied dark model.Studio))

  match outcome with
  | StudioDrawer.Outcome.Nothing -> model, []
  | StudioDrawer.Outcome.Restyle ->
    let token = model.SettleToken + 1

    { model with SettleToken = token }, [ Do(HostEffect.Restyle(themeNow ())); Do(HostEffect.Settle token) ]
  | StudioDrawer.Outcome.Commit -> model, [ Do(HostEffect.CommitTheme(themeNow ())); announce model.Dark ]
  | StudioDrawer.Outcome.Persist json ->
    model,
    [ Do(HostEffect.PersistRecipe json)
      Do(HostEffect.CommitTheme(themeNow ()))
      announce model.Dark ]
  | StudioDrawer.Outcome.ResetToBrand -> model, [ Do(HostEffect.ResetToBrand model.Dark); announce model.Dark ]
  | StudioDrawer.Outcome.ToggleDark ->
    let dark = not model.Dark

    { model with Dark = dark },
    [ Do(HostEffect.ApplyTheme(dark, StudioDrawer.theme dark model.Studio))
      Do(HostEffect.PersistDark dark)
      announce dark ]

let private update (stamp: Stamp) (msg: HostMsg) (model: HostModel) : HostModel * Step<HostMsg, HostEffect> list =
  match Linking.step showcaseLinking stamp msg model with
  | Some(model', steps) -> model', steps
  | None ->
    match msg with
    | HostMsg.BrowserAnswer(StandardAnswer.LocationChanged href) ->
      let routed, routeSteps = enterRoute (Pages.parseHref href) model

      match StudioDrawer.tokenOfHref href with
      | Some token ->
        let studio, outcome = StudioDrawer.preview token routed.Studio
        let model', steps = studioSteps outcome { routed with Studio = studio }
        model', routeSteps @ steps
      | None -> routed, routeSteps
    | HostMsg.BrowserAnswer _ -> model, []
    | HostMsg.ChildMsg _
    | HostMsg.ChildLoadMsg _ -> model, []
    | HostMsg.ConformanceResult state -> { model with Conformance = state }, []
    | HostMsg.ToggleDark -> studioSteps StudioDrawer.Outcome.ToggleDark model
    | HostMsg.Studio msg ->
      let studio, outcome = StudioDrawer.update msg model.Studio
      studioSteps outcome { model with Studio = studio }
    | HostMsg.StudioSettled token ->
      if token = model.SettleToken then
        model,
        [ Do(HostEffect.CommitTheme(StudioDrawer.theme model.Dark model.Studio))
          Do(HostEffect.AnnounceDesign(StudioDrawer.applied model.Dark model.Studio)) ]
      else
        model, []

// ─── resources & effect performers ──────────────────────────────────────────

let private childIsLive (model: HostModel) (id: string) : bool = Pages.pageKey model.Route = Some id

let private resources (model: HostModel) : Map<ResourceKey, HostResource> =
  let hostResources =
    Map
      [ ResourceKey [ "location" ], HostResource.Browser(StandardResource.Location "showcase-hash")
        ResourceKey [ "math-observer" ], HostResource.MathObserver ]

  Linking.resources showcaseLinking childIsLive model
  |> Map.fold (fun acc k r -> Map.add k r acc) hostResources

let private loadConformanceKind: EffectKind =
  { Id = "showcase/load-conformance"
    Shape = Call
    Classes = Set.singleton Standard.Reads
    Determinism = Set.singleton Network
    Answers = FirstParty
    Replies = [ "ready" ] }

let private applyThemeKind: EffectKind =
  { Id = "showcase/apply-theme"
    Shape = Shape.Signal
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private persistDarkKind: EffectKind =
  { Id = "showcase/persist-dark"
    Shape = Shape.Signal
    Classes = Set.singleton Standard.Writes
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private restyleKind: EffectKind =
  { Id = "showcase/studio-restyle"
    Shape = Shape.Signal
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private commitThemeKind: EffectKind =
  { Id = "showcase/studio-commit"
    Shape = Shape.Signal
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private settleKind: EffectKind =
  { Id = "showcase/studio-settle"
    Shape = Call
    Classes = Set.empty
    Determinism = Set.singleton Clock
    Answers = FirstParty
    Replies = [ "settled" ] }

let private persistRecipeKind: EffectKind =
  { Id = "showcase/studio-save"
    Shape = Shape.Signal
    Classes = Set.singleton Standard.Writes
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private resetKind: EffectKind =
  { Id = "showcase/studio-reset"
    Shape = Shape.Signal
    Classes = Set.singleton Standard.Writes
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private announceDesignKind: EffectKind =
  { Id = "showcase/studio-announce"
    Shape = Shape.Signal
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private mathObserverKind: EffectKind =
  { Id = "showcase/math-observer"
    Shape = Stream
    Classes = Set.empty
    Determinism = Set.empty
    Answers = FirstParty
    Replies = [] }

let private ownKinds: EffectKind list =
  [ loadConformanceKind
    applyThemeKind
    persistDarkKind
    restyleKind
    commitThemeKind
    settleKind
    persistRecipeKind
    resetKind
    announceDesignKind
    mathObserverKind ]

let private extractErrorMessage (err: obj) : string =
  if isNull err then
    "Load failed"
  else
    let m: obj = err?message
    if isNull m then string err else string m

let private childLoader: ChildLoader<string, TreeView<obj>> =
  fun id finish ->
    match Registry.tryChildLoader id with
    | Some load ->
      load().``then`` ((fun body -> finish (Ok body)), (fun err -> finish (Error(extractErrorMessage err))))
      |> ignore
    | None -> finish (Error("Unknown child exhibit: " + id))

let private startMathObserver () : IDisposable =
  let mutable disposed = false
  let mutable pending = false
  let mutable timerId = 0.0

  let kick () =
    if not disposed && not pending then
      pending <- true

      timerId <-
        window.setTimeout (
          (fun () ->
            pending <- false

            if not disposed then
              MathEnhance.enhanceDocument ()),
          50
        )

  kick ()
  let mutable observerOpt: obj option = None

  let ctor: obj = window?MutationObserver

  if not (isNull ctor) && not (isNull (box document.body)) then
    let obs = createNew ctor (box (fun _ _ -> kick ()))

    obs?observe (document.body, createObj [ "childList" ==> true; "subtree" ==> true ])
    |> ignore

    observerOpt <- Some obs

  { new IDisposable with
      member _.Dispose() =
        disposed <- true

        if pending then
          window.clearTimeout timerId
          pending <- false

        match observerOpt with
        | Some obs -> obs?disconnect () |> ignore
        | None -> () }

let private handleOwnEffect (eff: HostEffect) : Handled<HostMsg> =
  let inv k args =
    { Kind = k
      Args = args
      Destination = Local }

  match eff with
  | HostEffect.LoadConformance ->
    { Invocation = inv loadConformanceKind.Id None
      Perform = fun _ -> Reply(fun deliver -> Conformance.load (HostMsg.ConformanceResult >> deliver "ready")) }
  | HostEffect.ApplyTheme(dark, theme) ->
    { Invocation = inv applyThemeKind.Id (Some(if dark then "dark" else "light"))
      Perform = fun _ -> Signal(fun () -> ThemeMount.applyTheme dark theme) }
  | HostEffect.Restyle theme ->
    { Invocation = inv restyleKind.Id None
      Perform = fun _ -> Signal(fun () -> ThemeMount.restyle theme) }
  | HostEffect.CommitTheme theme ->
    { Invocation = inv commitThemeKind.Id None
      Perform = fun _ -> Signal(fun () -> ThemeMount.commit theme |> ignore) }
  | HostEffect.Settle token ->
    { Invocation = inv settleKind.Id (Some(string token))
      Perform =
        fun _ ->
          Reply(fun deliver ->
            window.setTimeout ((fun () -> deliver "settled" (HostMsg.StudioSettled token)), SettleMs)
            |> ignore) }
  | HostEffect.PersistRecipe json ->
    { Invocation = inv persistRecipeKind.Id None
      Perform = fun _ -> Signal(fun () -> StudioDrawer.writeSaved json |> ignore) }
  | HostEffect.ResetToBrand dark ->
    { Invocation = inv resetKind.Id None
      Perform =
        fun _ ->
          Signal(fun () ->
            StudioDrawer.clearSaved ()
            ThemeMount.resetToBrand dark) }
  | HostEffect.PersistDark dark ->
    { Invocation = inv persistDarkKind.Id (Some(if dark then "dark" else "light"))
      Perform = fun _ -> Signal(fun () -> Brand.persistDark dark) }
  | HostEffect.AnnounceDesign design ->
    { Invocation = inv announceDesignKind.Id None
      Perform = fun _ -> Signal(fun () -> StudioDrawer.announce design) }
  | HostEffect.Browser _
  | HostEffect.Child _
  | HostEffect.LoadChild _ -> invalidOp "Routed through outer Standard/Linking interpreter"

let private startOwnResource (_key: ResourceKey) (res: HostResource) : Started<HostMsg> =
  match res with
  | HostResource.MathObserver ->
    { Invocation =
        { Kind = mathObserverKind.Id
          Args = None
          Destination = Local }
      Start = fun _ -> startMathObserver () }
  | HostResource.Browser _
  | HostResource.Child _ -> invalidOp "Routed through outer Standard/Linking interpreter"

let private makeInterpreter (dom: Dom) : Interpreter<HostMsg, HostEffect, HostResource> =
  Interpreter.create ownKinds handleOwnEffect startOwnResource
  |> StandardInterpreter.embed
    dom
    HostMsg.BrowserAnswer
    (function
    | HostEffect.Browser e -> Some e
    | _ -> None)
    (function
     | HostResource.Browser r -> Some r
     | _ -> None)
  |> Linking.interpreter showcaseLinking childLoader

// ─── pure Fuaran shell view ──────────────────────────────────────────────────

let private mainContent (model: HostModel) : Node<HostMsg> =
  match model.Route with
  | Pages.Home -> Pages.landingTree ()
  | Pages.PillarPage p -> Pages.pillarPageTree p
  | Pages.NotFound raw -> Pages.notFoundTree raw
  | Pages.DemoPage _
  | Pages.EvaluationPage
  | Pages.ContactPage ->
    match Pages.pageKey model.Route with
    | None -> Pages.notFoundTree ""
    | Some key ->
      match Pages.targetOfKey key with
      | Some(Registry.PageTarget.Child _) ->
        match Linking.status showcaseLinking key model, ChildrenState.status key model.Children with
        | Some(LinkFailed reason), _ -> Pages.failedTree reason
        | _, ChildStatus.Failed reason -> Pages.failedTree reason
        | Some Linked, ChildStatus.Ready _ -> Children.placeLinked showcaseHost showcaseLinking key model
        | _ -> Pages.loadingTree ("ds-loading-" + key)
      | None -> Pages.notFoundTree key

/// The host-furnished source naming the page the route shows, which the render
/// context reads to apply that page's own egress declaration.
[<Literal>]
let private RoutePageKey = "ds.route-page"

let private routeSources (route: Pages.Route) : BindingSources =
  match Pages.pageKey route with
  | Some key ->
    { BindingSources.empty with
        State = Map.ofList [ RoutePageKey, box key ] }
  | None -> BindingSources.empty

let private view (model: HostModel) : TreeView<HostMsg> =
  Fuaran.box
    "ds-shell"
    { Defaults.box<HostMsg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Group
        Children =
          [ Pages.topbarTree
              model.Dark
              HostMsg.ToggleDark
              [ StudioDrawer.trigger model.Studio |> Fuaran.UI.Node.mapMsg HostMsg.Studio ]
            if model.Studio.Open then
              StudioDrawer.view model.Dark (model.Route <> Pages.Route.DemoPage "colour-designer") model.Studio
              |> Fuaran.UI.Node.mapMsg HostMsg.Studio
            yield!
              StudioDrawer.banner model.Studio
              |> Option.map (Fuaran.UI.Node.mapMsg HostMsg.Studio)
              |> Option.toList
            Pages.pillarNavTree model.Route
            Fuaran.box
              "ds-main"
              { Defaults.box<HostMsg> with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 16)
                  Role = BoxRole.Main
                  Children = [ mainContent model ] }
            Fuaran.box
              "ds-status-strip"
              { Defaults.box<HostMsg> with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
                  Role = BoxRole.Section
                  Children = [ Conformance.panel model.Conformance ] }
            Pages.footerTree () ] }
  |> TreeView.create (routeSources model.Route)

/// The shell's policy, with the active page's own egress declaration and
/// derivation disclosure laid over it (`Registry.pageEgress`,
/// `Registry.pageDerivationTrace`) while that page is the route. `showcaseRenderPolicy`
/// itself is never widened: leaving the page drops the declaration.
let private configureRenderContext (ctx: Render.RenderContext<HostMsg>) : Render.RenderContext<HostMsg> =
  let route = Map.tryFind RoutePageKey ctx.Sources.State |> Option.map unbox<string>

  let policy =
    match route |> Option.bind Registry.pageEgress with
    | Some declare ->
      { showcaseRenderPolicy with
          Egress = declare showcaseRenderPolicy.Egress }
    | None -> showcaseRenderPolicy

  let policy =
    match route |> Option.bind Registry.pageDerivationTrace with
    | Some trace -> { policy with DerivationTrace = trace }
    | None -> policy

  { ctx with
      Runtime = childRuntime
      Policy = policy }

let private showcaseComponent: Component<string, HostModel, HostMsg, HostEffect, HostResource, TreeView<HostMsg>> =
  { Init = init
    Update = update
    Resources = resources
    View = view }

let private dom = Live.dom ()

Live.treesWith
  configureRenderContext
  "fuaran-showcase-root"
  Attach.Fresh
  (Live.host ignore)
  showcaseComponent
  (makeInterpreter dom)
  (Live.href ())
|> ignore
