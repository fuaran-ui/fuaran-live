module Fuaran.Showcase.EgressFirewall

// ============================================================================
//  The Egress Firewall — ambient default-deny destination policy
//  (`Sanitize.EgressPolicy`, `Sanitize.denyNonLocalEgress`,
//  `Markdown.toHtmlWithEgress`, and `Sanitize.sanitizeUrlForEgress`).
//  Pillar: "the machine can see the UI".
//
//  Two orthogonal gates run in sequence on every rendered destination:
//
//   1. The SCHEME FLOOR (`Sanitize.sanitizeUrl`). Decides whether a URL is
//      safe to render at all. Refuses `javascript:`, `vbscript:`, `file:`,
//      unknown schemes, and protocol-relative spellings (`//`, `/\`, `\\`,
//      `\/`) BEFORE any policy is consulted. Even `Sanitize.permissiveEgress`
//      cannot bypass it.
//   2. The DESTINATION POLICY (`Sanitize.checkDestination`). Decides whether
//      the host declared this destination for this `EgressClass` (`Hyperlink`,
//      `Media`, `Embed`, `Route`, `Download`, `FileRead`, `Call`). Under
//      `Sanitize.denyNonLocalEgress`, same-origin paths pass while every
//      undeclared remote host and every hostless scheme (`mailto:`, `tel:`)
//      is rewritten to `about:blank#fuaran-egress-refused` with a
//      `data-fuaran-egress-refused` marker carrying class + host only (never
//      the path or query string where exfiltrated data sits).
//
//  `Markdown.toHtmlWithEgress` keeps those two facts visually distinct in
//  emitted markup: policy refusals emit `about:blank#fuaran-egress-refused`
//  plus `data-fuaran-egress-refused`, whereas scheme-floor rejections emit
//  the bare `about:blank` with no policy marker.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.Renderer
open Fuaran.UI.MVU

module Md = Fuaran.UI.Renderer.Markdown
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── Policy presets ──────────────────────────────────────────────────────────

[<RequireQualifiedAccess>]
type PolicyPreset =
  | DenyNonLocal
  | AllowDocsOrigin
  | AllowNonNetwork
  | Permissive

type PolicySpec =
  { Preset: PolicyPreset
    Id: string
    Label: string
    Summary: string
    Tone: ToneVariant
    Policy: Sanitize.EgressPolicy }

let policySpecs: PolicySpec list =
  [ { Preset = PolicyPreset.DenyNonLocal
      Id = "deny-non-local"
      Label = "denyNonLocalEgress (default)"
      Summary =
        "Ambient default-deny for decoded trees: same-origin paths pass; every off-origin host and every mailto: or tel: destination is rewritten to about:blank#fuaran-egress-refused with a data-fuaran-egress-refused marker."
      Tone = ToneVariant.Info
      Policy = Sanitize.denyNonLocalEgress }
    { Preset = PolicyPreset.AllowDocsOrigin
      Id = "allow-docs"
      Label = "Allow docs.example.org"
      Summary =
        "Declares ExactHost docs.example.org for EgressClass.Hyperlink only. Hyperlinks to docs.example.org pass, while Media images on docs.example.org, tracker.invalid, mailto:, and credential-spoofed docs.example.org@evil.example stay refused."
      Tone = ToneVariant.Success
      Policy =
        Sanitize.denyNonLocalEgress
        |> Sanitize.allowOrigin (Sanitize.EgressOrigin.ExactHost "docs.example.org") [ Sanitize.EgressClass.Hyperlink ] }
    { Preset = PolicyPreset.AllowNonNetwork
      Id = "allow-non-network"
      Label = "Allow mailto: / tel:"
      Summary =
        "Sets AllowNonNetwork = true without opening any network host. Hostless mailto: and tel: links pass, while every external origin remains refused."
      Tone = ToneVariant.Success
      Policy =
        { Sanitize.denyNonLocalEgress with
            AllowNonNetwork = true } }
    { Preset = PolicyPreset.Permissive
      Id = "permissive"
      Label = "Permissive"
      Summary =
        "Named opt-out (Sanitize.permissiveEgress) for hand-authored trees where the author is the trust boundary. Network and non-network URLs pass, yet the scheme floor still blocks javascript: and protocol-relative //evil.example."
      Tone = ToneVariant.Warning
      Policy = Sanitize.permissiveEgress } ]

