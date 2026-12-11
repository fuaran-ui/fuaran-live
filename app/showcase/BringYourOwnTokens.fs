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
//  only strings that reach a `<style>` element are the bridge emitter's output,
//  in literal mode, where every token value meets the stylesheet floor
//  (Phase 3091) and a value that fails it is omitted and named in the coverage
//  report. The scope is fixed by this page – the visitor never types a
//  selector – and it is the sample app's container, not `:root`, so a pasted
//  brand re-skins the sample and never the page around it.
//
//  A binding edit is a change to the manifest's role bindings and nothing
//  else: every output below is recomputed from the bound manifest alone.
// ============================================================================

open Fable.Core.JsInterop
open Feliz
open Fuaran.UI
open Fuaran.UI.Types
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

/// The container the emitted rules are scoped to – the sample app's stage.
/// Fixed here; never typed by the visitor.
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
/// visitor's bridge is mounted after it and overrides what it maps.
let referenceLayer: string =
  match emit ThemeManifest.empty with
  | Error _ -> ""
  | Ok empty ->
    let tokens =
      empty.Coverage.Fallbacks
      |> List.map (fun f ->
        { Name = f.FuaranVar.Substring "--fuaran-".Length
          Type = ""
          Value = f.ReferenceDefault
          Description = None
          Role = None })

    match
      emit
        { ThemeManifest.empty with
            Tokens = tokens }
    with
    | Ok layer -> layer.Css
    | Error _ -> ""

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

let private metric (nid: string) (label: string) (value: float) (tone: ToneVariant) : Node<unit> =
  Fuaran.metric
    nid
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value)
        Tone = tone }

let private callout (nid: string) (tone: ToneVariant) (heading: string) (body: string) : Node<unit> =
  Fuaran.callout
    nid
    { Defaults.callout with
        Tone = tone
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }

let private group (nid: string) (orientation: Orientation) (heading: string option) (children: Node<unit> list) =
  Fuaran.box
    nid
    { Layout = LayoutMode.Flex(orientation, true, None)
      Role = BoxRole.Group
      KeepTogether = false
      BreakBefore = false
      Heading = heading |> Option.map TextSource.Literal
      Children = children }

/// The sample app: every tone the bridge can re-bind, used once.
let sampleApp: Node<unit> =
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

// ─── The real style observer, read back from the DOM ────────────────────────

let private readNodeStyles: string -> obj array =
  import "readNodeStyles" "./infinite-skins-audit.ts"

let private toRgba (o: obj) : Rgba =
  let r: float = o?r
  let g: float = o?g
  let b: float = o?b
  let a: float = o?a
  Rgba.rgba r g b a

/// The shipped WCAG derivation over the stage's computed colours: one entry
/// per flagged text-painting element, labelled by its text.
let private auditStage () : (string * StyleFlag) list =
  readNodeStyles ("." + StageClass)
  |> Array.toList
  |> List.collect (fun o ->
    let label: string = o?label
    let layers: obj array = o?bgLayers

    let input: Flags.StyleInput =
      { Foreground = toRgba (o?fg)
        BackgroundLayers = layers |> Array.toList |> List.map toRgba
        FontFamily = None
        EmittedTone = None }

    Flags.derive StyleObserverOptions.defaults input |> List.map (fun f -> label, f))

let private flagText (flag: StyleFlag) : string =
  match flag with
  | StyleFlag.ContrastBelowAA ratio -> sprintf "ContrastBelowAA – %.2f:1 (needs 4.5:1)" ratio
  | StyleFlag.InvisibleText ratio -> sprintf "InvisibleText – %.2f:1" ratio
  | StyleFlag.AccentIndistinct ratio -> sprintf "AccentIndistinct – %.2f:1" ratio
  | other -> sprintf "%A" other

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

