module Fuaran.Showcase.Charts3DPage

// ============================================================================
//  Three-Axis Charts — `Fuaran.UI.Charts3D` (Phase 3131) in pure
//  `Fuaran.UI` + `Fuaran.MVU` with zero WebGL.
//
//  Every 3D chart lowers deterministically onto `Fuaran.UI.Drawing3D` (`AxisBox`
//  back-walls, ticks, perspective projection, and painter's depth order) and
//  2D `Fuaran.UI.Charts` colour ramps, producing a pure `NodeKind.Drawing`
//  tree accompanied by an accessible verbal `Summary` and `ChartTable`:
//
//    1. `Data3D.Surface`: 9 × 9 catalytic reactor response surface
//       (Temperature 180..340 °C × Pressure 1.0..5.0 bar -> Yield %), toggling
//       between `SurfacePaint.ByValue` (colour-keyed, unshaded so colours never
//       falsify readings) and `.WithShading("#3b82f6")` (monochrome directional
//       form shading), plus optional `Reading.Missing` / `Reading.Withheld`
//       grid holes and an isolated corner reading dot.
//    2. `Data3D.Points`: 32 experimental reactor batch runs in 3D space
//       (Temperature × Pressure × Residence time) coloured by 4th-variable
//       Selectivity (%) with floor stems and 2 `.Withhold()` batches counted
//       in the summary and table without being drawn.
//    3. `Data3D.Slice`: Interactive cross-sections across `SliceAcross.X`,
//       `SliceAcross.Y`, and `SliceAcross.Z` through a 17 × 17 × 17 signed-
//       distance torus field (`DistanceGrid`), drawing the diverging distance
//       sheet and the marched `d = 0` zero-contour isoline.
//
//  Pointer drag, touch drag, and keyboard arrow turning run declaratively
//  through `Chart3DSpec.WithTurning("c3d.turn")` and `chart.NodeFrom`.
// ============================================================================

open System
open Fuaran.Core
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Charts3D
open Fuaran.UI.Renderer
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

[<Literal>]
let TurnKey = "c3d.turn"

let DefaultYaw = -0.62
let DefaultPitch = 0.48

[<RequireQualifiedAccess>]
type SceneKind =
  | Surface
  | Points
  | Slice

[<RequireQualifiedAccess>]
type SurfacePaintMode =
  | ByValue
  | ShadedForm

type SceneConfig =
  { Kind: SceneKind
    PaintMode: SurfacePaintMode
    SurfaceGaps: bool
    DivergingRamp: bool
    SliceAxis: SliceAcross
    SliceLayer: int }

let defaultConfig: SceneConfig =
  { Kind = SceneKind.Surface
    PaintMode = SurfacePaintMode.ByValue
    SurfaceGaps = true
    DivergingRamp = false
    SliceAxis = SliceAcross.Z
    SliceLayer = 8 }

// ─── 1. Catalytic response surface (`Data3D.Surface`) ────────────────────────

let surfaceTemps: float array = [| for i in 0..8 -> 180.0 + float i * 20.0 |]
let surfacePressures: float array = [| for j in 0..8 -> 1.0 + float j * 0.5 |]

let buildSurfaceData (withGaps: bool) : Data3D =
  let readings =
    Array.init surfacePressures.Length (fun j ->
      Array.init surfaceTemps.Length (fun i ->
        let tNorm = (surfaceTemps.[i] - 270.0) / 55.0
        let pNorm = (surfacePressures.[j] - 3.2) / 1.4

        let ridge =
          88.5 * exp (-0.42 * (tNorm * tNorm + pNorm * pNorm - 0.45 * tNorm * pNorm))

        let yieldPct = Math.Round(12.0 + ridge, 1)

        if withGaps then
          // Surround corner `(0, 8)` with Missing holes `(1, 8)`, `(0, 7)`, `(1, 7)`
          // so `(0, 8)` stands in no 4-corner cell and `Charts3D` draws it as an isolated dot;
          // withhold `(4, 4)` by disclosure gate.
          if (i = 1 && j = 8) || (i = 0 && j = 7) || (i = 1 && j = 7) then
            Reading.Missing
          elif i = 4 && j = 4 then
            Reading.Withheld
          else
            Reading.Value yieldPct
        else
          Reading.Value yieldPct))

  Data3D.Surface(surfaceTemps, surfacePressures, readings)

// ─── 2. 4D reactor batch point cloud (`Data3D.Points`) ───────────────────────