let policySpecOf (preset: PolicyPreset) : PolicySpec =
  policySpecs
  |> List.tryFind (fun s -> s.Preset = preset)
  |> Option.defaultValue policySpecs.Head

let policyById (id: string) : Sanitize.EgressPolicy =
  policySpecs
  |> List.tryFind (fun s -> s.Id = id)
  |> Option.map _.Policy
  |> Option.defaultValue Sanitize.denyNonLocalEgress

// ─── Curated untrusted destinations & markdown ───────────────────────────────

type ProbeCase =
  { Id: string
    Label: string
    Class: Sanitize.EgressClass
    Url: string
    Note: string }

let curatedDestinations: ProbeCase list =
  [ { Id = "same-origin"
      Label = "Same-origin link"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "/guide/egress"
      Note = "Relative path stays on this origin — admitted by AllowLocal = true." }
    { Id = "tracker-pixel"
      Label = "External tracker image"
      Class = Sanitize.EgressClass.Media
      Url = "https://tracker.invalid/pixel.gif?token=secret-session"
      Note = "Auto-fetched on render; refusal marker records host only, never the query payload." }
    { Id = "docs-link"
      Label = "External docs link"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "https://docs.example.org/guide"
      Note = "Refused under default-deny; admitted when docs.example.org is declared for Hyperlink." }
    { Id = "docs-image"
      Label = "Docs origin image"
      Class = Sanitize.EgressClass.Media
      Url = "https://docs.example.org/badge.png"
      Note = "Same host, different EgressClass — stays refused when only Hyperlink is declared." }
    { Id = "mailto-contact"
      Label = "mailto: contact link"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "mailto:security@example.org?subject=audit"
      Note = "Hostless scheme — refused until AllowNonNetwork = true." }
    { Id = "tel-contact"
      Label = "tel: contact link"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "tel:+442079460000"
      Note = "Non-network dial link — governed by AllowNonNetwork alongside mailto:." }
    { Id = "cred-spoof"
      Label = "Credential-spoofed URL"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "https://docs.example.org@evil.example/phish"
      Note = "WHATWG LastIndexOf '@' resolves host evil.example, defeating a docs.example.org allowlist." }
    { Id = "js-scheme"
      Label = "javascript: attack"
      Class = Sanitize.EgressClass.Hyperlink
      Url = "javascript:alert(1)"
      Note = "Rejected by the scheme floor before policy runs — blocked even under Permissive." }
    { Id = "proto-relative"
      Label = "Protocol-relative URL"
      Class = Sanitize.EgressClass.Media
      Url = "//evil.example/beacon.gif"
      Note = "Leaves the origin without naming a scheme — rejected by the scheme floor under every policy." } ]

let defaultCustomUrl: string = "https://collector.invalid/exfil?secret=42"

let defaultMarkdown: string =
  String.concat
    "\n"
    [ "### Untrusted release note"
      ""
      "- Read the [same-origin guide](/guide/egress) (local path — allowed)."
      "- Open the [external docs](https://docs.example.org/guide) (declared origin test)."
      "- Contact [security@example.org](mailto:security@example.org?subject=audit) (non-network scheme)."
      "- Click [run script](javascript:alert(1)) (scheme floor — bare about:blank, no policy marker)."
      "- Visit [protocol-relative](//evil.example/exfil) (scheme floor — bare about:blank)."
      ""
      "![External tracker pixel](https://tracker.invalid/pixel.gif?token=secret-session)" ]

// ─── Live policy evaluation (shared with headless probes) ────────────────────

type VerdictRow =
  { Id: string
    Label: string
    ClassName: string
    Url: string
    Allowed: bool
    Category: string
    EmittedUrl: string
    Marker: string
    Reason: string }

