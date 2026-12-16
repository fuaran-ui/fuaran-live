module Fuaran.Showcase.BringYourOwnTokens

// ============================================================================
//  Bring Your Own Tokens – intent, not implementation (Phase 3093).
//
//  Infinite Skins shows one tree wearing any design system. This page shows a
//  team that already HAS a design system adopting the language without
//  rewriting its tokens. The visitor pastes a block of CSS custom properties or
//  a DTCG `tokens.json`; the shipped projectors of `Fuaran.UI.ThemeManifest`
//  read it into a theme manifest; the visitor binds the tone roles and the
//  named roles to their own tokens; and the page shows four things, each the
//  output of shipped code:
//
//    1. the bridge stylesheet `ThemeBridge.tryEmitCss` writes, in literal mode;
//    2. its coverage report – mapped, refused, fell back, ingested but unbound;
//    3. the sample app below, rendered in that brand;
//    4. the style observer's WCAG derivation over the rendered app's real
//       computed colours (the read-back Infinite Skins uses).
//
//  THE SAFETY RULE. The pasted text is shown and parsed, never mounted. The
//  only values that reach the sample app are the bridge emitter's output, in
//  literal mode, where every token value meets the stylesheet floor (Phase
//  3091) and a value that fails it is omitted and named in the coverage
//  report. They reach it as a container-scoped theme on the sample app's own
//  stage, never `:root` and never a stylesheet, and the scope's grammar admits
//  each value again; a value it would refuse is counted on the stage. So a
//  pasted brand re-skins the sample and never the page around it.
//
//  A binding edit is a change to the manifest's role bindings and nothing
//  else: every output below is recomputed from the bound manifest alone.
// ============================================================================

open Fable.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.ThemeManifest
open Fuaran.UI.ThemeManifest.ThemeBridge
open Fuaran.UI.StyleObserver

// ─── Reading the paste ──────────────────────────────────────────────────────

/// Which projector reads the pasted text.
[<RequireQualifiedAccess>]
type Format =
  | CssCustomProperties
  | Dtcg

/// The longest paste the page reads, in UTF-16 code units. The DTCG path is
/// bounded by the manifest reader's own syntactic limits (`Decode.limits`); the
/// custom-property path (`Project.scanCssBlocks`) has no bound of its own, so
/// the page puts this one in front of BOTH projectors. A real token sheet is a
/// few kilobytes; this is room for a large one.
let MaxInputChars = 65536

/// Read the paste into a theme manifest through the shipped projector for its
/// format. `Error` names why nothing was read; it never throws.
let ingest (format: Format) (text: string) : Result<ThemeManifest, string> =
  if text.Length > MaxInputChars then
    Error(sprintf "The paste is %d characters; this page reads at most %d." text.Length MaxInputChars)
  else
    match format with
    | Format.CssCustomProperties -> Ok(Project.projectFromCssCustomProperties text)
    | Format.Dtcg -> Project.projectFromDtcg text

// ─── Role binding ───────────────────────────────────────────────────────────

/// The tone roles: a `Tone` binding fills that tone's foreground slot.
let toneRoles: ToneVariant list =
  [ ToneVariant.Default
    ToneVariant.Subdued
    ToneVariant.Brand
    ToneVariant.Success
    ToneVariant.Warning
    ToneVariant.Critical
    ToneVariant.Info ]

/// The named roles the bridge recognises, one per contract slot, each with
/// the synonym the bridge also reads for that slot (if any).
let namedRoles: (string * string option) list =
  [ "page-surface", Some "surface"
    "body-text", Some "text"
    "border", Some "divider"
    "muted-surface", Some "muted"
    "muted-text", None ]

/// Every role the page offers a binding for, in display order.
let bindableRoles: ManifestRole list =
  [ yield! toneRoles |> List.map ManifestRole.Tone
    yield! namedRoles |> List.map (fun (n, _) -> ManifestRole.Named n) ]

/// The visitor's binding edits. A role present here is the page's: `Some t`
/// binds it to token `t`, `None` leaves it unbound. A role absent here keeps
/// whatever the pasted file itself declared (a DTCG manifest may carry roles).
type Bindings = Map<ManifestRole, string option>