let private coverageView (coverage: CoverageReport) : ReactElement =
  let section (title: string) (cls: string) (items: ReactElement list) =
    Html.div
      [ prop.className ("byot-cov " + cls)
        prop.children
          [ Html.h4 [ prop.text (sprintf "%s (%d)" title (List.length items)) ]
            (if List.isEmpty items then
               Html.p [ prop.className "byot-cov-none"; prop.text "None." ]
             else
               Html.ul [ prop.children items ]) ] ]

  let li (parts: ReactElement list) = Html.li [ prop.children parts ]
  let code (s: string) = Html.code [ prop.text s ]

  Html.div
    [ prop.className "byot-coverage"
      prop.children
        [ section
            "Refused"
            "byot-cov-refused"
            [ for r in coverage.Refused ->
                li
                  [ code r.FuaranVar
                    Html.text " ← "
                    code r.HostToken
                    Html.text (sprintf " refused: %s; renders the reference default " (reasonText r.Reason))
                    code r.ReferenceDefault ] ]
          section
            "Mapped"
            "byot-cov-mapped"
            [ for m in coverage.Mapped -> li [ code m.FuaranVar; Html.text " ← "; code m.HostToken ] ]
          section
            "Fell back to a reference default"
            "byot-cov-fallback"
            [ for f in coverage.Fallbacks -> li [ code f.FuaranVar; Html.text " → "; code f.ReferenceDefault ] ]
          section "Ingested but never bound" "byot-cov-unused" [ for t in coverage.UnusedHostTokens -> li [ code t ] ] ] ]