let batchPoints: Point array =
  [| for k in 0..31 ->
       let u = float k / 31.0
       let angle = float k * 0.78
       let temp = Math.Round(190.0 + 140.0 * u, 1)
       let pressure = Math.Round(1.3 + 3.4 * (0.5 + 0.45 * sin angle), 2)
       let residence = Math.Round(1.8 + 6.2 * (0.5 + 0.45 * cos (angle * 0.85)), 2)

       let selectivity =
         Math.Round(64.0 + 31.0 * exp (-((u - 0.62) * (u - 0.62)) / 0.14) - 4.0 * abs (sin angle), 1)

       let pt =
         Point.At(temp, pressure, residence).WithValue(selectivity).WithName(sprintf "Batch R-%02d" (k + 1))

       if k = 11 || k = 25 then pt.Withhold() else pt |]

// ─── 3. 17 × 17 × 17 signed-distance torus field (`Data3D.Slice`) ────────────

let SliceGridSize = 17

let torusGrid: DistanceGrid =
  let coords =
    [| for i in 0 .. SliceGridSize - 1 -> -2.0 + 4.0 * float i / float (SliceGridSize - 1) |]

  let majorR = 1.12
  let minorR = 0.48

  let distances =
    [| for k in 0 .. coords.Length - 1 do
         let z = coords.[k]

         for j in 0 .. coords.Length - 1 do
           let y = coords.[j]

           for i in 0 .. coords.Length - 1 do
             let x = coords.[i]
             let radial = sqrt (x * x + y * y) - majorR
             yield Math.Round(sqrt (radial * radial + z * z) - minorR, 4) |]

  { X = coords
    Y = coords
    Z = coords
    Distances = distances }

// ─── Build `Chart3D` for any `SceneConfig` ───────────────────────────────────

let buildChart3D (cfg: SceneConfig) : Chart3D =
  let rampOpt =
    if cfg.DivergingRamp then
      Some(ChartScale.Diverging(Some 55.0, None, None))
    else
      Some(ChartScale.Sequential(None, None))

  match cfg.Kind with
  | SceneKind.Surface ->
    let baseSpec =
      Chart3DSpec
        .Titled(
          (match cfg.PaintMode with
           | SurfacePaintMode.ByValue -> "Catalyst Yield Surface · Colour by Value (%)"
           | SurfacePaintMode.ShadedForm -> "Catalyst Yield Surface · Directional Form Shading"),
          "Temperature (°C)",
          "Pressure (bar)",
          "Yield (%)"
        )
        .WithView(DefaultYaw, DefaultPitch)
        .WithTurning(TurnKey)
        .WithFormats(Some(Format.Number(Some 0)), Some(Format.Number(Some 1)), Some(Format.Number(Some 1)))

    let spec =
      match cfg.PaintMode with
      | SurfacePaintMode.ByValue ->
        match rampOpt with
        | Some s -> baseSpec.WithScale(s)
        | None -> baseSpec
      | SurfacePaintMode.ShadedForm -> baseSpec.WithShading("#3b82f6")

    Chart3D.Create(spec, buildSurfaceData cfg.SurfaceGaps)

  | SceneKind.Points ->
    let spec =
      Chart3DSpec
        .Titled(
          "Reactor Trial Cloud · 4D Selectivity & Floor Stems",
          "Temperature (°C)",
          "Pressure (bar)",
          "Residence (s)"
        )
        .WithColourTitle("Selectivity (%)")
        .WithView(DefaultYaw, DefaultPitch)
        .WithTurning(TurnKey)
        .WithFormats(Some(Format.Number(Some 0)), Some(Format.Number(Some 1)), Some(Format.Number(Some 1)))

    let specWithScale =
      if cfg.DivergingRamp then
        spec.WithScale(ChartScale.Diverging(Some 80.0, None, None))
      else
        spec

    Chart3D.Create(specWithScale, Data3D.Points batchPoints)

  | SceneKind.Slice ->
    let clampedLayer = max 0 (min (SliceGridSize - 1) cfg.SliceLayer)

    let axisWord =
      match cfg.SliceAxis with
      | SliceAcross.X -> "X"
      | SliceAcross.Y -> "Y"
      | SliceAcross.Z -> "Z"

    let spec =
      Chart3DSpec
        .Titled(sprintf "Signed-Distance Torus · Slice Across %s (d = 0 Contour)" axisWord, "X (m)", "Y (m)", "Z (m)")
        .WithColourTitle("Signed distance d (m)")
        .WithView(DefaultYaw, DefaultPitch)
        .WithTurning(TurnKey)
        .WithFormats(Some(Format.Number(Some 1)), Some(Format.Number(Some 1)), Some(Format.Number(Some 1)))

    Chart3D.Create(spec, Data3D.Slice(torusGrid, cfg.SliceAxis, clampedLayer))

