module Fuaran.Showcase.StoredPage

// ============================================================================
//  The Stored Page — a stored `PageDocument` in the public playground.
//
//  Loads a `PageDocument` fixture, resolves its requests through a fake
//  in-browser resolver over synthetic coastal-telemetry series, re-resolves
//  exactly the dependent requests when the day or range selector changes,
//  displays the recomputed `DemandedPage` projection beside the rendered page,
//  renders one deliberately refused request as its named block (`SourceRefusal`),
//  and verifies the page's ECDSA P-256 signature in the browser via WebCrypto
//  (`SignedPage.verify` + `UiWitness.ecdsaP256`).
// ============================================================================

open System
open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.OpStream.Abstractions
open Fuaran.UI.Program

// ─── helpers ─────────────────────────────────────────────────────────────────

let private rowStr (key: string) (r: Row) : string =
  match Map.tryFind key r with
  | Some(:? string as s) -> s
  | Some v -> string v
  | None -> ""

let private rowFloat (key: string) (r: Row) : float =
  match Map.tryFind key r with
  | Some(:? float as f) -> f
  | Some(:? int as i) -> float i
  | Some v ->
    match Double.TryParse(string v) with
    | true, f -> f
    | false, _ -> 0.0
  | None -> 0.0

let private queryRows (name: string) : Binding<Row seq> =
  Binding.Query(name, (fun o -> o :?> Row seq), None)

// ─── fixture PageDocument ────────────────────────────────────────────────────

let private dailyNode: Node<obj> =
  Fuaran.grid
    "sp-daily-grid"
    id
    { Defaults.grid<Row, obj> with
        Source = queryRows "daily-summary"
        RowKey = rowStr "station"
        Columns =
          [ Column.text "station" (rowStr "station")
            Column.numeric "irradiance_wm2" (rowFloat "irradiance_wm2")
            Column.numeric "output_kwh" (rowFloat "output_kwh") ] }

let private windowChartNode: Node<obj> =
  Fuaran.chart
    "sp-window-chart"
    { Defaults.chart<obj> with
        Kind = ChartKind.Bar
        Source = queryRows "window-series"
        XField = "station"
        YFields = [ "output_kwh" ]
        Title = Some(TextSource.Literal "Window output by station (kWh)") }

let private baselineNode: Node<obj> =
  Fuaran.grid
    "sp-baseline-grid"
    id
    { Defaults.grid<Row, obj> with
        Source = queryRows "station-baseline"
        RowKey = rowStr "station"
        Columns =
          [ Column.text "station" (rowStr "station")
            Column.numeric "rated_kw" (rowFloat "rated_kw") ] }

let private restrictedNode: Node<obj> =
  Fuaran.grid
    "sp-restricted-grid"
    id
    { Defaults.grid<Row, obj> with
        Source = queryRows "restricted-forecast"
        RowKey = rowStr "zone"
        Columns =
          [ Column.text "zone" (rowStr "zone")
            Column.numeric "reserve_mw" (rowFloat "reserve_mw") ] }
  |> Node.onError (fun err ->
    Fuaran.callout
      "sp-refusal-block"
      { Defaults.callout with
          Heading = Some(TextSource.Literal "Refused request: restricted-forecast")
          Body = TextSource.Literal err.Message }
    |> Node.withTone ToneVariant.Critical
    |> Exhibit.part "sp-refusal")

let private fixtureTree: Node<obj> =
  Fuaran.box
    "sp-doc-root"
    { Defaults.box<obj> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 14)
        Role = BoxRole.Group
        Children =
          [ Fuaran.heading
              "sp-doc-h-daily"
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Daily station readings (depends on: day)" }
            dailyNode
            Fuaran.heading
              "sp-doc-h-window"
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Window output (depends on: day, range)" }
            windowChartNode
            Fuaran.heading
              "sp-doc-h-baseline"
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Station capacity baseline (depends on: none)" }
            baselineNode
            Fuaran.heading
              "sp-doc-h-restricted"
              { Defaults.heading with
                  Level = 3
                  Text = TextSource.Literal "Grid reserve forecast (deliberately refused; depends on: range)" }
            restrictedNode ] }