[<ReactComponent>]
let private BringYourOwnTokensView () : ReactElement =
  let format, setFormat = React.useState cssPreset.Format
  let text, setText = React.useState cssPreset.Text
  let bindings, setBindings = React.useState (presetBindings cssPreset)
  let flags, setFlags = React.useState ([]: (string * StyleFlag) list)

  let ingested = ingest format text

  let manifest =
    match ingested with
    | Ok m -> bind bindings m
    | Error _ -> ThemeManifest.empty

  let bridge = emit manifest

  // Re-audit after React commits the new stylesheet; reading computed styles
  // forces the recalc, so the colours read back are the ones on screen.
  React.useEffect ((fun () -> setFlags (auditStage ())), [| box format; box text; box bindings |])

  let loadPreset (p: Preset) =
    setFormat p.Format
    setText p.Text
    setBindings (presetBindings p)

  let inputPanel =
    Exhibit.panel
      "1 · Paste your tokens"
      (sprintf
        "A :root block of custom properties (a dark block is kept as name@dark) or a DTCG tokens.json. Read by the shipped projectors, up to %d characters; the text is never applied as a stylesheet."
        MaxInputChars)
      [ Html.div
          [ prop.className "byot-formats"
            prop.children
              [ for f, label in
                  [ Format.CssCustomProperties, "CSS custom properties"
                    Format.Dtcg, "DTCG tokens.json" ] ->
                  Html.button
                    [ prop.className (if f = format then "byot-chip byot-chip-on" else "byot-chip")
                      prop.text label
                      prop.onClick (fun _ -> setFormat f) ] ] ]
        Html.textarea
          [ prop.className "byot-input"
            prop.value text
            prop.custom ("spellCheck", false)
            prop.rows 14
            prop.ariaLabel "Your tokens"
            prop.onChange (fun (s: string) -> setText s) ]
        Html.div
          [ prop.className "byot-presets"
            prop.children
              [ for p in presets ->
                  Html.button
                    [ prop.className "byot-chip"
                      prop.text p.Label
                      prop.onClick (fun _ -> loadPreset p) ] ] ]
        (match ingested with
         | Ok m ->
           Html.p
             [ prop.className "byot-ingest"
               prop.text (sprintf "Ingested %d tokens." (List.length m.Tokens)) ]
         | Error why -> Html.p [ prop.className "byot-ingest byot-ingest-error"; prop.text why ]) ]

  let tokenNames =
    match ingested with
    | Ok m -> m.Tokens |> List.map _.Name
    | Error _ -> []

  let bindingPanel =
    Exhibit.panel
      "2 · Bind the roles"
      "A tone role fills that tone's text colour; a named role fills its slot. Tokens named after a contract variable (radius-md, space-md) map with no binding."
      [ Html.div
          [ prop.className "byot-bindings"
            prop.children
              [ for role in bindableRoles ->
                  let current = boundToken role manifest |> Option.defaultValue ""

                  Html.label
                    [ prop.className "byot-binding"
                      prop.children
                        [ Html.span [ prop.className "byot-role"; prop.text (roleLabel role) ]
                          Html.select
                            [ prop.value current
                              prop.onChange (fun (v: string) ->
                                setBindings (Map.add role (if v = "" then None else Some v) bindings))
                              prop.children
                                [ yield Html.option [ prop.value ""; prop.text "(unbound)" ]
                                  for name in tokenNames -> Html.option [ prop.value name; prop.text name ] ] ] ] ] ] ] ]

  let stylesheetPanel =
    Exhibit.panel
      "3 · The bridge stylesheet"
      "Written by ThemeBridge.tryEmitCss in literal mode, scoped to the sample app's container. This text is what the sample app below is styled by."
      [ Html.pre
          [ prop.className "byot-css"
            prop.children
              [ Html.code
                  [ prop.text (
                      match bridge with
                      | Ok r -> r.Css
                      | Error _ -> "/* The bridge refused the scope and emitted nothing. */"
                    ) ] ] ] ]

  let coveragePanel =
    Exhibit.panel
      "4 · Coverage"
      "The emitter's own report. A refused value names the token and the reason, never the value."
      [ match bridge with
        | Ok r -> coverageView r.Coverage
        | Error _ -> Html.none ]

  let stage =
    Html.div
      [ prop.className StageClass
        prop.children
          [ Html.style [ prop.text referenceLayer ]
            Html.style
              [ prop.text (
                  match bridge with
                  | Ok r -> r.Css
                  | Error _ -> ""
                ) ]
            Exhibit.renderStatic sampleApp ] ]

  let auditor =
    let bad =
      flags
      |> List.filter (fun (_, f) ->
        match f with
        | StyleFlag.ContrastBelowAA _
        | StyleFlag.InvisibleText _
        | StyleFlag.AccentIndistinct _ -> true
        | _ -> false)

    Html.div
      [ prop.className "sk-auditor byot-auditor"
        prop.children
          [ Html.div
              [ prop.className "sk-auditor-head"
                prop.children
                  [ Html.span
                      [ prop.className (
                          if List.isEmpty bad then
                            "sk-audit-dot sk-audit-ok"
                          else
                            "sk-audit-dot sk-audit-bad"
                        ) ]
                    Html.span
                      [ prop.className "sk-auditor-title"
                        prop.text "Contrast audit · the shipped StyleObserver, over the rendered app" ] ] ]
            (if List.isEmpty bad then
               Html.p
                 [ prop.className "sk-audit-clear"
                   prop.text "Every text node in the sample app clears WCAG AA (4.5:1)." ]
             else
               Html.ul
                 [ prop.className "sk-audit-list"
                   prop.children
                     [ for label, f in bad ->
                         Html.li
                           [ prop.className "sk-audit-item"
                             prop.children
                               [ Html.code [ prop.className "sk-audit-flag"; prop.text (flagText f) ]
                                 Html.span [ prop.className "sk-audit-node"; prop.text ("“" + label + "”") ] ] ] ] ]) ] ]

  let appPanel =
    Exhibit.panel
      "5 · Your brand on a sample app, and its contrast audit"
      "The app's tree names tones, never colours; the bridge above decides what they look like."
      [ stage; auditor ]

  Exhibit.shell
    "byot"
    "Bring Your Own Tokens"
    "Paste the design tokens your team already ships, bind them to the language's roles, and see the bridge stylesheet, what it covered, and a sample app in your brand with its contrast audited. No token is rewritten."
    [ inputPanel; bindingPanel; stylesheetPanel; coveragePanel; appPanel ]
    [ Exhibit.Claim.Verified
        "The projectors (Project.projectFromCssCustomProperties, Project.projectFromDtcg) and the emitter (ThemeBridge.tryEmitCss) are the shipped Fuaran.UI.ThemeManifest package, compiled into this page and run in your browser."
      Exhibit.Claim.Verified
        "Your pasted text is never applied as a stylesheet. Only the emitter's output reaches a style element, in literal mode, where a value that fails the stylesheet floor is left out and listed as refused. Try the preset with a hostile value."
      Exhibit.Claim.Verified
        "The contrast audit is the shipped StyleObserver derivation over the browser's computed colours, read back from the rendered sample app, the same read-back Infinite Skins uses."
      Exhibit.Claim.Limit
        "The page stores nothing and sends nothing: your tokens stay in this tab and are gone when you leave it."
      Exhibit.Claim.Limit
        "Literal mode copies each value in, so a host's dark-mode variants do not flow through as they would in reference mode. A dark block is read and listed as unbound tokens, not applied."
      Exhibit.Claim.Limit
        "The custom-property reader is a declaration scanner, not a CSS parser: it reads flat blocks and does not evaluate var() chains or at-rules." ]

let page: ReactElement = BringYourOwnTokensView()