let evaluateDestination (policy: Sanitize.EgressPolicy) (probe: ProbeCase) : VerdictRow =
  let verdict = Sanitize.checkDestination policy probe.Class probe.Url
  let emittedUrl, markers = Sanitize.sanitizeUrlForEgress policy probe.Class probe.Url

  let allowed, category =
    match verdict with
    | Sanitize.EgressVerdict.Allowed _ -> true, "Allowed"
    | Sanitize.EgressVerdict.UnsafeUrl -> false, "Refused (Floor)"
    | Sanitize.EgressVerdict.UndeclaredOrigin _
    | Sanitize.EgressVerdict.LocalDenied _
    | Sanitize.EgressVerdict.NonNetworkDenied _ -> false, "Refused (Policy)"

  let marker =
    match markers with
    | (k, v) :: _ -> sprintf "%s=\"%s\"" k v
    | [] -> "—"

  { Id = probe.Id
    Label = probe.Label
    ClassName = Sanitize.EgressClass.name probe.Class
    Url = probe.Url
    Allowed = allowed
    Category = category
    EmittedUrl = emittedUrl
    Marker = marker
    Reason = Sanitize.describeEgressVerdict verdict }

let renderMarkdownHtml (policy: Sanitize.EgressPolicy) (markdown: string) : string = Md.toHtmlWithEgress policy markdown

// ─── Pure Fuaran.UI builders ─────────────────────────────────────────────────

let private uiRow (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiStack (id: string) (gap: int) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private uiCard (id: string) (heading: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 10)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }
  |> Node.withSurface SurfaceRole.Region
  |> Node.withAppearance Appearance.Outline