/// Apply the visitor's bindings to a projected manifest. The result differs
/// from the input in its `Roles` and nowhere else. A binding to a token the
/// manifest does not hold is dropped, so a stale choice cannot bind anything.
let bind (bindings: Bindings) (manifest: ThemeManifest) : ThemeManifest =
  let declared =
    manifest.Roles |> List.filter (fun b -> not (Map.containsKey b.Role bindings))

  let chosen =
    bindings
    |> Map.toList
    |> List.choose (fun (role, token) ->
      token
      |> Option.filter (fun t -> manifest.Tokens |> List.exists (fun x -> x.Name = t))
      |> Option.map (fun t -> { Role = role; TokenName = t }))

  { manifest with
      Roles = declared @ chosen }

/// The token a role is bound to in a manifest, if any.
let boundToken (role: ManifestRole) (manifest: ThemeManifest) : string option =
  manifest.Roles
  |> List.tryFind (fun b -> b.Role = role)
  |> Option.map _.TokenName

// ─── The bridge ─────────────────────────────────────────────────────────────

/// The selector the bridge writes its displayed stylesheet under. Fixed here;
/// never typed by the visitor. The stage itself is themed by scope, not by this
/// text.
[<Literal>]
let StageClass = "byot-stage"

let private options: BridgeOptions =
  { BridgeOptions.defaults with
      Scope = "." + StageClass
      Mode = EmitMode.Literal }

/// The bridge stylesheet and coverage report for a bound manifest.
let emit (manifest: ThemeManifest) : Result<BridgeResult, BridgeError> = ThemeBridge.tryEmitCss manifest options

/// The reference layer under the stage, written by the same emitter: an empty
/// manifest falls back on every contract variable, and the fallback entries
/// name each reference default, so re-emitting those defaults as tokens gives
/// the stage the values the coverage report says a fallback renders as. The
/// visitor's bridge is laid over it and overrides what it maps.
let private referenceResult: BridgeResult option =
  match emit ThemeManifest.empty with
  | Error _ -> None
  | Ok empty ->
    let tokens =
      empty.Coverage.Fallbacks
      |> List.map (fun f ->
        { Name = f.FuaranVar.Substring "--fuaran-".Length
          Type = ""
          Value = f.ReferenceDefault
          Description = None
          Role = None })

    emit
      { ThemeManifest.empty with
          Tokens = tokens }
    |> Result.toOption

/// The reference layer as the stylesheet text the emitter wrote.
let referenceLayer: string =
  referenceResult |> Option.map _.Css |> Option.defaultValue ""

/// The emitter's mapped declarations as theme-scope pairs.
let private declarations (result: BridgeResult) : (string * string) list =
  result.Coverage.Mapped |> List.map (fun m -> m.FuaranVar, m.Rhs)

/// The stage's theme scope: the reference layer, then the visitor's bridge over
/// it, each pair admitted by the scope's own grammar. The count is of pairs the
/// scope would refuse, which the page says aloud.
let stageScope (bridge: Result<BridgeResult, BridgeError>) : (string * string) list * int =
  let pairs =
    (referenceResult |> Option.map declarations |> Option.defaultValue [])
    @ (bridge |> Result.map declarations |> Result.defaultValue [])

  let merged = pairs |> Map.ofList |> Map.toList

  let kept =
    merged
    |> List.filter (fun (k, v) ->
      EmissionGrammar.isFuaranCustomPropertyName k
      && EmissionGrammar.isSafeThemeScopeValue v)

  kept, List.length merged - List.length kept

// ─── The presets ────────────────────────────────────────────────────────────

/// A token set the page loads so it shows a result before anything is pasted.
type Preset =
  { Label: string
    Format: Format
    Text: string
    Bindings: (ManifestRole * string) list }

let private cssBindings: (ManifestRole * string) list =
  [ ManifestRole.Tone ToneVariant.Default, "ink"
    ManifestRole.Tone ToneVariant.Subdued, "slate"
    ManifestRole.Tone ToneVariant.Brand, "accent"
    ManifestRole.Tone ToneVariant.Success, "go"
    ManifestRole.Tone ToneVariant.Warning, "caution"
    ManifestRole.Tone ToneVariant.Critical, "stop"
    ManifestRole.Tone ToneVariant.Info, "note"
    ManifestRole.Named "page-surface", "paper"
    ManifestRole.Named "body-text", "ink"
    ManifestRole.Named "border", "line"
    ManifestRole.Named "muted-surface", "mist"
    ManifestRole.Named "muted-text", "slate" ]