// ─── MVU model & scope-store camera subscription ─────────────────────────────

type private TurnAngles = { Yaw: float; Pitch: float }

type private Model =
  { ScopeId: string
    Config: SceneConfig
    Turn: Map<string, float> }

[<RequireQualifiedAccess>]
type private Msg =
  | SetKind of SceneKind
  | SetPaintMode of SurfacePaintMode
  | SetSurfaceGaps of bool
  | SetDiverging of bool
  | SetSliceAxis of SliceAcross
  | StepSliceLayer of delta: int
  | SetSliceLayer of layer: int
  | TurnChanged of Map<string, float>
  | NoOp

let private turnKeys: Set<string> =
  Set.ofList [ TurnKey + ".yaw"; TurnKey + ".pitch" ]

let private readTurnSnapshot (snap: Map<string, obj>) : Map<string, float> =
  let tryNum (k: string) =
    match Map.tryFind k snap with
    | Some(:? float as f) when not (Double.IsNaN f || Double.IsInfinity f) -> Some(k, f)
    | Some(:? int as n) -> Some(k, float n)
    | _ -> None

  [ TurnKey + ".yaw"; TurnKey + ".pitch" ] |> List.choose tryNum |> Map.ofList

let private uiButton (id: string) (label: string) (active: bool) (action: Action<'msg>) : Node<'msg> =
  let ctor =
    if active then
      Fuaran.primaryButton
    else
      Fuaran.secondaryButton

  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        OnClick = action }

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private setViewAction (yaw: float) (pitch: float) : Action<'msg> =
  Action.chain
    [ Action.setState (TurnKey + ".yaw") (JFloat yaw)
      Action.setState (TurnKey + ".pitch") (JFloat pitch) ]