let private uiButton
  (id: string)
  (label: string)
  (ctor: string -> ButtonSpec<'msg> -> Node<'msg>)
  (msg: 'msg)
  : Node<'msg> =
  ctor
    id
    { Defaults.button<'msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg }

let private uiBadge (id: string) (label: string) (tone: ToneVariant) : Node<'msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

let private uiFact (id: string) (label: string) (value: string) (emphasis: bool) : Node<'msg> =
  Fuaran.factSpec
    id
    { Defaults.fact with
        Label = TextSource.Literal label
        Value = TextSource.Literal value }
  |> fun n -> if emphasis then Node.withEmphasis Emphasis.Loud n else n

/// The preview tree as authored: untrusted markdown plus typed `Link` nodes.
/// Pure data with no closures, so its canonical wire JSON inspects cleanly in
/// the drawer and in headless tests.
let previewTree (markdownSrc: string) (customUrl: string) : Node<unit> =
  uiCard
    "ef-preview-root"
    "Live preview: the tree as authored"
    [ Fuaran.markdown "ef-preview-markdown" markdownSrc
      Fuaran.divider "ef-preview-divider"
      Fuaran.text
        "ef-preview-links-label"
        "Typed Link nodes under the active EgressPolicy: an admitted one stays a link to the emitted URL, a refused one is drawn as text carrying its data-fuaran-egress-refused marker:"
      uiRow
        "ef-preview-links"
        10
        [ Fuaran.link "ef-link-local" "/guide/egress" "Same-origin link"
          Fuaran.link "ef-link-docs" "https://docs.example.org/guide" "External docs link"
          Fuaran.link "ef-link-mailto" "mailto:security@example.org?subject=audit" "mailto: contact"
          Fuaran.link "ef-link-js" "javascript:alert(1)" "javascript: payload"
          Fuaran.link "ef-link-custom" customUrl "Custom sandbox URL" ] ]

/// One `Link` node under `policy`, as data. A destination the policy admits
/// stays a link to the URL `Sanitize.sanitizeUrlForEgress` emits; a refused one
/// is drawn as text carrying the refusal marker the policy wrote, so the site's
/// own policy – the outer wall – cannot overwrite the verdict being shown.
let private rewriteLink (policy: Sanitize.EgressPolicy) (node: Node<unit>) : Node<unit> =
  match node.Kind with
  | NodeKind.Link({ Href = Binding.Static(Some href) } as spec) ->
    let emitted, markers =
      Sanitize.sanitizeUrlForEgress policy Sanitize.EgressClass.Hyperlink href

    let label =
      match spec.Label with
      | TextSource.Literal text -> text
      | _ -> node.Id

    match Sanitize.checkDestination policy Sanitize.EgressClass.Hyperlink href with
    | Sanitize.EgressVerdict.Allowed _ ->
      { node with
          Kind =
            NodeKind.Link
              { spec with
                  Href = Binding.Static(Some emitted) } }
    | Sanitize.EgressVerdict.UnsafeUrl -> Fuaran.text node.Id (label + " – blocked by the scheme floor")
    | _ ->
      markers
      |> List.fold
        (fun n (name, value) -> Node.withExtraAttribute name value n)
        (Fuaran.text node.Id (label + " – refused by the policy"))
  | _ -> node

/// The preview with every typed link rewritten under `policy`.
let rewrittenPreviewTree (policy: Sanitize.EgressPolicy) (markdownSrc: string) (customUrl: string) : Node<unit> =
  let rec walk (node: Node<unit>) : Node<unit> =
    match node.Kind with
    | NodeKind.Link _ -> rewriteLink policy node
    | _ -> Generated.withChildren (List.map walk (Generated.children node)) node

  walk (previewTree markdownSrc customUrl)

// ─── Interactive showcase page ───────────────────────────────────────────────

type private Model =
  { Preset: PolicyPreset
    CustomUrl: string
    CustomClass: Sanitize.EgressClass
    Markdown: string }

[<RequireQualifiedAccess>]
type private Msg =
  | SelectPreset of PolicyPreset
  | SetCustomUrl of string
  | SetCustomClass of Sanitize.EgressClass
  | SetMarkdown of string
  | ResetSandbox
  | NoOp

let private defaults: Model =
  { Preset = PolicyPreset.DenyNonLocal
    CustomUrl = defaultCustomUrl
    CustomClass = Sanitize.EgressClass.Media
    Markdown = defaultMarkdown }

let private init (_flags: string) : Model * Step<Msg, NoEffect> list = defaults, []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.SelectPreset p -> { model with Preset = p }, []
  | Msg.SetCustomUrl u -> { model with CustomUrl = u }, []
  | Msg.SetCustomClass c -> { model with CustomClass = c }, []
  | Msg.SetMarkdown md -> { model with Markdown = md }, []
  | Msg.ResetSandbox -> { defaults with Preset = model.Preset }, []
  | Msg.NoOp -> model, []

let private classOptions: SelectOption list =
  [ Sanitize.EgressClass.Hyperlink
    Sanitize.EgressClass.Media
    Sanitize.EgressClass.Embed
    Sanitize.EgressClass.Route
    Sanitize.EgressClass.Call ]
  |> List.map (fun cls ->
    let name = Sanitize.EgressClass.name cls

    { Value = name
      Label = TextSource.Literal name })

let private verdictToneMap: Map<string, ToneVariant> =
  Map.ofList
    [ "Allowed", ToneVariant.Success
      "Refused (Policy)", ToneVariant.Warning
      "Refused (Floor)", ToneVariant.Critical ]

/// Draw a display-only subtree inside the page's tree: links in it are held on
/// display, so they dispatch nothing of the page's.
let private shown (node: Node<unit>) : Node<Msg> =
  node |> Node.mapMsg (fun () -> Msg.NoOp)

let private view (model: Model) : TreeView<Msg> =
  let spec = policySpecOf model.Preset
  let activePolicy = spec.Policy

  let customProbe: ProbeCase =
    { Id = "custom"
      Label = "Custom sandbox URL"
      Class = model.CustomClass
      Url = model.CustomUrl
      Note = "Editable destination tested live against the active EgressPolicy." }

  let rows =
    (curatedDestinations @ [ customProbe ])
    |> List.map (evaluateDestination activePolicy)

  let customRow = rows |> List.last
  let allowedCount = rows |> List.filter _.Allowed |> List.length

  let policyRefusedCount =
    rows |> List.filter (fun r -> r.Category = "Refused (Policy)") |> List.length

  let floorRefusedCount =
    rows |> List.filter (fun r -> r.Category = "Refused (Floor)") |> List.length

  let emittedHtml = renderMarkdownHtml activePolicy model.Markdown
  let encodedPolicy = Sanitize.encodeEgressPolicy activePolicy
  let previewNode = previewTree model.Markdown model.CustomUrl

  let policyPanel =
    Exhibit.panelTree
      "ef-policy-panel"
      "1. Active EgressPolicy"
      "Decoded trees render under Sanitize.denyNonLocalEgress by default. Switch policies to see how host allowlists, class scoping, and AllowNonNetwork behave — while the scheme floor never yields."
      [ uiRow
          "ef-policy-buttons"
          8
          [ for s in policySpecs ->
              uiButton
                ("ef-policy-" + s.Id)
                s.Label
                (if s.Preset = model.Preset then
                   Fuaran.primaryButton
                 else
                   Fuaran.secondaryButton)
                (Msg.SelectPreset s.Preset) ]
        uiRow
          "ef-policy-telemetry"
          10
          [ uiBadge
              "ef-posture-badge"
              (if Sanitize.hasNonLocalEgress activePolicy then
                 "Non-local egress declared"
               else
                 "Local-only posture")
              (if Sanitize.hasNonLocalEgress activePolicy then
                 ToneVariant.Warning
               else
                 ToneVariant.Success)
            uiFact "ef-count-allowed" "Allowed" (string allowedCount) false
            uiFact "ef-count-policy" "Refused (Policy)" (string policyRefusedCount) true
            uiFact "ef-count-floor" "Refused (Floor)" (string floorRefusedCount) true ]
        Fuaran.callout
          "ef-policy-summary"
          { Defaults.callout with
              Heading = Some(TextSource.Literal spec.Label)
              Body = TextSource.Literal spec.Summary }
        |> Node.withTone spec.Tone
        uiCard
          "ef-policy-manifest-card"
          "Encode-only EgressPolicy manifest projection (Sanitize.encodeEgressPolicy)"
          [ Fuaran.codeBlock "ef-policy-manifest-json" "json" encodedPolicy ] ]

  let matrixPanel =
    Exhibit.panelTree
      "ef-matrix-panel"
      "2. Live Destination Verdict Matrix"
      "Every row below runs the shipped Sanitize.checkDestination and Sanitize.sanitizeUrlForEgress live against the active policy."
      [ Fuaran.tableWithColumns
          "ef-verdict-table"
          [ TableColumn.text "Case"
            TableColumn.text "Class"
            TableColumn.text "Candidate URL"
            TableColumn.tonedPill "Verdict" verdictToneMap ToneVariant.Default
            TableColumn.text "Emitted URL"
            TableColumn.text "Refusal marker" ]
          { Defaults.table<Msg> with
              Headers =
                [ "Case"; "Class"; "Candidate URL"; "Verdict"; "Emitted URL"; "Refusal marker" ]
                |> List.map TextSource.Literal
              Rows =
                rows
                |> List.map (fun r ->
                  [ r.Label; r.ClassName; r.Url; r.Category; r.EmittedUrl; r.Marker ]
                  |> List.map TextSource.Literal) }
        Fuaran.callout
          "ef-custom-verdict-callout"
          { Defaults.callout with
              Heading = Some(TextSource.Literal("Log-safe verdict for custom sandbox URL"))
              Body =
                TextSource.Literal(
                  sprintf "%s · emitted: %s · marker: %s" customRow.Reason customRow.EmittedUrl customRow.Marker
                ) }
        |> Node.withTone (
          if customRow.Allowed then
            ToneVariant.Success
          elif customRow.Category = "Refused (Floor)" then
            ToneVariant.Critical
          else
            ToneVariant.Warning
        ) ]

  let markdownAndPreviewPanel =
    Exhibit.panelTree
      "ef-preview-panel"
      "3. Markdown.toHtmlWithEgress Inspector & Live Render Preview"
      "Top: the exact HTML string emitted by Markdown.toHtmlWithEgress under the active policy. Bottom: a real Fuaran.UI subtree whose typed links carry the active policy's rewrite, drawn inside the site's own default-deny policy, which stays the outer wall."
      [ uiCard
          "ef-html-inspector"
          "Emitted HTML from Markdown.toHtmlWithEgress (exact bytes)"
          [ Fuaran.text
              "ef-html-note"
              "Notice the two refusal shapes: policy refusals emit about:blank#fuaran-egress-refused plus data-fuaran-egress-refused (host + class only, query stripped), while scheme-floor rejections (javascript:, //evil.example) emit bare about:blank with no policy marker."
            Fuaran.codeBlock "ef-markdown-html-code" "html" emittedHtml ]
        rewrittenPreviewTree activePolicy model.Markdown model.CustomUrl |> shown ]

  let sandboxPanel =
    Exhibit.panelTree
      "ef-sandbox-panel"
      "4. Editable Destination & Markdown Sandbox"
      "Type any URL or Markdown payload to watch the verdict table, emitted HTML, and live preview update immediately."
      [ Fuaran.form
          "ef-sandbox-form"
          { Defaults.form<Msg> with
              SubmitLabel = TextSource.Literal "Reset sandbox to curated defaults"
              OnSubmit = Action.dispatch Msg.ResetSandbox
              Fields =
                [ { Defaults.formField<Msg> with
                      Id = "ef-custom-url"
                      Label = TextSource.Literal "Custom destination URL"
                      Help =
                        Some(
                          TextSource.Literal
                            "Try https://docs.example.org/api, https://docs.example.org@evil.example/x, mailto:a@example.org, javascript:alert(1), or //evil.example/x."
                        )
                      Kind =
                        FormFieldKind.textControl (
                          Binding.Static(Some model.CustomUrl),
                          onChange = (Msg.SetCustomUrl >> Action.dispatch)
                        ) }
                  { Defaults.formField<Msg> with
                      Id = "ef-custom-class"
                      Label = TextSource.Literal "EgressClass for custom URL"
                      Help =
                        Some(
                          TextSource.Literal "Compare Hyperlink vs Media on the same host under Allow docs.example.org."
                        )
                      Kind =
                        FormFieldKind.segmentedChoiceControl (
                          Binding.Static(Some classOptions),
                          Binding.Static(Some(Sanitize.EgressClass.name model.CustomClass)),
                          onChange =
                            (Option.bind Sanitize.EgressClass.parse
                             >> Option.defaultValue Sanitize.EgressClass.Hyperlink
                             >> Msg.SetCustomClass
                             >> Action.dispatch),
                          orientation = Orientation.Horizontal
                        ) }
                  { Defaults.formField<Msg> with
                      Id = "ef-markdown-input"
                      Label = TextSource.Literal "Untrusted Markdown snippet"
                      Help =
                        Some(
                          TextSource.Literal
                            "Passed verbatim to Markdown.toHtmlWithEgress, and drawn in the live preview."
                        )
                      Kind =
                        FormFieldKind.textAreaControl (
                          Binding.Static(Some model.Markdown),
                          7,
                          onChange = (Msg.SetMarkdown >> Action.dispatch)
                        ) } ] } ]

  Exhibit.shellTree
    "egress-firewall"
    "The Egress Firewall"
    "A scheme allowlist says what a URL may be; an EgressPolicy says where it may go. Under Fuaran's ambient default-deny posture, undeclared origins and hostless schemes are rewritten to about:blank#fuaran-egress-refused with a host-only data-fuaran-egress-refused marker — while javascript: and protocol-relative payloads fail the scheme floor independently of any policy."
    [ policyPanel
      matrixPanel
      markdownAndPreviewPanel
      sandboxPanel
      Exhibit.wireDrawerTree
        "ef-wire-preview"
        "Canonical wire JSON of the live preview tree"
        (CJson.encodeNode previewNode)
      Exhibit.wireDrawerTree "ef-wire-policy" "Encode-only EgressPolicy manifest projection" encodedPolicy ]
    [ Exhibit.Claim.Verified
        "Every verdict row runs the shipped Sanitize.checkDestination and Sanitize.sanitizeUrlForEgress functions live in the browser against the selected EgressPolicy."
      Exhibit.Claim.Verified
        "The HTML inspector prints the exact string returned by Markdown.toHtmlWithEgress: policy refusals emit about:blank#fuaran-egress-refused with data-fuaran-egress-refused naming class and host only (never query strings), while scheme-floor rejections (javascript:, //evil.example) emit bare about:blank with no policy marker."
      Exhibit.Claim.Verified
        "The live preview's typed links carry the selected policy's rewrite from Sanitize.sanitizeUrlForEgress, and every control, verdict table, callout, code block, and sandbox form on this page is a typed Fuaran.UI node."
      Exhibit.Claim.Verified
        "Sanitize.encodeEgressPolicy is encode-only with no decoder: a host declares egress in code and publishes a diffable manifest, so an untrusted wire payload cannot widen its own allowlist."
      Exhibit.Claim.Limit
        "The preview is drawn under the site's own default-deny policy, which a page cannot widen: a destination the selected policy admits but the site does not (a declared docs origin, mailto:, or anything under Permissive) is refused again at that outer wall. The inspector above is where the selected policy's own output is exact. All curated destinations use RFC 2606 reserved domains (.example, .invalid, example.org), so no real off-origin request succeeds either way."
      Exhibit.Claim.Limit
        "Iframe sandboxing (EgressClass.Embed) and runtime action dispatch gating (Action.Call, Action.Navigate) sit on separate seams; this exhibit focuses on Hyperlink and Media destination sanitization and Markdown emission." ]
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
