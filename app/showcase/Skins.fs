module Fuaran.Showcase.Skins

// ============================================================================
//  Infinite Skins – intent, not implementation. Pillar: "intent, not
//  implementation".
//
//  ONE app tree (a small billing dashboard) rendered live across five design
//  systems – Pure-Fuaran, Tailwind, shadcn, Material, Dark – by swapping only
//  the theme value passed to the renderer. A permanent caption shows the tree's
//  canonical hash: it never changes, because the authored artefact carries
//  intent (Tone.Brand, Weight.Standard), not a single pixel value; the theme
//  decides what "brand" looks like.
//
//  Brand it: pick a brand colour and the whole app re-projects – the per-tenant
//  branding mechanism in one interaction. Drag the brand somewhere illegible
//  and the auditor fires: it runs the SHIPPED `Fuaran.UI.StyleObserver` WCAG
//  derivation over the browser's real computed colours (read back from the
//  rendered DOM), so `ContrastBelowAA` is a machine-checked property of the
//  rendered UI, not a guess. Accessibility as a fact about UI-as-data.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Renderer
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.StyleObserver

// ─── The five design systems (theme values over ONE tree) ───────────────────

type private Skin =
  { Name: string
    Backdrop: string
    BrandFg: string
    Theme: Theme }

let private stops (bg: string) (fg: string) (border: string) : ToneStops =
  { Background = ColorVar.Hex bg
    Foreground = ColorVar.Hex fg
    Border = ColorVar.Hex border
    OutlineBorder = ColorVar.Hex border
    SolidBackground = ColorVar.Hex fg
    OnSolid = ColorVar.Hex bg }

/// Build a design-system theme by overriding the dominant knobs (surface /
/// subdued / brand tones, radius, border width) on the reference defaults –
/// the rest of the 149-token surface inherits, so every variable still resolves.
let private mkTheme
  (surface: string * string * string)
  (subdued: string * string * string)
  (brand: string * string * string)
  (radius: string)
  (border: string)
  : Theme =
  let d1, d2, d3 = surface
  let s1, s2, s3 = subdued
  let b1, b2, b3 = brand

  { Defaults.theme with
      Tones =
        { Defaults.theme.Tones with
            Default = stops d1 d2 d3
            Subdued = stops s1 s2 s3
            Brand = stops b1 b2 b3 }
      Radius =
        { Sm = radius
          Md = radius
          Lg = radius
          Full = "9999px" }
      BorderWidth = border }

let private skins: Skin list =
  [ { Name = "Pure-Fuaran"
      Backdrop = "#f9fafb"
      BrandFg = "#1d4ed8"
      Theme =
        mkTheme
          ("#ffffff", "#1f2937", "#e5e7eb")
          ("#f3f4f6", "#6b7280", "#d1d5db")
          ("#eff6ff", "#1d4ed8", "#93c5fd")
          "8px"
          "1px" }
    { Name = "Tailwind"
      Backdrop = "#f8fafc"
      BrandFg = "#4f46e5"
      Theme =
        mkTheme
          ("#ffffff", "#0f172a", "#e2e8f0")
          ("#f1f5f9", "#475569", "#cbd5e1")
          ("#eef2ff", "#4f46e5", "#a5b4fc")
          "6px"
          "1px" }
    { Name = "shadcn"
      Backdrop = "#ffffff"
      BrandFg = "#18181b"
      Theme =
        mkTheme
          ("#ffffff", "#09090b", "#e4e4e7")
          ("#f4f4f5", "#71717a", "#e4e4e7")
          ("#fafafa", "#18181b", "#d4d4d8")
          "10px"
          "1px" }
    { Name = "Material"
      Backdrop = "#fef7ff"
      BrandFg = "#6750a4"
      Theme =
        mkTheme
          ("#ffffff", "#1c1b1f", "#cac4d0")
          ("#f7f2fa", "#49454f", "#cac4d0")
          ("#eaddff", "#6750a4", "#d0bcff")
          "16px"
          "1px" }
    { Name = "Dark"
      Backdrop = "#0b1220"
      BrandFg = "#93c5fd"
      Theme =
        mkTheme
          ("#1e293b", "#e2e8f0", "#334155")
          ("#0f172a", "#94a3b8", "#334155")
          ("#1e3a8a", "#93c5fd", "#3b82f6")
          "8px"
          "1px" } ]

/// Override just the brand foreground (the tenant's brand colour). The
/// illegible-brand vignette rides this: a pale value drops the callout's
/// brand text below the WCAG floor.
let private withBrand (brandFg: string) (t: Theme) : Theme =
  { t with
      Tones =
        { t.Tones with
            Brand =
              { t.Tones.Brand with
                  Foreground = ColorVar.Hex brandFg } } }

// ─── The one app – intent only, no pixel values ─────────────────────────────