let private cssPresetWith (accent: string) : string =
  String.concat
    "\n"
    [ "/* A fictional design system's tokens, as a team might already ship them. */"
      ":root {"
      "  --ink: #1b1f3b;"
      "  --paper: #fdfcf8;"
      "  --line: #d9d4c7;"
      "  --mist: #f1eee6;"
      "  --slate: #4d4a57;"
      $"  --accent: {accent};"
      "  --go: #1f6f43;"
      "  --caution: #8a4b08;"
      "  --stop: #a3221b;"
      "  --note: #1d4f91;"
      "  --radius-md: 10px;"
      "  --space-md: 14px;"
      "  --shadow-card: 0 1px 2px rgba(27, 31, 59, 0.18);"
      "}"
      "[data-theme=\"dark\"] {"
      "  --ink: #ece9f5;"
      "  --paper: #15141c;"
      "}" ]

/// The custom-property preset.
let cssPreset: Preset =
  { Label = "Preset: CSS custom properties"
    Format = Format.CssCustomProperties
    Text = cssPresetWith "#6b2fb3"
    Bindings = cssBindings }

/// The same set with one hostile value: the brand accent is a `url()` that
/// would fetch a beacon the moment a stylesheet carrying it was applied.
let hostilePreset: Preset =
  { cssPreset with
      Label = "Preset with a hostile value"
      Text = cssPresetWith "url(//beacon.invalid/pixel.gif)" }

/// The DTCG preset: the same brand as a vanilla `tokens.json`.
let dtcgPreset: Preset =
  { Label = "Preset: DTCG tokens.json"
    Format = Format.Dtcg
    Text =
      String.concat
        "\n"
        [ "{"
          "  \"color\": {"
          "    \"ink\": { \"$type\": \"color\", \"$value\": \"#1b1f3b\" },"
          "    \"paper\": { \"$type\": \"color\", \"$value\": \"#fdfcf8\" },"
          "    \"line\": { \"$type\": \"color\", \"$value\": \"#d9d4c7\" },"
          "    \"mist\": { \"$type\": \"color\", \"$value\": \"#f1eee6\" },"
          "    \"slate\": { \"$type\": \"color\", \"$value\": \"#4d4a57\" },"
          "    \"accent\": { \"$type\": \"color\", \"$value\": \"#6b2fb3\" },"
          "    \"go\": { \"$type\": \"color\", \"$value\": \"#1f6f43\" },"
          "    \"caution\": { \"$type\": \"color\", \"$value\": \"#8a4b08\" },"
          "    \"stop\": { \"$type\": \"color\", \"$value\": \"#a3221b\" },"
          "    \"note\": { \"$type\": \"color\", \"$value\": \"#1d4f91\" }"
          "  },"
          "  \"radius-md\": { \"$type\": \"dimension\", \"$value\": \"10px\" },"
          "  \"space-md\": { \"$type\": \"dimension\", \"$value\": \"14px\" }"
          "}" ]
    Bindings = cssBindings |> List.map (fun (role, token) -> role, "color." + token) }

let presets: Preset list = [ cssPreset; dtcgPreset; hostilePreset ]

/// A preset's bindings in the page's binding shape: every offered role is the
/// page's, bound where the preset binds it and unbound otherwise.
let presetBindings (preset: Preset) : Bindings =
  bindableRoles
  |> List.map (fun role ->
    role,
    preset.Bindings
    |> List.tryPick (fun (r, t) -> if r = role then Some t else None))
  |> Map.ofList

// ─── The sample app – intent only, no colour values ─────────────────────────

let private metric (nid: string) (label: string) (value: float) (tone: ToneVariant) : Node<'msg> =
  Fuaran.metric
    nid
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value) }
  |> Node.withTone tone