let private view (model: Model) : Node<Msg> =
  let cfg = model.Config
  let chart = buildChart3D cfg
  let readKey (k: string) = Map.tryFind k model.Turn
  let drawingNode: Node<Msg> = chart.NodeFrom("c3d-drawing", readKey)

  let curYaw = readKey (TurnKey + ".yaw") |> Option.defaultValue DefaultYaw
  let curPitch = readKey (TurnKey + ".pitch") |> Option.defaultValue DefaultPitch

  let modeBar =
    uiRow
      "c3d-mode-row"
      8
      [ uiButton
          "c3d-kind-surface"
          "Data3D.Surface (response sheet)"
          (cfg.Kind = SceneKind.Surface)
          (Action.dispatch (Msg.SetKind SceneKind.Surface))
        uiButton
          "c3d-kind-points"
          "Data3D.Points (4D batch cloud)"
          (cfg.Kind = SceneKind.Points)
          (Action.dispatch (Msg.SetKind SceneKind.Points))
        uiButton
          "c3d-kind-slice"
          "Data3D.Slice (distance field & d = 0 contour)"
          (cfg.Kind = SceneKind.Slice)
          (Action.dispatch (Msg.SetKind SceneKind.Slice)) ]

  let sceneControls =
    match cfg.Kind with
    | SceneKind.Surface ->
      uiRow
        "c3d-surface-controls"
        8
        [ uiButton
            "c3d-paint-value"
            "ByValue colour key"
            (cfg.PaintMode = SurfacePaintMode.ByValue)
            (Action.dispatch (Msg.SetPaintMode SurfacePaintMode.ByValue))
          uiButton
            "c3d-paint-shaded"
            "Shaded monochrome form"
            (cfg.PaintMode = SurfacePaintMode.ShadedForm)
            (Action.dispatch (Msg.SetPaintMode SurfacePaintMode.ShadedForm))
          uiButton
            "c3d-gaps-toggle"
            (if cfg.SurfaceGaps then
               "Missing + Withheld + isolated dot: ON"
             else
               "Missing + Withheld + isolated dot: OFF")
            cfg.SurfaceGaps
            (Action.dispatch (Msg.SetSurfaceGaps(not cfg.SurfaceGaps)))
          uiButton
            "c3d-ramp-toggle"
            (if cfg.DivergingRamp then
               "Diverging ramp"
             else
               "Sequential ramp")
            cfg.DivergingRamp
            (Action.dispatch (Msg.SetDiverging(not cfg.DivergingRamp))) ]

    | SceneKind.Points ->
      uiRow
        "c3d-points-controls"
        8
        [ uiButton
            "c3d-pts-seq"
            "Sequential selectivity ramp"
            (not cfg.DivergingRamp)
            (Action.dispatch (Msg.SetDiverging false))
          uiButton "c3d-pts-div" "Diverging around 80%" cfg.DivergingRamp (Action.dispatch (Msg.SetDiverging true)) ]

    | SceneKind.Slice ->
      let levelCoord = torusGrid.X.[cfg.SliceLayer]

      uiRow
        "c3d-slice-controls"
        8
        [ uiButton
            "c3d-axis-x"
            "Across X"
            (cfg.SliceAxis = SliceAcross.X)
            (Action.dispatch (Msg.SetSliceAxis SliceAcross.X))
          uiButton
            "c3d-axis-y"
            "Across Y"
            (cfg.SliceAxis = SliceAcross.Y)
            (Action.dispatch (Msg.SetSliceAxis SliceAcross.Y))
          uiButton
            "c3d-axis-z"
            "Across Z"
            (cfg.SliceAxis = SliceAcross.Z)
            (Action.dispatch (Msg.SetSliceAxis SliceAcross.Z))
          uiButton "c3d-layer-prev" "− Layer" false (Action.dispatch (Msg.StepSliceLayer -1))
          Fuaran.badge
            "c3d-layer-badge"
            { Label = TextSource.Literal(sprintf "Layer %d / %d (%.2f m)" cfg.SliceLayer (SliceGridSize - 1) levelCoord) }
          |> Node.withTone ToneVariant.Info
          uiButton "c3d-layer-next" "+ Layer" false (Action.dispatch (Msg.StepSliceLayer 1))
          uiButton "c3d-layer-mid" "Midplane (0.00 m)" (cfg.SliceLayer = 8) (Action.dispatch (Msg.SetSliceLayer 8)) ]

  let cameraRow =
    uiRow
      "c3d-camera-row"
      8
      [ uiButton "c3d-cam-front" "Front-left" false (setViewAction DefaultYaw DefaultPitch)
        uiButton "c3d-cam-right" "Front-right" false (setViewAction 0.68 0.44)
        uiButton "c3d-cam-high" "High overview" false (setViewAction -0.45 1.05)
        uiButton "c3d-cam-low" "Low grazing" false (setViewAction -0.82 0.16)
        Fuaran.badge
          "c3d-angle-badge"
          { Label = TextSource.Literal(sprintf "yaw %.2f rad · pitch %.2f rad" curYaw curPitch) } ]

  let stageRegion =
    ExhibitPatterns.region
      "c3d-stage"
      "Pure-SVG three-axis chart (Fuaran.UI.Charts3D)"
      "Drag horizontally or vertically on the plot (or focus it and press arrow keys) to turn the AxisBox; double-click or press 0 to return to the author's viewpoint."
      [ uiStack "c3d-stage-stack" 12 [ modeBar; sceneControls; drawingNode; cameraRow ] ]

  let summaryReadout =
    ExhibitPatterns.region
      "c3d-summary-panel"
      "Accessible verbal summary (chart.Summary)"
      "Written onto the lowered Drawing's description for screen readers and static no-JS HTML."
      [ Fuaran.callout
          "c3d-summary-callout"
          { Defaults.callout with
              Heading = Some(TextSource.Literal "Generated Chart3D summary")
              Body = TextSource.Literal chart.Summary }
        |> Node.withTone ToneVariant.Info
        Fuaran.fact "c3d-turn-keys" "Turning StateStore keys" (String.concat ", " chart.StateKeys) ]

  let tableReadout =
    match chart.Table with
    | Some tbl ->
      let previewRows = tbl.Rows |> List.truncate 10

      ExhibitPatterns.region
        "c3d-table-panel"
        (sprintf "Accessible Chart3D.Table (%d total rows)" tbl.RowCount)
        "First 10 rows of the companion data table (withheld cells appear blank while counted in the summary above)."
        [ Fuaran.table
            "c3d-data-table"
            { Defaults.table<Msg> with
                Headers = tbl.Columns |> List.map TextSource.Literal
                Rows = previewRows |> List.map (List.map TextSource.Literal) } ]
    | None ->
      ExhibitPatterns.region "c3d-table-panel" "Chart3D.Table" "" [ Fuaran.text "c3d-no-table" "Chart refused." ]

  Exhibit.shellTree
    "charts-3d"
    "Three-Axis Charts"
    "Data with three real axes — response surfaces (Data3D.Surface), 4D point clouds (Data3D.Points), and signed-distance cross-sections with marched zero-contours (Data3D.Slice) — lowered deterministically by Fuaran.UI.Charts3D into pure inline SVG Drawing nodes with zero WebGL."
    [ ExhibitPatterns.scientificInstrument "c3d-instrument" stageRegion [ summaryReadout; tableReadout ]
      Exhibit.wireDrawerTree
        "c3d-wire"
        "Canonical wire JSON — the lowered NodeKind.Drawing emitted by Chart3D.NodeFrom"
        (CJson.encodeNode drawingNode) ]
    [ Exhibit.Claim.Verified
        "Data3D.Surface paints cells far-to-near from the camera eye (exact hidden-surface removal for single-valued sheets), keeping ByValue colour-keyed cells unshaded so lighting never falsifies a reading while supporting monochrome directional shading via WithShading."
      Exhibit.Claim.Verified
        "Reading.Missing and Reading.Withheld leave honest holes in the surface (drawing an isolated reading surrounded by holes as a corner dot), while withheld readings and withheld cloud points are counted in chart.Summary and blanked in chart.Table."
      Exhibit.Claim.Verified
        "Data3D.Slice cuts a 3D DistanceGrid across X, Y, or Z and marches every 4-corner cell to overlay the exact d = 0 zero-contour isoline."
      Exhibit.Claim.Verified
        "Chart3DSpec.WithTurning wires Camera3D.manipulation over '<key>.yaw' and '<key>.pitch' in StateStore so pointer drag, touch drag, and keyboard turning re-project Chart3D.NodeFrom with zero custom pointer handlers."
      Exhibit.Claim.Limit
        "Chart3DLimits caps surfaces and slices at 2,500 cells and clouds at 2,500 points so every figure remains compact enough to ship as static server-rendered HTML/SVG." ]