let private metric (nid: string) (label: string) (value: float) (tone: ToneVariant) : Node<unit> =
  Fuaran.metric
    nid
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value) }
  |> Node.withTone tone

let private appTree: Node<unit> =
  Fuaran.box
    "sk-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Acme Billing")
        Children =
          [ Fuaran.box
              "sk-metrics"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Horizontal, true, None)
                  Role = BoxRole.Group
                  Children =
                    [ metric "sk-m-mrr" "MRR (£k)" 42.5 ToneVariant.Default
                      metric "sk-m-seats" "Active seats" 128.0 ToneVariant.Default
                      metric "sk-m-churn" "Churn %" 2.1 ToneVariant.Warning ] }
            Fuaran.callout
              "sk-cta"
              { Defaults.callout with
                  Heading = Some(TextSource.Literal "You're on the Starter plan")
                  Body = TextSource.Literal "Upgrade to Pro for usage analytics, seat management, and priority support." }
            |> Node.withTone ToneVariant.Brand
            Fuaran.box
              "sk-plan"
              { Defaults.box with
                  Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
                  Role = BoxRole.Section
                  Heading = Some(TextSource.Literal "This month")
                  Children =
                    [ Fuaran.markdown "sk-p1" "**Invoices:** 3 paid · 1 pending"
                      Fuaran.markdown "sk-p2" "**Next charge:** £480 on the 1st"
                      Fuaran.markdown "sk-p3" "**Seats used:** 128 of 150" ] }
            |> Node.withSurface SurfaceRole.Region
            |> Node.withAppearance Appearance.Outline ] }

/// The tree's canonical hash – constant across every skin (the whole point).
let private treeHash: string =
  Fuaran.Core.Hash.sha256Hex (CanonicalJson.encodeNode appTree)

let private treeJson: string = CanonicalJson.encodeNode appTree

let private shortHash (h: string) : string =
  if h.Length > 12 then h.Substring(0, 12) else h

// ─── The page ────────────────────────────────────────────────────────────────

let private honestyNotes: string list =
  [ "The authored app is intent, not CSS – semantic tones (Tone.Brand) and weights, never pixels. A theme is a value; swapping it re-skins the identical tree, and the canonical hash above proves the JSON never moved."
    "All five looks are genuine theme projections – different palettes, radii, and borders resolved from the same tokens. No CSS filter tricks."
    "The auditor is the real style observer: it reads the browser's computed colours back from the rendered DOM and runs the shipped WCAG derivation. ContrastBelowAA is a fact the machine checks about the pixels – accessibility as a property of UI-as-data." ]

/// The token the stage paints its backdrop with. The skin's backdrop is fixture
/// data like the rest of its theme, so it travels as a scoped token and never
/// reaches the page's own chrome.
let private BackdropVar = "--fuaran-sk-backdrop"

/// The skin as a container-scoped theme: every token of the theme, plus the
/// backdrop, each kept only if the scope's own grammar admits it.
let private scopeFor (theme: Theme) (backdrop: string) : (string * string) list =
  Theme.toCssVariables theme @ [ BackdropVar, backdrop ]
  |> List.filter (fun (k, v) ->
    EmissionGrammar.isFuaranCustomPropertyName k
    && EmissionGrammar.isSafeThemeScopeValue v)

type private Model =
  { Active: int
    Brand: string option
    Flags: (string * StyleFlag) list }

[<RequireQualifiedAccess>]
type private Msg =
  | Pick of int
  | SetBrand of string
  | ResetBrand
  | Audited of (string * StyleFlag) list
  | NoOp

[<RequireQualifiedAccess>]
type private SkinsEffect =
  /// Read the stage's computed colours back once the new theme has painted.
  | Audit of skin: int * brand: string option

