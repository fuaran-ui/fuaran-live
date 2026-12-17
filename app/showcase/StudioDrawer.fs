module Fuaran.Showcase.StudioDrawer

// ============================================================================
//  The Design Studio drawer (Phase 3188): the gallery's masthead restyler.
//
//  A pure Fuaran tree over `Fuaran.UI.ColourDesigner.Studio`: no Feliz, no
//  React hook, no store. The drawer is one MVU component the shell embeds; it
//  never touches a child exhibit. A restyle reaches the page through the CSS
//  custom properties `ThemeMount` sets, so a child's model and its control
//  drafts are never reset by it.
//
//  THE DEFAULT IS THE PUBLISHED LOOK, EXACTLY. Phase 3187 took the colours and
//  the font families from the Mineral & Copper recipe and HELD the type scale,
//  spacing, radii, measure and section separation at the values the pages had
//  before (app/brand/generate-brand.fsx). `publishedRecipe` is that look written
//  as a recipe; a held stem renders from the recipe only once its value differs
//  from the published one, so with no saved recipe `compose` gives back
//  `Brand.theme dark` byte for byte (test/designStudio.test.ts pins it).
//
//  UNTRUSTED INPUT. A `?studio=` link, a pasted recipe and a saved recipe are all
//  decoded by the designer's own codec and compiled before anything is applied;
//  a refusal is shown as a structured callout and the last valid theme stays.
//  Only an explicit Save writes `localStorage`; a shared link previews for the
//  tab session only.
// ============================================================================

open Fable.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.ColourDesigner

module Brand = Fuaran.Live.Brand
module ThemeMount = Fuaran.Live.ThemeMount

// ─── the published look, as a recipe ───────────────────────────────────────

/// The stems Phase 3187 held at the pages' earlier values. Each goes live only
/// when the recipe moves it away from the published value.
[<RequireQualifiedAccess>]
type HeldStem =
  | Type
  | Density
  | Radius
  | Measure
  | Separation

/// Mineral & Copper as the gallery publishes it: the preset's colours and
/// families, with its held stems at the values the pages render (a 14 px base,
/// the reference sheet's 6 px radius and 54 rem measure, bordered sections).
let publishedRecipe: DesignRecipe =
  let preset = ScientificModernism.mineralAndCopper

  { preset with
      Typography =
        { preset.Typography with
            BaseSizePx = 14.0 }
      Spatial =
        { preset.Spatial with
            Density = DensityProfile.Standard
            Separation = SeparationStrategy.Borders
            SecondarySeparationMix = None
            CornerRadiusPx = 6.0
            ReadingMeasureRem = 54.0 } }

/// The held stems `recipe` has moved away from the published look.
let liveStems (recipe: DesignRecipe) : Set<HeldStem> =
  let p = publishedRecipe

  [ HeldStem.Type,
    recipe.Typography.BaseSizePx <> p.Typography.BaseSizePx
    || recipe.Typography.ScaleRatio <> p.Typography.ScaleRatio
    HeldStem.Density, recipe.Spatial.Density <> p.Spatial.Density
    HeldStem.Radius, recipe.Spatial.CornerRadiusPx <> p.Spatial.CornerRadiusPx
    HeldStem.Measure, recipe.Spatial.ReadingMeasureRem <> p.Spatial.ReadingMeasureRem
    HeldStem.Separation,
    recipe.Spatial.Separation <> p.Spatial.Separation
    || recipe.Spatial.SecondarySeparationMix <> p.Spatial.SecondarySeparationMix ]
  |> List.filter snd
  |> List.map fst
  |> Set.ofList

/// A font stack with its pack family's metric-matched fallback face named right
/// after it, as the brand sheet declares one for each of the six pack families.
let private withFallback (stack: string) : string =
  match stack.IndexOf ',' with
  | -1 -> stack
  | i ->
    let head = stack.Substring(0, i).Trim()

    if head.StartsWith "'" || head.StartsWith "\"" then
      let name = head.Trim('\'', '"')
      sprintf "%s, '%s Fallback'%s" head name (stack.Substring i)
    else
      stack

/// The resolved theme projected onto a renderer `Theme` for one mode.
let private recipeTheme (dark: bool) (resolved: ResolvedTheme) : Theme =
  if dark then
    Compiler.toLegacyTheme
      { resolved with
          Light = resolved.Dark
          LightCodeSyntax = resolved.DarkCodeSyntax
          Spatial =
            { resolved.Spatial with
                LightSectionAuto = resolved.Spatial.DarkSectionAuto } }
  else
    Compiler.toLegacyTheme resolved

