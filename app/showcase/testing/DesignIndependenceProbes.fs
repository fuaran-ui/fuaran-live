module Fuaran.Showcase.Testing.DesignIndependenceProbes

// ============================================================================
//  TEST-ONLY. The headless surface of the design independence page (Phase 3189).
//
//  Imported by test/designIndependence.test.ts from the Fable output and by
//  nothing in the app. The page itself is driven: its own init, update and view,
//  fed the designs the gallery's drawer would apply (a preset, a face and a
//  separation policy, compiled by the Studio's own compiler and composed by the
//  drawer's own `compose`), and the moves a visitor makes on its specimens.
// ============================================================================

open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.ColourDesigner
open Fuaran.UI.StyleObserver
open Fuaran.MVU

module DI = Fuaran.Showcase.DesignIndependence
module SD = Fuaran.Showcase.StudioDrawer

let private separationOf (name: string) : SeparationStrategy =
  match name with
  | "Whitespace" -> SeparationStrategy.Whitespace
  | "Rules" -> SeparationStrategy.Rules
  | "TonalSurfaces" -> SeparationStrategy.TonalSurfaces
  | "Borders" -> SeparationStrategy.Borders
  | "Elevation" -> SeparationStrategy.Elevation
  | other -> failwithf "no separation policy %s" other

/// The six preset ids, in the drawer's order.
let diPresetIds () : string array =
  ScientificModernism.presetDescriptors |> List.map _.Id |> Array.ofList

/// A design as the drawer would apply it: preset `presetId` with `family` as its
/// reading and interface face and `separation` as its separation policy,
/// compiled by the Studio's compiler and composed by the drawer, light mode.
let diDesign (presetId: string) (family: string) (separation: string) : SD.AppliedDesign =
  let preset =
    ScientificModernism.presetDescriptors
    |> List.find (fun p -> p.Id = presetId)
    |> _.Recipe

  let recipe =
    { preset with
        Typography =
          { preset.Typography with
              ReadingFamily = family
              InterfaceFamily = family }
        Spatial =
          { preset.Spatial with
              Separation = separationOf separation } }

  match ScientificModernism.compileRecipe recipe with
  | Ok(_, resolved, _) ->
    { Recipe = recipe
      Resolved = resolved
      Theme = SD.compose false recipe resolved }
  | Error refusal -> failwithf "%s did not compile: %s" presetId (RecipeRefusal.describe refusal)

let diRecipeHash (d: SD.AppliedDesign) : string = DI.recipeHash d.Recipe
let diResolvedHash (d: SD.AppliedDesign) : string = DI.resolvedHash d.Resolved

/// The text/ground pairs of the design's resolved palettes (light and dark, all
/// five surfaces: primary and secondary ink on the surface; each tone's and the
/// accent's text on its subtle ground), through the shipped WCAG derivation.
/// The flagged pairs, named.
let diContrastBreaches (d: SD.AppliedDesign) : string array =
  let derive (label: string) (fg: string) (bg: string) =
    match Rgba.tryParseHex fg, Rgba.tryParseHex bg with
    | Some f, Some b ->
      Flags.derive
        StyleObserverOptions.defaults
        { Foreground = f
          BackgroundLayers = [ b ]
          FontFamily = None
          EmittedTone = None }
      |> List.filter (function
        | StyleFlag.ContrastBelowAA _
        | StyleFlag.InvisibleText _ -> true
        | _ -> false)
      |> List.map (fun f -> sprintf "%s %A" label f)
    | _ -> [ sprintf "%s: unreadable colour %s on %s" label fg bg ]

  [ for mode, palettes in [ "light", d.Resolved.Light; "dark", d.Resolved.Dark ] do
      for surface, p in
        [ "canvas", palettes.Canvas
          "region", palettes.Region
          "sunken", palettes.Sunken
          "chrome", palettes.Chrome
          "overlay", palettes.Overlay ] do
        let at what = sprintf "%s/%s/%s" mode surface what
        yield! derive (at "primary") p.Baselines.PrimaryInk p.Baselines.SurfaceBg
        yield! derive (at "secondary") p.Baselines.SecondaryInk p.Baselines.SurfaceBg

        for tone, t in ToneMap.toList p.Tones do
          yield! derive (at (sprintf "%A" tone)) t.Fg t.SubtleBg

        yield! derive (at "accent") p.Accent.Fg p.Accent.SubtleBg ]
  |> Array.ofList

/// The applied theme's chart palette findings (`ChartPalette.validate`).
let diPaletteFindings (d: SD.AppliedDesign) : string array =
  ChartPalette.validate d.Theme.Charts
  |> List.map ChartPalette.describe
  |> Array.ofList

// ─── the page, driven ───────────────────────────────────────────────────────

let private stamp: Stamp = { At = 0L; Sequence = 1L; Seed = 0UL }

let private run (msg: DI.Msg) (model: DI.Model) : DI.Model = DI.update stamp msg model |> fst

/// The page as it mounts.
let diMount () : DI.Model = DI.init "probe-scope" |> fst

/// The gallery applies `design`.
let diApply (model: DI.Model) (design: SD.AppliedDesign) : DI.Model = run (DI.Msg.DesignApplied design) model

/// D dragged to `(x, y)`: the figure's handle writes the point, and the page
/// reads all seven from the store, as on the live page.
let diDragD (model: DI.Model) (x: float) (y: float) : DI.Model =
  let points =
    model.Specimens.Points |> List.mapi (fun i p -> if i = 3 then (x, y) else p)

  run (DI.Msg.PointsMoved points) model

let diNudgeValueA (model: DI.Model) : DI.Model = run DI.Msg.NudgeValueA model
let diNextTab (model: DI.Model) : DI.Model = run DI.Msg.NextTab model

/// Where D is against the circle through A, B and C: "inside", "on", "outside".
let diSide (model: DI.Model) : string =
  let pts = Array.ofList model.Specimens.Points

  Fuaran.Showcase.Geometry.circleThrough pts.[0] pts.[1] pts.[2]
  |> Option.bind (Fuaran.Showcase.Geometry.sideOf pts.[3])
  |> Fuaran.Showcase.Geometry.sideWord

/// The two page trees' canonical wire, and its hash (projection 1).
let diGeometryWire (model: DI.Model) : string = DI.geometryWire model.Specimens
let diRosettaWire (model: DI.Model) : string = DI.rosettaWire model.Specimens
let diWireHash (model: DI.Model) : string = DI.wireHash model.Specimens

/// The specimens' state hash (projection 2).
let diStateHash (model: DI.Model) : string = DI.stateHash model.Specimens

/// The page's own verdicts over every row it has measured: one tree per state,
/// one theme per recipe, every replay at the same state.
let diVerdicts (model: DI.Model) : bool array =
  let v = DI.verdicts model.Rows
  [| v.Trees; v.Themes; v.Replays |]

let diRowCount (model: DI.Model) : int = List.length model.Rows

/// The newest row the page measured, as `[| tree; state; recipe; resolved |]`.
let diLastRow (model: DI.Model) : string array =
  match model.Rows with
  | r :: _ -> [| r.Wire; r.State; r.Recipe; r.Resolved |]
  | [] -> [||]

/// The page's own tree, encoded: it shows the design's hashes, so this one is
/// meant to move with the design.
let diPageWire (model: DI.Model) : string =
  DI.view model
  |> _.Tree
  |> Fuaran.UI.OpStream.Abstractions.CanonicalJson.encodeNode