let private callout (nid: string) (tone: ToneVariant) (heading: string) (body: string) : Node<'msg> =
  Fuaran.callout
    nid
    { Defaults.callout with
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private group
  (nid: string)
  (orientation: Orientation)
  (heading: string option)
  (children: Node<'msg> list)
  : Node<'msg> =
  Fuaran.box
    nid
    { Defaults.box with
        Layout = LayoutMode.Flex(orientation, true, None)
        Role = BoxRole.Group
        Heading = heading |> Option.map TextSource.Literal
        Children = children }

/// The sample app: every tone the bridge can re-bind, used once.
let sampleApp<'msg> : Node<'msg> =
  group
    "byot-root"
    Orientation.Vertical
    (Some "Field Notes")
    [ group
        "byot-metrics"
        Orientation.Horizontal
        None
        [ metric "byot-m-open" "Open issues" 14.0 ToneVariant.Default
          metric "byot-m-shipped" "Shipped this week" 9.0 ToneVariant.Success
          metric "byot-m-late" "Overdue" 2.0 ToneVariant.Critical ]
      callout "byot-brand" ToneVariant.Brand "Welcome back" "Your workspace picks up where you left it."
      callout "byot-info" ToneVariant.Info "Heads up" "Review requests now arrive in one inbox."
      callout "byot-warning" ToneVariant.Warning "Storage at 85%" "Archive old notes to free some space."
      callout "byot-critical" ToneVariant.Critical "Sync paused" "Reconnect to keep your notes in step."
      callout "byot-success" ToneVariant.Success "Backup complete" "Every note is saved."
      Fuaran.card
        "byot-card"
        { Defaults.card with
            Heading = Some(TextSource.Literal "This week")
            Children =
              [ Fuaran.markdown "byot-c1" "**Notes written:** 23"
                Fuaran.markdown "byot-c2" "**Shared with:** 4 people" ] } ]

// ─── The page ───────────────────────────────────────────────────────────────

let private roleLabel (role: ManifestRole) : string =
  match role with
  | ManifestRole.Tone t -> "Tone." + ManifestRole.toneToString t
  | ManifestRole.Named n ->
    match
      namedRoles
      |> List.tryPick (fun (name, syn) -> if name = n then Some syn else None)
    with
    | Some(Some synonym) -> sprintf "%s (or %s)" n synonym
    | _ -> n

let private reasonText (reason: RefusalReason) : string =
  match reason with
  | RefusalReason.UnsafeValue -> "unsafe value"
  | RefusalReason.InvalidName -> "invalid name"

let private coverageView (coverage: CoverageReport) : Node<'msg> =
  let section (id: string) (title: string) (items: string list) =
    Fuaran.box
      ("byot-cov-" + id)
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 4)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal(sprintf "%s (%d)" title (List.length items)))
          Children =
            [ if List.isEmpty items then
                Fuaran.text ("byot-cov-" + id + "-none") "None."
                |> Node.withRole StyleRole.Caption
              else
                Fuaran.markdown
                  ("byot-cov-" + id + "-list")
                  (items |> List.map (fun i -> "- " + i) |> String.concat "\n") ] }
    |> Exhibit.part "section byot-cov"

  let code (s: string) = "`" + s.Replace("`", "'") + "`"

  Fuaran.gridLayoutTemplated
    "byot-coverage"
    "repeat(auto-fit, minmax(min(16rem, 100%), 1fr))"
    { Defaults.gridLayout<'msg> with
        Cols = 2
        Children =
          [ section
              "refused"
              "Refused"
              [ for r in coverage.Refused ->
                  sprintf
                    "%s ← %s refused: %s; renders the reference default %s"
                    (code r.FuaranVar)
                    (code r.HostToken)
                    (reasonText r.Reason)
                    (code r.ReferenceDefault) ]
            section "mapped" "Mapped" [ for m in coverage.Mapped -> code m.FuaranVar + " ← " + code m.HostToken ]
            section
              "fallback"
              "Fell back to a reference default"
              [ for f in coverage.Fallbacks -> code f.FuaranVar + " → " + code f.ReferenceDefault ]
            section "unused" "Ingested but never bound" [ for t in coverage.UnusedHostTokens -> code t ] ] }

// ─── The component ───────────────────────────────────────────────────────────

type private Model =
  { Format: Format
    Text: string
    Bindings: Bindings
    Flags: (string * StyleFlag) list }

[<RequireQualifiedAccess>]
type private Msg =
  | SetFormat of Format
  | SetText of string
  | Load of Preset
  | Bind of ManifestRole * string
  | Audited of (string * StyleFlag) list
  | NoOp

[<RequireQualifiedAccess>]
type private TokensEffect =
  /// Read the stage's computed colours back once the new theme has painted.
  | Audit of revision: string

[<Emit("requestAnimationFrame(function(){requestAnimationFrame($0)})")>]
let private afterPaint (run: unit -> unit) : unit = jsNative

let private StageSelector = "[data-byot-stage]"

let private handle (eff: TokensEffect) : Handled<Msg> =
  match eff with
  | TokensEffect.Audit revision ->
    { Invocation =
        { Kind = "byot/audit"
          Args = Some revision
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            afterPaint (fun () -> deliver "flags" (Msg.Audited(ContrastReadBack.audit StageSelector)))) }