/// The page theme for `recipe` (compiled to `resolved`) in one mode: the brand
/// theme with the recipe's colours and families, and each held stem from the
/// recipe only where the recipe has moved it. The chart palette and the code
/// colours stay the brand's (3187's ruling: a chart's colours are the chart's).
let compose (dark: bool) (recipe: DesignRecipe) (resolved: ResolvedTheme) : Theme =
  let r = recipeTheme dark resolved
  let live = liveStems recipe
  let isLive stem = Set.contains stem live
  let typeOrDensity = isLive HeldStem.Type || isLive HeldStem.Density

  let coloured =
    { Brand.theme dark with
        Surfaces = r.Surfaces
        Tones = r.Tones
        ToneStates = r.ToneStates
        Accent = r.Accent
        Fonts =
          { Display = withFallback r.Fonts.Display
            Sans = withFallback r.Fonts.Sans
            Mono = withFallback r.Fonts.Mono } }

  let typed =
    if isLive HeldStem.Type then
      { coloured with
          FontScale = r.FontScale
          LineHeight = r.LineHeight
          ButtonSize =
            { coloured.ButtonSize with
                FontSize = r.ButtonSize.FontSize } }
    else
      coloured

  let dense =
    if isLive HeldStem.Density then
      { typed with
          Spacing = r.Spacing
          Gutter = r.Gutter
          ButtonSize =
            { typed.ButtonSize with
                PadY = r.ButtonSize.PadY
                PadX = r.ButtonSize.PadX } }
    else
      typed

  { dense with
      ControlHeight =
        if typeOrDensity then
          r.ControlHeight
        else
          dense.ControlHeight
      Radius = if isLive HeldStem.Radius then r.Radius else dense.Radius
      Measure = if isLive HeldStem.Measure then r.Measure else dense.Measure
      SectionAuto =
        if isLive HeldStem.Separation then
          r.SectionAuto
        else
          dense.SectionAuto }

// ─── untrusted input ────────────────────────────────────────────────────────

/// The largest import the drawer will read, before any decoding: the recipe
/// codec's own payload limit. A 1 MB paste is refused here, unread.
let maxImportBytes = DesignRecipe.MaxPayloadBytes

[<Emit("new TextEncoder().encode($0).length")>]
let private utf8Length (s: string) : int = jsNative

/// Decode and compile an untrusted recipe: canonical JSON, a `?studio=` link or
/// fragment, or a bare `v1.` token. `Error` carries the designer's structured
/// refusal; nothing is applied on it.
let tryImport (text: string) : Result<DesignRecipe * ResolvedTheme, RecipeRefusal> =
  let trimmed = if isNull text then "" else text.Trim()

  if trimmed = "" then
    Error(RecipeRefusal.make RecipeRefusalCode.MalformedJson "$" "Nothing to import.")
  elif utf8Length trimmed > maxImportBytes then
    Error(
      RecipeRefusal.make
        RecipeRefusalCode.PayloadTooLarge
        "$"
        (sprintf "The import is larger than the %d-byte limit and was not read." maxImportBytes)
    )
  else
    let decoded =
      if trimmed.StartsWith "{" then
        DesignRecipe.decode trimmed
      else
        let at = trimmed.IndexOf "studio="

        ScientificModernism.decodeStudioFragment (if at >= 0 then "?" + trimmed.Substring at else trimmed)

    decoded
    |> Result.bind (fun recipe ->
      ScientificModernism.compileRecipe recipe
      |> Result.map (fun (_, resolved, _) -> recipe, resolved))

/// The `?studio=` token a location carries in its hash or its query, if any.
let tokenOfHref (href: string) : string option =
  if isNull href then
    None
  else
    match href.IndexOf "studio=" with
    | -1 -> None
    | at when at > 0 && (href[at - 1] = '?' || href[at - 1] = '&') ->
      let rest = href.Substring(at + "studio=".Length)

      let token =
        match rest.IndexOfAny [| '&'; '#' |] with
        | -1 -> rest
        | stop -> rest.Substring(0, stop)

      if token = "" then None else Some token
    | _ -> None

/// The light and dark page themes for an untrusted recipe, with the recipe's
/// canonical JSON (what Save stores), or the refusal as one line. The
/// playground's `?studio=` preview imports this lazily.
let previewThemes (text: string) : Result<Theme * Theme * string, string> =
  match tryImport text with
  | Ok(recipe, resolved) -> Ok(compose false recipe resolved, compose true recipe resolved, DesignRecipe.encode recipe)
  | Error refusal -> Error(RecipeRefusal.describe refusal)

// ─── persistence: an explicit Save, and nothing else ────────────────────────

/// The one storage key the Studio writes, and only on Save.
[<Literal>]
let StorageKey = "fuaran.studio.recipe.v1"

[<Emit("(function(){ try { var v = window.localStorage.getItem($0); return v == null ? null : String(v); } catch (e) { return null; } })()")>]
let private storageGet (key: string) : string = jsNative

[<Emit("(function(){ try { window.localStorage.setItem($0, $1); return true; } catch (e) { return false; } })()")>]
let private storageSet (key: string) (value: string) : bool = jsNative

[<Emit("(function(){ try { window.localStorage.removeItem($0); } catch (e) {} })()")>]
let private storageRemove (key: string) : unit = jsNative

/// The saved recipe's JSON, if the visitor saved one.
let readSaved () : string option =
  match storageGet StorageKey with
  | null
  | "" -> None
  | v -> Some v

/// The playground's look, imported lazily so its page carries none of this
/// module until it needs it: a `?studio=` link in `href` previews for the
/// session (`true`); failing that, the recipe this origin saved (`false`);
/// `None` when there is neither. One argument, so the dynamic import's caller
/// and Fable's compiled arity cannot disagree.
let playgroundLook (href: string) : (bool * Result<Theme * Theme * string, string>) option =
  match tokenOfHref href with
  | Some token -> Some(true, previewThemes token)
  | None -> readSaved () |> Option.map (fun saved -> false, previewThemes saved)

/// Store `json` as the saved recipe (the Save button's one effect).
let writeSaved (json: string) : bool = storageSet StorageKey json

