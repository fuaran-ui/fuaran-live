module Fuaran.Showcase.Testing.EgressFirewallProbes

// ============================================================================
//  TEST-ONLY. Headless probe surface for `EgressFirewall.fs`.
//  Imported by `test/egressFirewall.test.ts` from the Fable output.
// ============================================================================

open Fuaran.UI.Renderer

module EF = Fuaran.Showcase.EgressFirewall
module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

/// Available policy preset ids in display order.
let efPolicyPresets () : string array =
  EF.policySpecs |> List.map _.Id |> List.toArray

/// Evaluate every curated destination against the named policy preset:
/// `(id, className, allowed, category, emittedUrl, marker, reason)`.
let efEvaluateMatrix (presetId: string) : (string * string * bool * string * string * string * string) array =
  let policy = EF.policyById presetId

  [| for probe in EF.curatedDestinations do
       let r = EF.evaluateDestination policy probe
       yield r.Id, r.ClassName, r.Allowed, r.Category, r.EmittedUrl, r.Marker, r.Reason |]

/// Evaluate a single custom `(className, url)` pair under the named policy preset:
/// `(allowed, category, emittedUrl, marker, reason)`.
let efEvaluateCustom
  (presetId: string)
  (className: string)
  (url: string)
  : bool * string * string * string * string =
  let policy = EF.policyById presetId

  let cls =
    Sanitize.EgressClass.parse className
    |> Option.defaultValue Sanitize.EgressClass.Hyperlink

  let r =
    EF.evaluateDestination
      policy
      { Id = "custom"
        Label = "Custom"
        Class = cls
        Url = url
        Note = "" }

  r.Allowed, r.Category, r.EmittedUrl, r.Marker, r.Reason

/// Exact HTML emitted by `Markdown.toHtmlWithEgress` for the curated markdown
/// snippet under the named policy preset.
let efMarkdownHtml (presetId: string) : string =
  EF.renderMarkdownHtml (EF.policyById presetId) EF.defaultMarkdown

/// Exact HTML emitted by `Markdown.toHtmlWithEgress` for an arbitrary markdown
/// snippet under the named policy preset.
let efCustomMarkdownHtml (presetId: string) (markdown: string) : string =
  EF.renderMarkdownHtml (EF.policyById presetId) markdown

/// Canonical encode-only JSON manifest projection for the named policy preset.
let efEncodedPolicy (presetId: string) : string =
  Sanitize.encodeEgressPolicy (EF.policyById presetId)

/// Whether the named policy preset permits any non-local egress.
let efHasNonLocalEgress (presetId: string) : bool =
  Sanitize.hasNonLocalEgress (EF.policyById presetId)

/// Canonical wire JSON of the live preview tree (`Box` carrying `Markdown` + `Link` nodes).
let efPreviewWire () : string =
  CJson.encodeNode (EF.previewTree EF.defaultMarkdown EF.defaultCustomUrl)