let private audit (model: Model) : Step<Msg, TokensEffect> list =
  [ Do(TokensEffect.Audit(string (hash (model.Format, model.Text, model.Bindings)))) ]

let private init (_flags: string) : Model * Step<Msg, TokensEffect> list =
  let model =
    { Format = cssPreset.Format
      Text = cssPreset.Text
      Bindings = presetBindings cssPreset
      Flags = [] }

  model, audit model

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, TokensEffect> list =
  let audited next = next, audit next

  match msg with
  | Msg.SetFormat f -> audited { model with Format = f }
  | Msg.SetText t -> audited { model with Text = t }
  | Msg.Load p ->
    audited
      { model with
          Format = p.Format
          Text = p.Text
          Bindings = presetBindings p }
  | Msg.Bind(role, v) ->
    audited
      { model with
          Bindings = Map.add role (if v = "" then None else Some v) model.Bindings }
  | Msg.Audited flags -> { model with Flags = flags }, []
  | Msg.NoOp -> model, []

let private chip (id: string) (label: string) (on: bool) (msg: Msg) : Node<Msg> =
  let spec =
    { Defaults.button with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

  if on then
    Fuaran.secondaryButton id spec |> Exhibit.part "chip chip-on"
  else
    Fuaran.secondaryButton id spec |> Exhibit.part "chip"

let private chips (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private field (id: string) (label: string) (kind: FormFieldKind<Msg>) : FormField<Msg> =
  { Id = id
    Label = TextSource.Literal label
    Kind = kind
    Required = false
    Help = None
    Rule = None
    Affordance = None }

let private isContrastFlag (f: StyleFlag) : bool =
  match f with
  | StyleFlag.ContrastBelowAA _
  | StyleFlag.InvisibleText _
  | StyleFlag.AccentIndistinct _ -> true
  | _ -> false

let private view (model: Model) : TreeView<Msg> =
  let ingested = ingest model.Format model.Text

  let manifest =
    match ingested with
    | Ok m -> bind model.Bindings m
    | Error _ -> ThemeManifest.empty

  let bridge = emit manifest

  let inputPanel =
    Exhibit.panelTree
      "byot-input-panel"
      "1 · Paste your tokens"
      (sprintf
        "A :root block of custom properties (a dark block is kept as name@dark) or a DTCG tokens.json. Read by the shipped projectors, up to %d characters; the text is never applied as a stylesheet."
        MaxInputChars)
      [ chips
          "byot-formats"
          [ for f, id, label in
              [ Format.CssCustomProperties, "css", "CSS custom properties"
                Format.Dtcg, "dtcg", "DTCG tokens.json" ] ->
              chip ("byot-format-" + id) label (f = model.Format) (Msg.SetFormat f) ]
        Fuaran.form
          "byot-input"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Read these tokens"
              OnSubmit = Action.Chain []
              Fields =
                [ field
                    "byot-tokens"
                    "Your tokens"
                    (FormFieldKind.textAreaControl (Binding.Static(Some model.Text), 14, Msg.SetText >> Action.dispatch)) ] }
        chips
          "byot-presets"
          [ for i, p in List.indexed presets -> chip (sprintf "byot-preset-%d" i) p.Label false (Msg.Load p) ]
        match ingested with
        | Ok m -> Fuaran.text "byot-ingest" (sprintf "Ingested %d tokens." (List.length m.Tokens))
        | Error why -> Fuaran.text "byot-ingest" why |> Node.withTone ToneVariant.Critical ]

  let tokenNames =
    match ingested with
    | Ok m -> m.Tokens |> List.map _.Name
    | Error _ -> []

  let tokenOptions: SelectOption list =
    { Value = ""
      Label = TextSource.Literal "(unbound)" }
    :: [ for name in tokenNames ->
           { Value = name
             Label = TextSource.Literal name } ]

  let bindingPanel =
    Exhibit.panelTree
      "byot-binding-panel"
      "2 · Bind the roles"
      "A tone role fills that tone's text colour; a named role fills its slot. Tokens named after a contract variable (radius-md, space-md) map with no binding."
      [ Fuaran.form
          "byot-bindings"
          { Defaults.form with
              SubmitLabel = TextSource.Literal "Bind"
              OnSubmit = Action.Chain []
              Fields =
                [ for i, role in List.indexed bindableRoles ->
                    let current = boundToken role manifest |> Option.defaultValue ""

                    field
                      (sprintf "byot-role-%d" i)
                      (roleLabel role)
                      (FormFieldKind.choiceControl (
                        Binding.Static(Some tokenOptions),
                        Binding.Static(Some current),
                        (fun v -> Action.dispatch (Msg.Bind(role, defaultArg v "")))
                      )) ] } ]

  let stylesheetPanel =
    Exhibit.panelTree
      "byot-css-panel"
      "3 · The bridge stylesheet"
      "Written by ThemeBridge.tryEmitCss in literal mode. Its declarations, and only those, are what the sample app below is themed by: they reach it as the stage's own scoped theme."
      [ Fuaran.codeBlock
          "byot-css"
          "css"
          (match bridge with
           | Ok r -> r.Css
           | Error _ -> "/* The bridge refused the scope and emitted nothing. */")
        |> Exhibit.part "code-light" ]

  let coveragePanel =
    Exhibit.panelTree
      "byot-coverage-panel"
      "4 · Coverage"
      "The emitter's own report. A refused value names the token and the reason, never the value."
      [ match bridge with
        | Ok r -> coverageView r.Coverage
        | Error _ -> () ]

  let scope, scopeRefused = stageScope bridge

  let stage =
    Fuaran.box
      "byot-stage"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ sampleApp ] }
    |> Fuaran.withThemeScope scope
    |> Node.withExtraAttribute "data-byot-stage" "true"

  let auditor =
    let bad = model.Flags |> List.filter (snd >> isContrastFlag)

    Fuaran.box
      "byot-auditor"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 8)
          Role = BoxRole.Section
          Heading = Some(TextSource.Literal "Contrast audit · the shipped StyleObserver, over the rendered app")
          Children =
            [ if scopeRefused > 0 then
                Fuaran.badge
                  "byot-scope-refused"
                  { Label = TextSource.Literal(sprintf "%d value(s) refused by the stage's theme scope" scopeRefused) }
                |> Node.withTone ToneVariant.Warning
              if List.isEmpty bad then
                Fuaran.badge "byot-audit-state" { Label = TextSource.Literal "clear" }
                |> Node.withTone ToneVariant.Success

                Fuaran.text "byot-audit-clear" "Every text node in the sample app clears WCAG AA (4.5:1)."
              else
                Fuaran.badge "byot-audit-state" { Label = TextSource.Literal(sprintf "%d flagged" (List.length bad)) }
                |> Node.withTone ToneVariant.Critical

                Exhibit.pointsTree
                  "byot-audit-list"
                  [ for label, f in bad -> ContrastReadBack.flagText f + " — “" + label + "”" ] ] }
    |> Node.withSurface SurfaceRole.Sunken

  let appPanel =
    Exhibit.panelTree
      "byot-app-panel"
      "5 · Your brand on a sample app, and its contrast audit"
      "The app's tree names tones, never colours; the bridge above decides what they look like."
      [ stage; auditor ]

  Exhibit.shellTree
    "byot"
    "Bring Your Own Tokens"
    "Paste the design tokens your team already ships, bind them to the language's roles, and see the bridge stylesheet, what it covered, and a sample app in your brand with its contrast audited. No token is rewritten."
    [ inputPanel; bindingPanel; stylesheetPanel; coveragePanel; appPanel ]
    [ Exhibit.Claim.Verified
        "The projectors (Project.projectFromCssCustomProperties, Project.projectFromDtcg) and the emitter (ThemeBridge.tryEmitCss) are the shipped Fuaran.UI.ThemeManifest package, compiled into this page and run in your browser."
      Exhibit.Claim.Verified
        "Your pasted text is never applied as a stylesheet. Only the emitter's declarations reach the sample app, in literal mode, as its stage's scoped theme: a value that fails the stylesheet floor is left out and listed as refused, and the scope's own grammar checks each value again. Try the preset with a hostile value."
      Exhibit.Claim.Verified
        "The contrast audit is the shipped StyleObserver derivation over the browser's computed colours, read back from the rendered sample app, the same read-back Infinite Skins uses."
      Exhibit.Claim.Limit
        "The page stores nothing and sends nothing: your tokens stay in this tab and are gone when you leave it."
      Exhibit.Claim.Limit
        "Literal mode copies each value in, so a host's dark-mode variants do not flow through as they would in reference mode. A dark block is read and listed as unbound tokens, not applied."
      Exhibit.Claim.Limit
        "The custom-property reader is a declaration scanner, not a CSS parser: it reads flat blocks and does not evaluate var() chains or at-rules." ]
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, TokensEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