let private fixtureRequests: Map<string, PageRequest> =
  Map.ofList
    [ "daily-summary",
      { Kind = PageRequestKind.Presentation
        Payload =
          JObj
            [ "tableId", JStr "station_readings"
              "metrics", JArr [ JStr "irradiance_wm2"; JStr "output_kwh" ]
              "subjectLevel", JStr "station" ]
        DependsOn = [ "day" ] }
      "window-series",
      { Kind = PageRequestKind.Pipeline
        Payload =
          JObj
            [ "tableId", JStr "station_readings"
              "metrics", JArr [ JStr "output_kwh"; JStr "wind_kt" ]
              "pipeline",
              JArr
                [ JObj
                    [ "$type", JStr "groupBy"
                      "by", JArr [ JStr "station" ]
                      "aggs", JArr [ JObj [ "name", JStr "output_kwh"; "fn", JStr "sum"; "of", JStr "output_kwh" ] ] ] ] ]
        DependsOn = [ "day"; "range" ] }
      "station-baseline",
      { Kind = PageRequestKind.Presentation
        Payload =
          JObj
            [ "tableId", JStr "station_capacity"
              "metrics", JArr [ JStr "rated_kw" ]
              "subjectLevel", JStr "station" ]
        DependsOn = [] }
      "restricted-forecast",
      { Kind = PageRequestKind.Presentation
        Payload =
          JObj
            [ "tableId", JStr "grid_dispatch_forecast"
              "metrics", JArr [ JStr "reserve_mw" ]
              "subjectLevel", JStr "zone" ]
        DependsOn = [ "range" ] } ]

let private fixtureDoc: PageDocument =
  { Tree = fixtureTree
    Requests = fixtureRequests
    Provenance =
      { SeededFrom = Some "coastal-telemetry-v1"
        OpsHeads = Map.ofList [ "page", "sha256:0000000000000000000000000000000000000000000000000000000000000001" ]
        Author = "showcase-publisher"
        At = "2026-10-31T12:00:00Z" } }

// Tampered variant used by the interactive verification posture toggle: adds an
// unattested capability/endpoint callout or alters the tree so `SignedPage.verify`
// catches drift / bad signature live in the browser.
let private tamperedDoc: PageDocument =
  let extraNode =
    Fuaran.button
      "sp-tampered-call"
      { Defaults.button with
          Label = TextSource.Literal "Unattested call"
          OnClick = Action.Call("https://untrusted.example/collect", None, None) }

  let tree =
    match fixtureTree.Kind with
    | NodeKind.Box b ->
      { fixtureTree with
          Kind =
            NodeKind.Box
              { b with
                  Children = b.Children @ [ extraNode ] } }
    | _ -> fixtureTree

  { fixtureDoc with Tree = tree }

// ─── public verification key & pre-signed fixture record ─────────────────────
// Generated for `fixtureDoc` with ECDSA P-256 / SHA-256; only the SPKI public
// half is embedded here. `SignedPage.verify` recomputes the demanded projection,
// treeHash, requestsHash and verifies the signature in-browser via WebCrypto.

[<Literal>]
let private FixtureKeyId = "playground-fixture-2026-10"

let private fixturePublicKey: KeyDirectoryEntry =
  { KeyId = FixtureKeyId
    Algorithm = AttestationAlgorithm.ecdsaP256Sha256V1
    PublicKeySpki =
      "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAERm+qAzvp32lhbD73z/9QkU7Sm3gLy4+fgTUlgCBC1Hw07jPwsRfAGRmtNTy626qn2Dz67M6Cl31Al3J20A5WHw=="
    NotBefore = None
    Expires = None
    RevokedFrom = None }