/// Forget the saved recipe (Reset to Mineral & Copper).
let clearSaved () : unit = storageRemove StorageKey

// ─── the drawer's MVU state ─────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type Tab =
  | Guided
  | Expert

/// Where the theme on the page came from.
[<RequireQualifiedAccess>]
type Source =
  /// Mineral & Copper as published; nothing saved, nothing previewed.
  | Published
  /// The visitor's saved recipe.
  | Saved
  /// A shared `?studio=` link, previewed for this tab session only.
  | Session of token: string
  /// Edited in the drawer and not saved yet.
  | Edited

[<RequireQualifiedAccess>]
type ExportFormat =
  | Recipe
  | Manifest
  | Resolved
  | Css

type Model =
  {
    Open: bool
    Tab: Tab
    Studio: StudioModel
    /// The last valid recipe and its compiled theme: what the page shows.
    Applied: DesignRecipe
    AppliedResolved: ResolvedTheme
    Source: Source
    /// The saved recipe's JSON, as stored.
    SavedJson: string option
    /// The last refused import, shown as a callout until the next valid one.
    Refusal: RecipeRefusal option
    ImportText: string
    Export: ExportFormat
  }

[<RequireQualifiedAccess>]
type Msg =
  | Toggle
  | Close
  | SelectTab of int
  | Studio of StudioMsg
  | SelectPreset of string
  | ToggleMode
  | SetImportText of string
  | Import
  | SelectExport of string
  | Save
  | Revert
  | Reset
  | DismissRefusal

/// What the host does after an update.
[<RequireQualifiedAccess>]
type Outcome =
  | Nothing
  /// A drag: the fast path (diffed custom properties), then a settle.
  | Restyle
  /// A preset, an import, a revert or a reset: the committed path now.
  | Commit
  /// Save: store the JSON, then commit.
  | Persist of json: string
  /// Reset to Mineral & Copper: forget the save, re-apply the brand theme whole.
  | ResetToBrand
  /// The light/dark switch is the shell's own.
  | ToggleDark

let private studioFor (recipe: DesignRecipe) : StudioModel =
  Studio.init ()
  |> Studio.update (StudioMsg.UpdateRecipeImportText(DesignRecipe.encode recipe))
  |> Studio.update StudioMsg.ImportRecipeJson
  |> fun m -> { m with ImportStatus = None }

let private publishedResolved: Lazy<ResolvedTheme> =
  lazy
    (match ScientificModernism.compileRecipe publishedRecipe with
     | Ok(_, resolved, _) -> resolved
     | Error refusal -> failwithf "the published recipe did not compile: %s" (RecipeRefusal.describe refusal))

let private withRecipe (source: Source) (recipe: DesignRecipe) (resolved: ResolvedTheme) (model: Model) : Model =
  { model with
      Studio = studioFor recipe
      Applied = recipe
      AppliedResolved = resolved
      Source = source
      Refusal = None }

/// The drawer closed, on the published look, with `saved` (the stored JSON, if
/// any) and `token` (a `?studio=` link, if any) applied in that order. A refused
/// saved recipe or link leaves the look before it and shows the refusal.
let init (saved: string option) (token: string option) : Model =
  let published =
    { Open = false
      Tab = Tab.Guided
      Studio = studioFor publishedRecipe
      Applied = publishedRecipe
      AppliedResolved = publishedResolved.Force()
      Source = Source.Published
      SavedJson = saved
      Refusal = None
      ImportText = ""
      Export = ExportFormat.Recipe }

  let afterSaved =
    match saved with
    | None -> published
    | Some json ->
      match tryImport json with
      | Ok(recipe, resolved) -> withRecipe Source.Saved recipe resolved published
      | Error refusal ->
        { published with
            Refusal = Some refusal }

  match token with
  | None -> afterSaved
  | Some t ->
    match tryImport ("?studio=" + t) with
    | Ok(recipe, resolved) -> withRecipe (Source.Session t) recipe resolved afterSaved
    | Error refusal ->
      { afterSaved with
          Refusal = Some refusal }

/// The page theme the drawer's applied recipe gives, in one mode.
let theme (dark: bool) (model: Model) : Theme =
  compose dark model.Applied model.AppliedResolved

/// Does the page show anything but the published look?
let isRestyled (model: Model) : bool = model.Source <> Source.Published

// ─── the applied design, announced ─────────────────────────────────────────

/// A design as the shell applied it: the recipe, the theme it compiled to, and
/// the page theme composed from them in the mode applied.
type AppliedDesign =
  { Recipe: DesignRecipe
    Resolved: ResolvedTheme
    Theme: Theme }

/// The design the drawer's applied recipe gives, in one mode.
let applied (dark: bool) (model: Model) : AppliedDesign =
  { Recipe = model.Applied
    Resolved = model.AppliedResolved
    Theme = theme dark model }

let mutable private lastApplied: AppliedDesign option = None
let mutable private watchers: (int * (AppliedDesign -> unit)) list = []
let mutable private nextWatcher = 0

/// The shell's announcement of a design it has applied, made on its committed
/// path. Read by the design independence page (Phase 3189); nothing here
/// restyles anything.
let announce (design: AppliedDesign) : unit =
  lastApplied <- Some design

  for _, watcher in watchers do
    watcher design