[<RequireQualifiedAccess>]
type private Resource = Camera of scopeId: string

let private pageId = "charts-3d"

let private startResource (_key: ResourceKey) (Resource.Camera scopeId) : Started<Msg> =
  { Invocation =
      { Kind = pageId + "/camera"
        Args = Some scopeId
        Destination = Local }
    Start =
      fun emit ->
        let inst = StateStore.forScope scopeId

        let unsub =
          inst.SubscribeKeys(turnKeys, fun () -> emit "camera" (Msg.TurnChanged(readTurnSnapshot (inst.Snapshot()))))

        { new IDisposable with
            member _.Dispose() = unsub () } }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  let cfg = model.Config

  let nextCfg =
    match msg with
    | Msg.SetKind k -> { cfg with Kind = k }
    | Msg.SetPaintMode pm -> { cfg with PaintMode = pm }
    | Msg.SetSurfaceGaps on -> { cfg with SurfaceGaps = on }
    | Msg.SetDiverging on -> { cfg with DivergingRamp = on }
    | Msg.SetSliceAxis ax -> { cfg with SliceAxis = ax }
    | Msg.StepSliceLayer delta ->
      { cfg with
          SliceLayer = max 0 (min (SliceGridSize - 1) (cfg.SliceLayer + delta)) }
    | Msg.SetSliceLayer layer ->
      { cfg with
          SliceLayer = max 0 (min (SliceGridSize - 1) layer) }
    | Msg.TurnChanged _
    | Msg.NoOp -> cfg

  match msg with
  | Msg.TurnChanged turn -> { model with Turn = turn }, []
  | _ -> { model with Config = nextCfg }, []

let private componentSpec: Component<string, Model, Msg, NoEffect, Resource, TreeView<Msg>> =
  { Init =
      fun scopeId ->
        { ScopeId = scopeId
          Config = defaultConfig
          Turn = Map.empty },
        []
    Update = update
    Resources = fun model -> Map [ ResourceKey [ "camera"; model.ScopeId ], Resource.Camera model.ScopeId ]
    View = view >> TreeView.ofTree }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erase (fun _ -> invalidOp "charts-3d declares no commands") startResource componentSpec
  |> ChildBody.mapView (TreeView.map box)