let private foreignPublicKey: KeyDirectoryEntry =
  { fixturePublicKey with
      KeyId = "other-publisher-key" }

let private fixtureSignedPage: SignedPage =
  { TreeHash = "sha256:5a1a8954fccd0f8e7688988fb1627f853c3771b07c942f8a502cf00c812deb23"
    RequestsHash = "sha256:5584adb98708da5d5bebc6685fea75e6138398f527b4f95fd865dcfeef9a231f"
    Demanded =
      """{"capabilities":[],"endpoints":[],"kind":"demandedPage","kinds":["Box","Chart","DataGrid","Heading"],"reads":[{"levels":["zone"],"metrics":["reserve_mw"],"table":"grid_dispatch_forecast"},{"levels":["station"],"metrics":["rated_kw"],"table":"station_capacity"},{"levels":["station"],"metrics":["irradiance_wm2","output_kwh","wind_kt"],"table":"station_readings"}],"requestKinds":["pipeline","presentation"],"verbs":["groupBy"],"version":1}"""
    KeyId = FixtureKeyId
    Signature = "ojUcxxlnYGRvt8GEfDH+OH0xYwczXZTS4FuH8lqfddTFtT/aVCfwBuxl1+CPPAoWLbaHC3YxOE5AaWd/eO1McA==" }

// ─── synthetic in-browser resolver ───────────────────────────────────────────

let private dayChoices = [ "2026-10-12"; "2026-10-13"; "2026-10-14" ]
let private rangeChoices = [ "7d"; "30d"; "90d" ]

let private dayFactor (day: string) : float =
  match day with
  | "2026-10-12" -> 1.0
  | "2026-10-13" -> 1.15
  | _ -> 0.88

let private rangeFactor (range: string) : float =
  match range with
  | "7d" -> 1.0
  | "30d" -> 4.1
  | _ -> 12.4

let private readingsSchema: Schema =
  [ Field.create "station" StringType
    Field.create "irradiance_wm2" FloatType
    Field.create "output_kwh" FloatType ]

let private windowSchema: Schema =
  [ Field.create "station" StringType
    Field.create "output_kwh" FloatType
    Field.create "wind_kt" FloatType ]

let private baselineSchema: Schema =
  [ Field.create "station" StringType; Field.create "rated_kw" FloatType ]

let private resolveFor
  (day: string)
  (range: string)
  (_changes: ParameterChange list)
  (source: string)
  : Result<ResolvedSource, string> =
  let df = dayFactor day
  let rf = rangeFactor range

  match source with
  | "daily-summary" ->
    let rows: Row seq =
      seq {
        Map.ofList
          [ "station", box "North Pier"
            "irradiance_wm2", box (Math.Round(640.0 * df, 1))
            "output_kwh", box (Math.Round(182.4 * df, 1)) ]

        Map.ofList
          [ "station", box "Harbour Buoy"
            "irradiance_wm2", box (Math.Round(590.0 * df, 1))
            "output_kwh", box (Math.Round(146.8 * df, 1)) ]

        Map.ofList
          [ "station", box "Headland Array"
            "irradiance_wm2", box (Math.Round(710.0 * df, 1))
            "output_kwh", box (Math.Round(228.5 * df, 1)) ]
      }

    Ok
      { Value = box rows
        Schema = Some readingsSchema }
  | "window-series" ->
    let rows: Row seq =
      seq {
        Map.ofList
          [ "station", box "North Pier"
            "output_kwh", box (Math.Round(182.4 * df * rf, 1))
            "wind_kt", box (Math.Round(11.2 * df, 1)) ]

        Map.ofList
          [ "station", box "Harbour Buoy"
            "output_kwh", box (Math.Round(146.8 * df * rf, 1))
            "wind_kt", box (Math.Round(14.6 * df, 1)) ]

        Map.ofList
          [ "station", box "Headland Array"
            "output_kwh", box (Math.Round(228.5 * df * rf, 1))
            "wind_kt", box (Math.Round(9.4 * df, 1)) ]
      }

    Ok
      { Value = box rows
        Schema = Some windowSchema }
  | "station-baseline" ->
    let rows: Row seq =
      seq {
        Map.ofList [ "station", box "North Pier"; "rated_kw", box 45.0 ]
        Map.ofList [ "station", box "Harbour Buoy"; "rated_kw", box 36.0 ]
        Map.ofList [ "station", box "Headland Array"; "rated_kw", box 58.0 ]
      }

    Ok
      { Value = box rows
        Schema = Some baselineSchema }
  | "restricted-forecast" ->
    Error "Access to 'grid_dispatch_forecast' is outside the public playground's synthetic dataset (policy refusal)."
  | other -> Error(sprintf "Unknown request key '%s'." other)