/// Watch the designs the shell applies: the current one at once, if there is
/// one, then each one announced after it, until disposed.
let watchApplied (onDesign: AppliedDesign -> unit) : System.IDisposable =
  let id = nextWatcher
  nextWatcher <- nextWatcher + 1
  watchers <- (id, onDesign) :: watchers
  lastApplied |> Option.iter onDesign

  { new System.IDisposable with
      member _.Dispose() =
        watchers <- watchers |> List.filter (fun (i, _) -> i <> id) }

/// Preview a `?studio=` token that arrived by navigation (the same tab).
let preview (token: string) (model: Model) : Model * Outcome =
  match model.Source with
  | Source.Session current when current = token -> model, Outcome.Nothing
  | _ ->
    match tryImport ("?studio=" + token) with
    | Ok(recipe, resolved) -> withRecipe (Source.Session token) recipe resolved model, Outcome.Commit
    | Error refusal -> { model with Refusal = Some refusal }, Outcome.Nothing

/// Adopt the Studio's current recipe when it compiled; keep the last valid one
/// when it did not.
let private adoptStudio (studio: StudioModel) (model: Model) : Model =
  match studio.CompileError with
  | None ->
    { model with
        Studio = studio
        Applied = studio.Recipe
        AppliedResolved = studio.Resolved
        Source = Source.Edited }
  | Some _ -> { model with Studio = studio }

let private exportFormatOf (value: string) : ExportFormat =
  match value with
  | "manifest" -> ExportFormat.Manifest
  | "resolved" -> ExportFormat.Resolved
  | "css" -> ExportFormat.Css
  | _ -> ExportFormat.Recipe

/// The messages that only reposition a control (a drag), as opposed to a pick.
let private isDrag (msg: StudioMsg) : bool =
  match msg with
  | StudioMsg.SetIdentityHue _
  | StudioMsg.SetIdentityChroma _
  | StudioMsg.SetAccentHue _
  | StudioMsg.SetAccentChroma _
  | StudioMsg.SetPaperTemperature _
  | StudioMsg.SetBaseSizePx _
  | StudioMsg.SetScaleRatio _
  | StudioMsg.SetCornerRadiusPx _
  | StudioMsg.SetReadingMeasureRem _ -> true
  | _ -> false

let update (msg: Msg) (model: Model) : Model * Outcome =
  match msg with
  | Msg.Toggle -> { model with Open = not model.Open }, Outcome.Nothing
  | Msg.Close -> { model with Open = false }, Outcome.Nothing
  | Msg.SelectTab i ->
    { model with
        Tab = if i = 1 then Tab.Expert else Tab.Guided },
    Outcome.Nothing
  | Msg.ToggleMode -> model, Outcome.ToggleDark
  | Msg.SelectPreset id ->
    match ScientificModernism.tryFindPreset id with
    | Some _ -> adoptStudio (Studio.update (StudioMsg.SelectPreset id) model.Studio) model, Outcome.Commit
    | None -> model, Outcome.Nothing
  | Msg.Studio studioMsg ->
    let before = model.Applied
    let next = adoptStudio (Studio.update studioMsg model.Studio) model

    if next.Applied = before then next, Outcome.Nothing
    elif isDrag studioMsg then next, Outcome.Restyle
    else next, Outcome.Commit
  | Msg.SetImportText text -> { model with ImportText = text }, Outcome.Nothing
  | Msg.Import ->
    match tryImport model.ImportText with
    | Ok(recipe, resolved) -> withRecipe Source.Edited recipe resolved model, Outcome.Commit
    | Error refusal -> { model with Refusal = Some refusal }, Outcome.Nothing
  | Msg.SelectExport value ->
    { model with
        Export = exportFormatOf value },
    Outcome.Nothing
  | Msg.Save ->
    let json = DesignRecipe.encode model.Applied

    { model with
        Source = Source.Saved
        SavedJson = Some json },
    Outcome.Persist json
  | Msg.Revert ->
    match model.SavedJson |> Option.map tryImport with
    | Some(Ok(recipe, resolved)) -> withRecipe Source.Saved recipe resolved model, Outcome.Commit
    | _ -> withRecipe Source.Published publishedRecipe (publishedResolved.Force()) model, Outcome.Commit
  | Msg.DismissRefusal -> { model with Refusal = None }, Outcome.Nothing
  | Msg.Reset ->
    { withRecipe Source.Published publishedRecipe (publishedResolved.Force()) model with
        SavedJson = None },
    Outcome.ResetToBrand

// ─── exports ────────────────────────────────────────────────────────────────

/// The applied recipe in one of the four export formats.
let exportText (format: ExportFormat) (model: Model) : string =
  match format with
  | ExportFormat.Recipe -> DesignRecipe.encode model.Applied
  | ExportFormat.Manifest ->
    match DesignRecipe.embedInThemeManifestJson model.Applied (Compiler.toThemeManifest model.AppliedResolved) with
    | Ok json -> json
    | Error refusal -> RecipeRefusal.describe refusal
  | ExportFormat.Resolved -> ResolvedTheme.encode model.AppliedResolved
  | ExportFormat.Css -> Compiler.emitCss model.AppliedResolved

// ─── badges: the solver's verdict on the applied theme ──────────────────────

let private ratio (fg: string) (bg: string) : float =
  Oklch.tryContrastRatioHex fg bg |> Option.defaultValue 0.0