[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private StageSelector = "[data-sk-stage]"

let private handle (eff: SkinsEffect) : Handled<Msg> =
  match eff with
  | SkinsEffect.Audit(skin, brand) ->
    { Invocation =
        { Kind = "infinite-skins/audit"
          Args = Some(sprintf "%d %s" skin (defaultArg brand ""))
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            afterPaint (fun () -> deliver "flags" (Msg.Audited(ContrastReadBack.audit StageSelector)))) }

let private audit (model: Model) : Step<Msg, SkinsEffect> list =
  [ Do(SkinsEffect.Audit(model.Active, model.Brand)) ]

let private init (_flags: string) : Model * Step<Msg, SkinsEffect> list =
  let model = { Active = 0; Brand = None; Flags = [] }
  model, audit model

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, SkinsEffect> list =
  match msg with
  | Msg.Pick i ->
    let next = { model with Active = i; Brand = None }
    next, audit next
  | Msg.SetBrand hex ->
    let next = { model with Brand = Some hex }
    next, audit next
  | Msg.ResetBrand ->
    let next = { model with Brand = None }
    next, audit next
  | Msg.Audited flags -> { model with Flags = flags }, []
  | Msg.NoOp -> model, []

let private isContrastFlag (f: StyleFlag) : bool =
  match f with
  | StyleFlag.ContrastBelowAA _
  | StyleFlag.InvisibleText _
  | StyleFlag.AccentIndistinct _ -> true
  | _ -> false

let private view (model: Model) : TreeView<Msg> =
  let skin = skins.[model.Active]

  let effectiveTheme =
    match model.Brand with
    | Some hex -> withBrand hex skin.Theme
    | None -> skin.Theme

  let brandValue = defaultArg model.Brand skin.BrandFg

  let themeRail =
    Fuaran.box
      "sk-rail"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Children =
            [ for i, s in List.indexed skins ->
                let spec =
                  { Defaults.button with
                      Label = TextSource.Literal s.Name
                      OnClick = Action.dispatch (Msg.Pick i) }

                if i = model.Active then
                  Fuaran.secondaryButton (sprintf "sk-skin-%d" i) spec
                  |> Exhibit.part "chip chip-on"
                else
                  Fuaran.secondaryButton (sprintf "sk-skin-%d" i) spec |> Exhibit.part "chip" ] }

  let brandEditor =
    Fuaran.box
      "sk-brand"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
          Role = BoxRole.Group
          Children =
            [ Fuaran.form
                "sk-brand-form"
                { Defaults.form with
                    SubmitLabel = TextSource.Literal "Apply"
                    OnSubmit = Action.Chain []
                    Fields =
                      [ { Id = "sk-brand-colour"
                          Label = TextSource.Literal "Brand colour"
                          Kind =
                            FormFieldKind.colorControl (
                              Binding.Static(Some brandValue),
                              Msg.SetBrand >> Action.dispatch
                            )
                          Required = false
                          Help = Some(TextSource.Literal brandValue)
                          Rule = None
                          Affordance = None } ] }
              |> Exhibit.part "quiet-submit"
              match model.Brand with
              | Some _ ->
                Fuaran.tertiaryButton
                  "sk-brand-reset"
                  { Defaults.button with
                      Label = TextSource.Literal "Reset"
                      OnClick = Action.dispatch Msg.ResetBrand }
              | None -> () ] }

  let hashCaption =
    Fuaran.factSpec
      "sk-hash"
      { Defaults.fact with
          Label = TextSource.Literal "The app's JSON has not changed:"
          Value = TextSource.Literal(shortHash treeHash + "…") }
    |> Exhibit.part "sk-hash"

  let stage =
    Fuaran.box
      "sk-stage"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ appTree |> Node.mapMsg (fun () -> Msg.NoOp) ] }
    |> Fuaran.withThemeScope (scopeFor effectiveTheme skin.Backdrop)
    |> Node.withExtraAttribute "data-sk-stage" "true"

  let auditor =
    let bad = model.Flags |> List.filter (snd >> isContrastFlag)

    Fuaran.box
      "sk-auditor"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "Contrast auditor · real StyleObserver, live from the DOM")
          Children =
            [ if List.isEmpty bad then
                Fuaran.badge "sk-audit-state" { Label = TextSource.Literal "clear" }
                |> Node.withTone ToneVariant.Success

                Fuaran.markdown
                  "sk-audit-clear"
                  "Every text node clears WCAG AA (4.5:1). Drag the brand colour toward its background to watch the observer flag it."
              else
                Fuaran.badge "sk-audit-state" { Label = TextSource.Literal(sprintf "%d flagged" (List.length bad)) }
                |> Node.withTone ToneVariant.Critical

                Exhibit.pointsTree
                  "sk-audit-list"
                  [ for label, f in bad -> ContrastReadBack.flagText f + " — “" + label + "”" ] ] }
    |> Node.withSurface SurfaceRole.Region
    |> Node.withAppearance Appearance.Outline

  Exhibit.frameTree
    "sk"
    "Infinite Skins"
    (Exhibit.ledeTree
      "sk-lede"
      "One app, re-skinned live across five design systems and any brand you paste in – and it never emitted a single pixel value. Watch the auditor catch a contrast violation the moment you create one.")
    [ Fuaran.box
        "sk-controls"
        { Defaults.box with
            Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 12)
            Role = BoxRole.Group
            Children = [ themeRail; brandEditor ] }
      hashCaption
      stage
      auditor
      Exhibit.wireDrawerTree "sk-wire" "The app's JSON – search it for a colour" treeJson
      Exhibit.proseTree
        "sk-measured"
        "To restyle the whole gallery and measure what moved – the trees, the state, the design and the painted page – see [Design Independence, Measured](#/demo/design-independence)." ]
    (Exhibit.honestyTree "sk-honesty" "Why this works" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, SkinsEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