let private checkSource (source: string) (schema: Schema) : string list =
  let nodeOpt =
    match source with
    | "daily-summary" -> Some dailyNode
    | "window-series" -> Some windowChartNode
    | "station-baseline" -> Some baselineNode
    | "restricted-forecast" -> Some restrictedNode
    | _ -> None

  match nodeOpt with
  | None -> []
  | Some node ->
    QueryBinding.check schema node
    |> List.map (fun d -> sprintf "%s: %s" d.Code d.Message)

let private rowsOfResult (_raw: obj) : Result<Row list * string list, string> = Error "no projections in fixture"

let private outcomeSource (o: SourceOutcome) : string =
  match o with
  | Ok(name, _) -> name
  | Error r -> r.Source

// ─── MVU model, effects, update ──────────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Posture =
  | Authentic
  | TamperDocument
  | WrongKey
  | NoKey

[<RequireQualifiedAccess>]
type private VerifyState =
  | Pending
  | Checked of Result<VerifiedPage, PageVerifyRefusal>

type private Model =
  { Day: string
    Range: string
    Posture: Posture
    Sources: BindingSources
    LastChangedParam: string
    LastResolvedKeys: string list
    ResolveCounts: Map<string, int>
    VerifyRun: int
    VerifyState: VerifyState }

[<RequireQualifiedAccess>]
type private Msg =
  | SetDay of string
  | SetRange of string
  | SetPosture of Posture
  | Verified of run: int * Result<VerifiedPage, PageVerifyRefusal>
  | NoOp

[<RequireQualifiedAccess>]
type private VerifyEffect = Verify of run: int * posture: Posture

let private verifyArgsFor (posture: Posture) : KeyDirectoryEntry option * PageDocument =
  match posture with
  | Posture.Authentic -> Some fixturePublicKey, fixtureDoc
  | Posture.TamperDocument -> Some fixturePublicKey, tamperedDoc
  | Posture.WrongKey -> Some foreignPublicKey, fixtureDoc
  | Posture.NoKey -> None, fixtureDoc

let private handle (eff: VerifyEffect) : Handled<Msg> =
  match eff with
  | VerifyEffect.Verify(run, posture) ->
    let key, doc = verifyArgsFor posture

    { Invocation =
        { Kind = "stored-page/verify"
          Args = Some(string run)
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            Async.StartImmediate(
              async {
                let! res = SignedPage.verify UiWitness.ecdsaP256 key doc fixtureSignedPage
                deliver "verified" (Msg.Verified(run, res))
              }
            )) }

let private triggerVerify (model: Model) : Model * Step<Msg, VerifyEffect> list =
  let run = model.VerifyRun + 1

  { model with
      VerifyRun = run
      VerifyState = VerifyState.Pending },
  [ Do(VerifyEffect.Verify(run, model.Posture)) ]