/// The WCAG text contrast of the applied theme's body ink on its canvas, the
/// brand ink on its tint, and the worst colour-vision chart separation.
let verdict
  (dark: bool)
  (model: Model)
  : {| Body: float
       Brand: float
       CvdDeltaE: float
       Errors: int
       Warnings: int |}
  =
  let palette =
    if dark then
      model.AppliedResolved.Dark.Canvas
    else
      model.AppliedResolved.Light.Canvas

  let diags = model.Studio.Diagnostics

  {| Body = ratio palette.Baselines.PrimaryInk palette.Baselines.SurfaceBg
     Brand = ratio palette.Tones.Brand.Fg palette.Tones.Brand.SubtleBg
     CvdDeltaE = model.Studio.ChartBaselineCvdDeltaE
     Errors =
      diags
      |> List.filter (fun d -> d.Severity = DiagnosticSeverity.Error)
      |> List.length
     Warnings =
      diags
      |> List.filter (fun d -> d.Severity = DiagnosticSeverity.Warning)
      |> List.length |}

// ─── the view: a Fuaran tree, nothing else ──────────────────────────────────

let private opt (value: string) (label: string) : SelectOption =
  { Value = value
    Label = TextSource.Literal label }

let private choice
  (id: string)
  (label: string)
  (options: SelectOption list)
  (value: string)
  (onPick: string -> Msg)
  : FormField<Msg> =
  { Defaults.formField with
      Id = id
      Label = TextSource.Literal label
      Kind =
        FormFieldKind.choiceControl (
          Binding.Static(Some options),
          Binding.Static(Some value),
          (fun picked -> picked |> Option.defaultValue value |> onPick |> Action.dispatch)
        ) }

let private slider
  (id: string)
  (label: string)
  (value: float)
  (min: float)
  (max: float)
  (step: float)
  (unit: string)
  (onMove: float -> StudioMsg)
  : FormField<Msg> =
  { Defaults.formField with
      Id = id
      Label = TextSource.Literal label
      Kind =
        FormFieldKind.sliderControl (
          Binding.Static(Some value),
          min,
          max,
          onChange = (onMove >> Msg.Studio >> Action.dispatch),
          step = step,
          unit = unit
        ) }

let private badge (id: string) (label: string) (pass: bool) : Node<Msg> =
  Fuaran.badge id { Label = TextSource.Literal label }
  |> Node.withTone (if pass then ToneVariant.Success else ToneVariant.Warning)
  |> Node.withAppearance Appearance.Subtle

let private verdictRow (dark: bool) (model: Model) : Node<Msg> =
  let v = verdict dark model

  Fuaran.box
    "ds-studio-verdict"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 6)
        Role = BoxRole.Group
        Children =
          [ badge "ds-studio-wcag-body" (sprintf "Body text %.1f:1" v.Body) (v.Body >= 4.5)
            badge "ds-studio-wcag-brand" (sprintf "Brand text %.1f:1" v.Brand) (v.Brand >= 4.5)
            badge "ds-studio-cvd" (sprintf "CVD chart ΔE %.1f" v.CvdDeltaE) (v.CvdDeltaE >= 10.0)
            badge "ds-studio-diagnostics" (sprintf "%d errors · %d warnings" v.Errors v.Warnings) (v.Errors = 0) ] }

let private refusalCallout (refusal: RecipeRefusal) : Node<Msg> =
  Fuaran.callout
    "ds-studio-refusal"
    { Defaults.callout with
        Heading = Some(TextSource.Literal "That design was refused; the page keeps its current look")
        Body =
          TextSource.Literal(
            sprintf "%s (code `%s` at `%s`)." refusal.Message (RecipeRefusal.codeSlug refusal.Code) refusal.Path
          ) }
  |> Node.withTone ToneVariant.Critical

let private familyOptions: SelectOption list =
  FontCatalogue.all |> List.map (fun f -> opt f.FamilyId f.DisplayName)

