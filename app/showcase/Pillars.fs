module Fuaran.Showcase.Pillars

// ============================================================================
//  The six pillars the site groups its pages by.
//
//  The site's accumulating argument is that these are not N features but one
//  design decision – typed data all the way down – paying out N times across
//  artefact lifecycle, wire portability, machine readability, declarative
//  intent, bit-exact compute, and interactive visualisation. The navigation
//  groups by pillar so that argument is legible. The pages themselves are listed
//  in Registry.fs, which is compiled after the page modules.
// ============================================================================

open Fable.Core.JsInterop

/// The playground lives on its own origin (D8/D10 – one repo, two origins).
/// Prefer the build-time setting; fall back to the canonical permalink domain
/// when unset (dev: both entries on one Vite server, so the domain is the honest
/// target for a real cross-door hop). Defined here rather than in `Pages` because
/// pages compiled ahead of `Pages` link across too — the Navigator page's handoff.
let playgroundOrigin: string =
  let configured: string =
    emitJsExpr () "((import.meta.env && import.meta.env.VITE_PLAYGROUND_ORIGIN) || '')"

  if configured = "" then
    "https://fuaran-ui.live"
  else
    configured

[<RequireQualifiedAccess>]
type Pillar =
  | Value
  | Wire
  | Machine
  | Intent
  | Compute
  | Visual

let allPillars =
  [ Pillar.Value
    Pillar.Wire
    Pillar.Machine
    Pillar.Intent
    Pillar.Compute
    Pillar.Visual ]

let pillarSlug (p: Pillar) : string =
  match p with
  | Pillar.Value -> "value"
  | Pillar.Wire -> "wire"
  | Pillar.Machine -> "machine"
  | Pillar.Intent -> "intent"
  | Pillar.Compute -> "compute"
  | Pillar.Visual -> "visual"

let pillarBySlug (slug: string) : Pillar option =
  allPillars |> List.tryFind (fun p -> pillarSlug p = slug)

/// Concise label for the top navigation bar and card badges.
let pillarNavLabel (p: Pillar) : string =
  match p with
  | Pillar.Value -> "Value"
  | Pillar.Wire -> "Wire"
  | Pillar.Machine -> "Machine"
  | Pillar.Intent -> "Intent"
  | Pillar.Compute -> "Compute"
  | Pillar.Visual -> "Visualisation"

let pillarTitle (p: Pillar) : string =
  match p with
  | Pillar.Value -> "The app is a value"
  | Pillar.Wire -> "One wire, many worlds"
  | Pillar.Machine -> "The machine can see the UI"
  | Pillar.Intent -> "Intent, not implementation"
  | Pillar.Compute -> "Compute as data"
  | Pillar.Visual -> "Visualisation, geometry & 3D"

let pillarBlurb (p: Pillar) : string =
  match p with
  | Pillar.Value ->
    "History, branching, provenance, composition, and portability – an app that is data can be scrubbed, forked, notarised, merged, and teleported."
  | Pillar.Wire ->
    "The same bytes across nine languages, four runtimes, and every delivery target – a single canonical wire format, many conformant hosts."
  | Pillar.Machine ->
    "Introspection, assertions, self-repair, typed agent contracts, and default-deny safety – structured data a machine can read, not pixels it must guess at."
  | Pillar.Intent ->
    "Semantic theming, responsive layout, locale and bidi, accessibility, and declarative controls – you declare intent; the substrate resolves the implementation."
  | Pillar.Compute ->
    "Serializable pipelines, incremental evaluation, op-streamed tables, and deterministic maths – every formula travels on the wire and answers the same bits on every host."
  | Pillar.Visual ->
    "Charts, interactive curves, declarative 2D handles, domain-neutral 3D projection, and conformal geometric algebra – drawn as pure SVG data with zero third-party graphics runtime."