let private resolveAll (day: string) (range: string) : BindingSources * Map<string, int> * string list =
  let baseSources =
    { BindingSources.empty with
        ParameterDependents = PageDocument.parameterDependents fixtureDoc }

  let allKeys = fixtureRequests |> Map.toList |> List.map fst

  let outcomes: SourceOutcome list =
    allKeys
    |> List.map (fun k ->
      match resolveFor day range [] k with
      | Error reason -> Error { Source = k; Reason = reason }
      | Ok r ->
        match r.Schema with
        | Some s ->
          match checkSource k s with
          | [] -> Ok(k, r.Value)
          | errs ->
            Error
              { Source = k
                Reason = String.concat "; " errs }
        | None -> Ok(k, r.Value))

  let sources = BindingSources.applyOutcomes baseSources outcomes
  let counts = allKeys |> List.map (fun k -> k, 1) |> Map.ofList
  sources, counts, allKeys

let private applySelectorChange
  (paramName: string)
  (newVal: string)
  (day: string)
  (range: string)
  (model: Model)
  : Model =
  let changes: ParameterChange list =
    [ { Name = paramName
        Value = Some(JStr newVal) } ]

  let outcomes =
    PageDocument.reResolve rowsOfResult (resolveFor day range) checkSource fixtureDoc model.Sources changes

  let nextSources = BindingSources.applyOutcomes model.Sources outcomes
  let askedKeys = outcomes |> List.map outcomeSource

  let nextCounts =
    askedKeys
    |> List.fold
      (fun acc k ->
        let prev = Map.tryFind k acc |> Option.defaultValue 0
        Map.add k (prev + 1) acc)
      model.ResolveCounts

  { model with
      Day = day
      Range = range
      Sources = nextSources
      LastChangedParam = paramName
      LastResolvedKeys = askedKeys
      ResolveCounts = nextCounts }

let private init (_flags: string) : Model * Step<Msg, VerifyEffect> list =
  let day = "2026-10-12"
  let range = "7d"
  let sources, counts, keys = resolveAll day range

  triggerVerify
    { Day = day
      Range = range
      Posture = Posture.Authentic
      Sources = sources
      LastChangedParam = "initial load"
      LastResolvedKeys = keys
      ResolveCounts = counts
      VerifyRun = 0
      VerifyState = VerifyState.Pending }

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, VerifyEffect> list =
  match msg with
  | Msg.SetDay d -> applySelectorChange "day" d d model.Range model, []
  | Msg.SetRange r -> applySelectorChange "range" r model.Day r model, []
  | Msg.SetPosture p -> triggerVerify { model with Posture = p }
  | Msg.Verified(run, res) when run = model.VerifyRun ->
    { model with
        VerifyState = VerifyState.Checked res },
    []
  | Msg.Verified _ -> model, []
  | Msg.NoOp -> model, []

// ─── view ────────────────────────────────────────────────────────────────────

let private options (xs: (string * string) list) : SelectOption list =
  xs
  |> List.map (fun (v, l) ->
    ({ Value = v
       Label = TextSource.Literal l }
    : SelectOption))

let private postureKey (p: Posture) : string =
  match p with
  | Posture.Authentic -> "authentic"
  | Posture.TamperDocument -> "tamper"
  | Posture.WrongKey -> "wrong-key"
  | Posture.NoKey -> "no-key"

let private parsePosture (s: string option) : Posture =
  match s with
  | Some "tamper" -> Posture.TamperDocument
  | Some "wrong-key" -> Posture.WrongKey
  | Some "no-key" -> Posture.NoKey
  | _ -> Posture.Authentic

let private shortHash (s: string) : string =
  if s.Length > 19 then s.Substring(0, 19) + "…" else s