let private guided (dark: bool) (model: Model) : Node<Msg> =
  let recipe = model.Applied

  let presetOptions =
    ScientificModernism.presetDescriptors |> List.map (fun p -> opt p.Id p.Name)

  let accentHue = recipe.Colour.AccentHue |> Option.defaultValue 47.8

  Fuaran.form
    "ds-studio-guided"
    { Defaults.form with
        SubmitLabel = TextSource.Literal "Save this design"
        OnSubmit = Action.dispatch Msg.Save
        Fields =
          [ choice
              "ds-studio-preset"
              "Preset"
              presetOptions
              (recipe.PresetId |> Option.defaultValue ScientificModernism.DefaultPresetId)
              Msg.SelectPreset
            slider
              "ds-studio-identity-hue"
              "Identity hue"
              recipe.Colour.IdentityHue
              0.0
              360.0
              1.0
              "°"
              StudioMsg.SetIdentityHue
            slider
              "ds-studio-identity-chroma"
              "Identity chroma"
              recipe.Colour.IdentityChroma
              0.0
              0.3
              0.005
              ""
              StudioMsg.SetIdentityChroma
            slider "ds-studio-accent-hue" "Accent hue" accentHue 0.0 360.0 1.0 "°" (Some >> StudioMsg.SetAccentHue)
            slider
              "ds-studio-paper"
              "Paper temperature (cool to warm)"
              (NeutralTemperature.toPaperTemperature recipe.Colour.NeutralTemperature)
              -1.0
              1.0
              0.5
              ""
              StudioMsg.SetPaperTemperature
            choice
              "ds-studio-distribution"
              "Chromatic distribution"
              (ChromaticDistribution.all
               |> List.map (fun d -> opt (ChromaticDistribution.toString d) (ChromaticDistribution.toString d)))
              (ChromaticDistribution.toString recipe.Colour.ChromaticDistribution)
              (fun v ->
                ChromaticDistribution.tryParse v
                |> Option.map (StudioMsg.SetChromaticDistribution >> Msg.Studio)
                |> Option.defaultValue (Msg.Studio StudioMsg.NoOp))
            choice
              "ds-studio-display-family"
              "Display face"
              familyOptions
              recipe.Typography.DisplayFamily
              (StudioMsg.SetDisplayFamily >> Msg.Studio)
            choice
              "ds-studio-interface-family"
              "Interface face"
              familyOptions
              recipe.Typography.InterfaceFamily
              (StudioMsg.SetInterfaceFamily >> Msg.Studio)
            slider
              "ds-studio-base-size"
              "Base size"
              recipe.Typography.BaseSizePx
              13.0
              20.0
              0.5
              "px"
              StudioMsg.SetBaseSizePx
            slider
              "ds-studio-scale-ratio"
              "Type scale ratio"
              recipe.Typography.ScaleRatio
              1.125
              1.333
              0.001
              ""
              StudioMsg.SetScaleRatio
            choice
              "ds-studio-density"
              "Density"
              ([ DensityProfile.Compact; DensityProfile.Standard; DensityProfile.Spacious ]
               |> List.map (fun d -> opt (DensityProfile.toString d) (DensityProfile.toString d)))
              (DensityProfile.toString recipe.Spatial.Density)
              (fun v ->
                DensityProfile.tryParse v
                |> Option.map (StudioMsg.SetDensity >> Msg.Studio)
                |> Option.defaultValue (Msg.Studio StudioMsg.NoOp))
            choice
              "ds-studio-separation"
              "Section separation"
              (SeparationStrategy.all
               |> List.map (fun s -> opt (SeparationStrategy.toString s) (SeparationStrategy.toString s)))
              (SeparationStrategy.toString recipe.Spatial.Separation)
              (fun v ->
                SeparationStrategy.tryParse v
                |> Option.map (StudioMsg.SetSeparationStrategy >> Msg.Studio)
                |> Option.defaultValue (Msg.Studio StudioMsg.NoOp))
            slider
              "ds-studio-radius"
              "Corner radius"
              recipe.Spatial.CornerRadiusPx
              0.0
              16.0
              1.0
              "px"
              StudioMsg.SetCornerRadiusPx
            slider
              "ds-studio-measure"
              "Reading measure"
              recipe.Spatial.ReadingMeasureRem
              42.0
              68.0
              1.0
              "rem"
              StudioMsg.SetReadingMeasureRem ] }

let private exportPane (model: Model) : Node<Msg> =
  let formatValue =
    match model.Export with
    | ExportFormat.Recipe -> "recipe"
    | ExportFormat.Manifest -> "manifest"
    | ExportFormat.Resolved -> "resolved"
    | ExportFormat.Css -> "css"

  let language =
    match model.Export with
    | ExportFormat.Css -> "css"
    | _ -> "json"

  Fuaran.box
    "ds-studio-export"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.form
              "ds-studio-export-form"
              { Defaults.form with
                  SubmitLabel = TextSource.Literal "Save this design"
                  OnSubmit = Action.dispatch Msg.Save
                  Fields =
                    [ choice
                        "ds-studio-export-format"
                        "Export as"
                        [ opt "recipe" "DesignRecipe JSON"
                          opt "manifest" "ThemeManifest JSON (DTCG)"
                          opt "resolved" "ResolvedTheme JSON"
                          opt "css" "Standalone CSS" ]
                        formatValue
                        Msg.SelectExport ] }
            Fuaran.codeBlock "ds-studio-export-text" language (exportText model.Export model) ] }

/// The Expert tab. `embedDesigner` is false on the colour designer's own
/// exhibit page, where a second copy of the designer's view would repeat every
/// one of its element ids (the view's ids are the package's own, fixed).
let private expert (embedDesigner: bool) (model: Model) : Node<Msg> =
  Fuaran.box
    "ds-studio-expert"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Group
        Children =
          [ Fuaran.form
              "ds-studio-import"
              { Defaults.form with
                  SubmitLabel = TextSource.Literal "Import"
                  OnSubmit = Action.dispatch Msg.Import
                  Fields =
                    [ { Defaults.formField with
                          Id = "ds-studio-import-text"
                          Label = TextSource.Literal "Paste a DesignRecipe or a ?studio= link"
                          Kind =
                            FormFieldKind.textAreaControl (
                              Binding.Static(Some model.ImportText),
                              4,
                              (Msg.SetImportText >> Action.dispatch)
                            ) } ] }
            exportPane model
            if embedDesigner then
              Studio.view model.Studio |> Node.mapMsg Msg.Studio
            else
              Fuaran.text
                "ds-studio-expert-note"
                "The full designer is this page's exhibit. What it designs stays in the exhibit; import its recipe here to style the gallery." ] }

let private sourceLine (model: Model) : string =
  match model.Source with
  | Source.Published -> "Showing Mineral & Copper, as published."
  | Source.Saved -> "Showing your saved design."
  | Source.Session _ -> "Previewing a shared design for this tab only. Save keeps it."
  | Source.Edited -> "Edited and not saved: Save keeps it, Revert drops it."

/// The masthead trigger (the one control the drawer adds to every page).
let trigger (model: Model) : Node<Msg> =
  Fuaran.secondaryButton
    "ds-studio-trigger"
    { Defaults.button<Msg> with
        Label = TextSource.Literal "Design Studio"
        OnClick = Action.dispatch Msg.Toggle }
  |> Node.withExtraAttribute "aria-expanded" (if model.Open then "true" else "false")
  |> Node.withExtraAttribute "aria-controls" "ds-studio-drawer"
  |> Node.withTooltip (TextSource.Literal "Restyle the gallery: presets, faces, density and separation")

/// The emergency control: always in the drawer's header, never dismissible.
let resetButton: Node<Msg> =
  Fuaran.secondaryButton
    "ds-studio-reset"
    { Defaults.button<Msg> with
        Label = TextSource.Literal "Reset to Mineral & Copper"
        OnClick = Action.dispatch Msg.Reset }

/// The drawer itself (rendered only while open).
let view (dark: bool) (embedDesigner: bool) (model: Model) : Node<Msg> =
  let tabHeader label =
    { Defaults.tabHeader with
        Label = TextSource.Literal label }

  Fuaran.box
    "ds-studio-drawer"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Aside
        Children =
          [ Fuaran.box
              "ds-studio-head"
              { Defaults.box<Msg> with
                  Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.heading
                        "ds-studio-title"
                        { Defaults.heading with
                            Level = 2
                            Text = TextSource.Literal "Design Studio" }
                      resetButton
                      Fuaran.secondaryButton
                        "ds-studio-mode"
                        { Defaults.button<Msg> with
                            Label = TextSource.Literal(if dark then "Light" else "Dark")
                            OnClick = Action.dispatch Msg.ToggleMode }
                      Fuaran.tertiaryButton
                        "ds-studio-close"
                        { Defaults.button<Msg> with
                            Label = TextSource.Literal "Close"
                            OnClick = Action.dispatch Msg.Close } ] }
            Fuaran.text "ds-studio-source" (sourceLine model)
            |> Node.withTone ToneVariant.Subdued
            Fuaran.link "ds-studio-measure" "#/demo/design-independence" "Measure what a restyle changes →"
            verdictRow dark model
            yield! model.Refusal |> Option.map refusalCallout |> Option.toList
            Fuaran.tabs
              "ds-studio-tabs"
              { Defaults.tabs with
                  ActiveIndex = Binding.Static(Some(if model.Tab = Tab.Expert then 1 else 0))
                  OnSelect = Some(Msg.SelectTab >> Action.dispatch)
                  TabHeaders = Some [ tabHeader "Guided"; tabHeader "Expert" ]
                  Children = [ guided dark model; expert embedDesigner model ] } ] }

/// The banner a shared link, an unsaved edit or a refused link shows above the
/// page, drawer open or not: Save or Revert, with nothing in the masthead.
let banner (model: Model) : Node<Msg> option =
  let actions =
    Fuaran.box
      "ds-studio-banner-actions"
      { Defaults.box<Msg> with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Children =
            [ Fuaran.primaryButton
                "ds-studio-banner-save"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Save"
                    OnClick = Action.dispatch Msg.Save }
              Fuaran.secondaryButton
                "ds-studio-banner-revert"
                { Defaults.button<Msg> with
                    Label = TextSource.Literal "Revert"
                    OnClick = Action.dispatch Msg.Revert } ] }

  match model.Source, model.Refusal with
  | Source.Session _, _ ->
    Some(
      Fuaran.box
        "ds-studio-banner"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
            Role = BoxRole.Section
            Children =
              [ Fuaran.callout
                  "ds-studio-banner-text"
                  { Defaults.callout with
                      Heading = Some(TextSource.Literal "Previewing a shared design")
                      Body =
                        TextSource.Literal
                          "This link restyles the gallery for this tab only. Save keeps it on this device; Revert goes back." }
                |> Node.withTone ToneVariant.Info
                actions ] }
    )
  | _, Some refusal when not model.Open ->
    Some(
      Fuaran.box
        "ds-studio-banner"
        { Defaults.box<Msg> with
            Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
            Role = BoxRole.Section
            Children =
              [ refusalCallout refusal
                Fuaran.secondaryButton
                  "ds-studio-banner-dismiss"
                  { Defaults.button<Msg> with
                      Label = TextSource.Literal "Dismiss"
                      OnClick = Action.dispatch Msg.DismissRefusal } ] }
    )
  | _ -> None

// ─── flat probes for the headless suite (test/designStudio.test.ts) ─────────

let private outcomeName (outcome: Outcome) : string =
  match outcome with
  | Outcome.Nothing -> "nothing"
  | Outcome.Restyle -> "restyle"
  | Outcome.Commit -> "commit"
  | Outcome.Persist _ -> "persist"
  | Outcome.ResetToBrand -> "reset"
  | Outcome.ToggleDark -> "toggle-dark"

let private parseNumber (arg: string) : float =
  match System.Double.TryParse arg with
  | true, v -> v
  | _ -> nan