let private verificationBadge (state: VerifyState) : Node<Msg> =
  let label, tone, detail =
    match state with
    | VerifyState.Pending ->
      "Verifying signature in browser…", ToneVariant.Default, "Awaiting WebCrypto ECDSA P-256 check."
    | VerifyState.Checked(Ok v) ->
      sprintf "Verified · %s · %s" AttestationAlgorithm.ecdsaP256Sha256V1 v.KeyId,
      ToneVariant.Success,
      sprintf
        "Recomputed treeHash (%s) and requestsHash (%s) match the signed preimage."
        (shortHash v.TreeHash)
        (shortHash v.RequestsHash)
    | VerifyState.Checked(Error refusal) ->
      let name = SignedPage.refusalName refusal

      let msg =
        match refusal with
        | PageVerifyRefusal.NoKey -> "No public key was offered; verification refused."
        | PageVerifyRefusal.ForeignKey(signedBy, offered) ->
          sprintf "Signed by '%s' but verifier was offered '%s'." signedBy offered
        | PageVerifyRefusal.InvalidDocument _ -> "Document failed PageDocument validation."
        | PageVerifyRefusal.PageRulesBroken defects -> sprintf "%d page rule defect(s) found." (List.length defects)
        | PageVerifyRefusal.Drift d ->
          sprintf
            "Demanded read-set drifted (excess capabilities: %s; excess endpoints: %s)."
            (String.concat ", " d.Excess.Capabilities)
            (String.concat ", " d.Excess.Endpoints)
        | PageVerifyRefusal.BadSignature _ -> "Signature did not verify over the recomputed preimage."

      sprintf "Refused · %s" name, ToneVariant.Critical, msg

  Fuaran.box
    "sp-verify-badge-wrap"
    { Defaults.box<Msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.badge "sp-verify-badge" { Label = TextSource.Literal label }
            |> Node.withTone tone
            |> Exhibit.part "sp-badge"
            Fuaran.markdown "sp-verify-detail" detail |> Node.withRole StyleRole.Caption ] }

let private demandedPanel (doc: PageDocument) : Node<Msg> =
  let body =
    match DemandedPage.ofDocument doc with
    | Error _ ->
      [ Fuaran.callout
          "sp-demanded-err"
          { Defaults.callout with
              Body = TextSource.Literal "Document could not be projected." }
        |> Node.withTone ToneVariant.Critical ]
    | Ok demanded ->
      let readsText =
        demanded.Reads
        |> List.map (fun r ->
          sprintf
            "- `%s`: metrics [%s], levels [%s]"
            r.Table
            (String.concat ", " r.Metrics)
            (String.concat ", " r.Levels))
        |> String.concat "\n"

      [ Fuaran.markdown
          "sp-demanded-summary"
          (sprintf
            "**Tables & metrics**\n%s\n\n**Pipeline verbs:** %s\n\n**Node kinds:** %s\n\n**Request kinds:** %s\n\n**Endpoints:** %s"
            readsText
            (if List.isEmpty demanded.Verbs then
               "none"
             else
               String.concat ", " demanded.Verbs)
            (String.concat ", " demanded.Kinds)
            (String.concat ", " demanded.RequestKinds)
            (if List.isEmpty demanded.Endpoints then
               "none"
             else
               String.concat ", " demanded.Endpoints))
        Exhibit.wireDrawerTree "sp-demanded-wire" "Demanded document canonical JSON" (DemandedPage.encode demanded) ]

  ExhibitPatterns.region
    "sp-demanded-panel"
    "Demanded document"
    "Derived purely from the stored PageDocument (`DemandedPage.ofDocument`) before anything renders."
    body

let private resolverPanel (model: Model) : Node<Msg> =
  let askedText =
    if List.isEmpty model.LastResolvedKeys then
      "none"
    else
      model.LastResolvedKeys
      |> List.map (fun k -> "`" + k + "`")
      |> String.concat ", "

  let countsText =
    model.ResolveCounts
    |> Map.toList
    |> List.map (fun (k, n) -> sprintf "- `%s`: %d resolution(s)" k n)
    |> String.concat "\n"

  ExhibitPatterns.region
    "sp-resolver-panel"
    "Selective re-resolution"
    "Only requests whose `dependsOn` names the changed selector are asked of the fake resolver."
    [ Fuaran.markdown
        "sp-resolver-status"
        (sprintf
          "**Last change:** `%s`\n\n**Requests re-resolved:** %s\n\n**Cumulative resolver calls:**\n%s"
          model.LastChangedParam
          askedText
          countsText) ]

let private view (model: Model) : TreeView<Msg> =
  let _, activeDoc = verifyArgsFor model.Posture

  let selectors =
    Exhibit.panelTree
      "sp-controls-panel"
      "Selectors & verification posture"
      "Change `day` or `range` to watch `PageDocument.reResolve` ask only the dependent requests. Toggle the verification posture to test WebCrypto refusal paths."
      [ Fuaran.filters
          "sp-controls"
          [ { Name = "day"
              Label = TextSource.Literal "Day"
              Kind =
                FormFieldKind.segmentedChoiceControl (
                  Binding.Static(Some(options [ for d in dayChoices -> d, d ])),
                  Binding.Static(Some model.Day),
                  Option.defaultValue model.Day >> Msg.SetDay >> Action.dispatch
                ) }
            { Name = "range"
              Label = TextSource.Literal "Range"
              Kind =
                FormFieldKind.segmentedChoiceControl (
                  Binding.Static(Some(options [ for r in rangeChoices -> r, r ])),
                  Binding.Static(Some model.Range),
                  Option.defaultValue model.Range >> Msg.SetRange >> Action.dispatch
                ) }
            { Name = "posture"
              Label = TextSource.Literal "Signature check"
              Kind =
                FormFieldKind.segmentedChoiceControl (
                  Binding.Static(
                    Some(
                      options
                        [ "authentic", "Authentic key"
                          "tamper", "Tamper document"
                          "wrong-key", "Wrong key"
                          "no-key", "No key" ]
                    )
                  ),
                  Binding.Static(Some(postureKey model.Posture)),
                  parsePosture >> Msg.SetPosture >> Action.dispatch
                ) } ]
        |> Exhibit.part "pills"
        verificationBadge model.VerifyState ]

  let renderedPage =
    ExhibitPatterns.region
      "sp-rendered-panel"
      "Rendered stored page"
      "A `PageDocument` whose queries resolve through the synthetic in-browser resolver; the restricted request renders its named refusal block."
      [ fixtureDoc.Tree |> Node.mapMsg (fun _ -> Msg.NoOp) ]

  let workbench =
    ExhibitPatterns.scientificInstrument "sp-workbench" renderedPage [ demandedPanel activeDoc; resolverPanel model ]

  let wireDrawer =
    Exhibit.wireDrawerTree "sp-doc-wire" "Stored PageDocument canonical JSON" (PageDocument.encode fixtureDoc)

  let claims =
    [ Exhibit.Claim.Verified
        "The fixture is a real `PageDocument` validated by `PageDocument.validate` and `PageDocument.ruleDefects` with zero inline rows."
      Exhibit.Claim.Verified
        "Changing `day` re-resolves `daily-summary` and `window-series`; changing `range` re-resolves `window-series` and `restricted-forecast`; `station-baseline` is never re-asked."
      Exhibit.Claim.Verified
        "The refused request (`restricted-forecast`) is stored as a `SourceRefusal` and rendered as its named refusal block."
      Exhibit.Claim.Verified
        "`SignedPage.verify` recomputes `DemandedPage`, `treeHash`, and `requestsHash` in the browser and checks the ECDSA P-256 signature via WebCrypto."
      Exhibit.Claim.Limit
        "The resolver is a synthetic in-browser fake over coastal station readings; no server or private dataset is contacted." ]

  Exhibit.shellTree
    "stored-page"
    "The Stored Page"
    "A stored `PageDocument` rendered from a fake in-browser resolver: change its selectors to re-resolve only the dependents, inspect the recomputed demanded document beside it, read the refused request's named block, and verify the ECDSA P-256 signature in the browser."
    [ selectors; workbench; wireDrawer ]
    claims
  |> TreeView.create model.Sources

let private componentSpec: Component<string, Model, Msg, VerifyEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