let private probeMsg (name: string) (arg: string) : Msg =
  match name with
  | "toggle" -> Msg.Toggle
  | "tab" -> Msg.SelectTab(int (parseNumber arg))
  | "preset" -> Msg.SelectPreset arg
  | "display-family" -> Msg.Studio(StudioMsg.SetDisplayFamily arg)
  | "interface-family" -> Msg.Studio(StudioMsg.SetInterfaceFamily arg)
  | "separation" ->
    SeparationStrategy.tryParse arg
    |> Option.map (StudioMsg.SetSeparationStrategy >> Msg.Studio)
    |> Option.defaultValue (Msg.Studio StudioMsg.NoOp)
  | "density" ->
    DensityProfile.tryParse arg
    |> Option.map (StudioMsg.SetDensity >> Msg.Studio)
    |> Option.defaultValue (Msg.Studio StudioMsg.NoOp)
  | "base-size" -> Msg.Studio(StudioMsg.SetBaseSizePx(parseNumber arg))
  | "radius" -> Msg.Studio(StudioMsg.SetCornerRadiusPx(parseNumber arg))
  | "measure" -> Msg.Studio(StudioMsg.SetReadingMeasureRem(parseNumber arg))
  | "identity-hue" -> Msg.Studio(StudioMsg.SetIdentityHue(parseNumber arg))
  | "import-text" -> Msg.SetImportText arg
  | "import" -> Msg.Import
  | "export" -> Msg.SelectExport arg
  | "save" -> Msg.Save
  | "revert" -> Msg.Revert
  | "reset" -> Msg.Reset
  | "dismiss" -> Msg.DismissRefusal
  | other -> failwithf "unknown probe message '%s'" other

/// The drawer's init with `""` read as absent.
let probeInit (saved: string) (token: string) : Model =
  let some (s: string) =
    if isNull s || s = "" then None else Some s

  init (some saved) (some token)

/// One drawer update, by message name.
let probeStep (name: string) (arg: string) (model: Model) : {| Model: Model; Outcome: string |} =
  let next, outcome = update (probeMsg name arg) model

  {| Model = next
     Outcome = outcomeName outcome |}

/// The page's custom properties for `model` in one mode, as name/value pairs.
let probeVariables (dark: bool) (model: Model) : (string * string)[] =
  ThemeMount.variableMap (theme dark model) |> Map.toArray

/// The brand theme's custom properties (the published look) in one mode.
let probeBrandVariables (dark: bool) : (string * string)[] =
  ThemeMount.variableMap (Brand.theme dark) |> Map.toArray

/// The fast path from `before` to `after` in one mode, against a recording
/// rule: compose, map, diff and write, as `ThemeMount.restyle`'s flush does.
let probeRestyle (dark: bool) (before: Model) (after: Model) : {| Written: string[]; Count: int |} =
  let written = ResizeArray<string>()

  let count =
    ThemeMount.applyDiff
      (fun name _ -> written.Add name)
      (fun name -> written.Add name)
      (ThemeMount.variableMap (theme dark before))
      (ThemeMount.variableMap (theme dark after))

  {| Written = written.ToArray()
     Count = count |}

/// The page's custom-property map for `model` in one mode, kept opaque so a
/// caller can time `probeApply` alone.
let probeMap (dark: bool) (model: Model) : Map<string, string> =
  ThemeMount.variableMap (theme dark model)

/// The fast path's own work between two maps: the diff and one write per
/// changed property against a recording rule. Returns the write count.
let probeApply (before: Map<string, string>) (after: Map<string, string>) : int =
  ThemeMount.applyDiff (fun _ _ -> ()) (fun _ -> ()) before after

/// What the drawer shows about `model`, flat.
let probeSummary
  (model: Model)
  : {| Source: string
       Open: bool
       Expert: bool
       RecipeJson: string
       Live: string[]
       RefusalCode: string
       RefusalMessage: string
       Banner: bool |}
  =
  {| Source =
      match model.Source with
      | Source.Published -> "published"
      | Source.Saved -> "saved"
      | Source.Session _ -> "session"
      | Source.Edited -> "edited"
     Open = model.Open
     Expert = model.Tab = Tab.Expert
     RecipeJson = DesignRecipe.encode model.Applied
     Live = liveStems model.Applied |> Set.toArray |> Array.map string
     RefusalCode =
      model.Refusal
      |> Option.map (fun r -> RecipeRefusal.codeSlug r.Code)
      |> Option.defaultValue ""
     RefusalMessage = model.Refusal |> Option.map _.Message |> Option.defaultValue ""
     Banner = (banner model).IsSome |}

/// `tryImport`, flat.
let probeImport
  (text: string)
  : {| Ok: bool
       Code: string
       Message: string |}
  =
  match tryImport text with
  | Ok _ -> {| Ok = true; Code = ""; Message = "" |}
  | Error r ->
    {| Ok = false
       Code = RecipeRefusal.codeSlug r.Code
       Message = r.Message |}

/// The applied recipe in one export format (`recipe`, `manifest`, `resolved`, `css`).
let probeExport (format: string) (model: Model) : string =
  exportText (exportFormatOf format) model

/// The applied recipe's shareable `?studio=` fragment.
let probeFragment (model: Model) : string =
  ScientificModernism.encodeStudioFragment model.Applied |> Result.defaultValue ""
