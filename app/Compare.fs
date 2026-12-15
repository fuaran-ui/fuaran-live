module Fuaran.Live.Compare

// ============================================================================
//  Comparison mode (F# port of src/compare) – Fuaran vs conventional JS.
//
//  For one prompt, run the SAME provider twice, swapping only the system prompt:
//  once with the Fuaran wire-format prompt (the app's path), once with a
//  conventional "emit raw HTML/JS" baseline. Both arms are single-turn (no tree
//  injection) so they are apples-to-apples. The Fuaran arm's emission is checked
//  by the app's OWN decode/apply loop (it either decodes into a typed tree or it
//  doesn't); the conventional arm gets a loose "looks like markup" check – the
//  point being that the typed arm is verifiably valid or rejected, the freeform
//  arm only plausibly so. Effects go only through the injected `IAIProvider`.
// ============================================================================

open Fuaran.Live.Ports

[<Literal>]
let private MaxTokens = 8192

/// The conventional-baseline system prompt: emit raw front-end code, no typed
/// contract. The contrast the comparison makes visible.
let conventionalPrompt =
  "You are a front-end engineer. Given a request, emit a single self-contained HTML document (inline CSS + JS) that implements the requested UI. Reply with exactly one fenced ```html code block and nothing else."

type ArmResult =
  { Ok: bool
    Text: string
    Valid: bool
    ValidityReason: string }

type CompareResult =
  { Prompt: string
    Fuaran: ArmResult
    Conventional: ArmResult }

let private fuaranValidity (text: string) : bool * string =
  match Session.ingest Session.empty text with
  | Session.Ingested(mode, _) -> true, "decoded + applied as a " + mode
  | Session.IngestFailed e -> false, "rejected: " + e.Kind

/// A loose "looks like front-end markup/code" check for the conventional arm –
/// deliberately permissive (the contrast is that the typed arm is *verifiably*
/// valid, the freeform arm only superficially so).
let private conventionalValidity (text: string) : bool * string =
  let looksLikeMarkup =
    text.Contains("<div")
    || text.Contains("<html")
    || text.Contains("</")
    || text.Contains("function")
    || text.Contains("<!DOCTYPE")

  if looksLikeMarkup then
    true, "looks like HTML/JS (not type-checked)"
  else
    false, "no recognisable markup"

let private runArm
  (provider: IAIProvider)
  (model: string)
  (system: string)
  (prompt: string)
  (validate: string -> bool * string)
  : Async<ArmResult> =
  async {
    let request =
      { System = system
        Messages = [ { Role = User; Content = prompt } ]
        Model = model
        MaxTokens = MaxTokens }

    match! provider.Send request with
    | ProviderOutcome.Error e ->
      return
        { Ok = false
          Text = ""
          Valid = false
          ValidityReason = e.Message }
    | ProviderOutcome.Ok(text, _) ->
      let valid, reason = validate text

      return
        { Ok = true
          Text = text
          Valid = valid
          ValidityReason = reason }
  }

/// Run both arms for `prompt` through `provider`.
let compareEmissions (provider: IAIProvider) (model: string) (prompt: string) : Async<CompareResult> =
  async {
    let! fuaran = runArm provider model SystemPrompt.value prompt fuaranValidity
    let! conventional = runArm provider model conventionalPrompt prompt conventionalValidity

    return
      { Prompt = prompt
        Fuaran = fuaran
        Conventional = conventional }
  }

// ─── the comparison child component (Phase 2078) ─────────────────────────────
//
// A `Fuaran.MVU` component. One union says where the comparison is — never
// run, running, or done with both arms — so "running with an old result" and
// "done but still running" cannot be written. The page owns the prompt, the
// key and the provider, so the Compare button asks the page (an up-call), and
// the page answers with `Start` when it has all three.

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types

type Model =
  | Idle
  | Running
  | Done of CompareResult

[<RequireQualifiedAccess>]
type Msg =
  /// The Compare button.
  | Request
  /// Run both arms on this prompt, at this provider and model.
  | Start of provider: IAIProvider * modelId: string * prompt: string
  /// Both arms came back.
  | Finished of CompareResult
  /// The conversation was cleared.
  | Reset

[<RequireQualifiedAccess>]
type Effect =
  /// The page starts a comparison if it has a prompt and a key (an up-call).
  | Requested
  /// Run both arms.
  | Compare of provider: IAIProvider * modelId: string * prompt: string

let update (msg: Msg) (model: Model) : Model * Step<Msg, Effect> list =
  match msg, model with
  | Msg.Request, Running
  | Msg.Start _, Running -> model, []
  | Msg.Request, _ -> model, [ Do Effect.Requested ]
  | Msg.Start(provider, modelId, prompt), _ -> Running, [ Do(Effect.Compare(provider, modelId, prompt)) ]
  | Msg.Finished result, _ -> Done result, []
  | Msg.Reset, _ -> Idle, []

let handle (effect: Effect) : Handled<Msg> =
  match effect with
  | Effect.Compare(provider, modelId, prompt) ->
    { Invocation =
        { Kind = "compare/run"
          Args = Some modelId
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            Async.StartImmediate(
              async {
                let! result = compareEmissions provider modelId prompt
                deliver "finished" (Msg.Finished result)
              }
            )) }
  // An up-call the page binds; unbound, it does nothing.
  | Effect.Requested ->
    { Invocation =
        { Kind = "compare/requested"
          Args = None
          Destination = Local }
      Perform = fun _ -> Signal ignore }

/// One arm's result: what it was, whether it validated and why, and the text it
/// emitted.
let armView (nodeId: string) (label: string) (arm: ArmResult) : Node<Msg> =
  Fuaran.box
    nodeId
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 6)
        Children =
          [ Fuaran.heading
              (nodeId + "-title")
              { Level = 3
                Text = TextSource.Literal label }
            Fuaran.text (nodeId + "-validity") ((if arm.Valid then "✓ " else "✗ ") + arm.ValidityReason)
            |> Node.withTone (
              if arm.Valid then
                ToneVariant.Success
              else
                ToneVariant.Critical
            )
            |> Node.withRole StyleRole.Caption
            Fuaran.codeBlock (nodeId + "-text") "text" arm.Text ] }
  |> Node.withAppearance Appearance.Outline

/// The comparison pane. `keyPresent`: the page holds a key, without which the
/// button is disabled.
let comparePane (keyPresent: bool) (model: Model) : Node<Msg> =
  Fuaran.box
    "fl-compare"
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Children =
          [ Fuaran.secondaryButton
              "fl-compare-run"
              { Defaults.button<Msg> with
                  Label =
                    TextSource.Literal(
                      if model = Running then
                        "Comparing…"
                      else
                        "Compare on the current prompt"
                    )
                  Disabled = Some(Binding.Static(Some(model = Running || not keyPresent)))
                  OnClick = Action.dispatch Msg.Request }
            match model with
            | Done r ->
              Fuaran.box
                "fl-compare-results"
                { Defaults.box with
                    Layout = BoxLayout.Grid(2, None, Some 12)
                    Children =
                      [ armView "fl-arm-fuaran" "Fuaran (typed, verified)" r.Fuaran
                        armView "fl-arm-conventional" "Conventional JS" r.Conventional ] }
            | Idle
            | Running ->
              Fuaran.text
                "fl-compare-intro"
                "Runs the current prompt twice – typed Fuaran vs conventional HTML/JS – and checks each emission for validity. The typed arm is verifiably valid or rejected; the freeform arm only plausibly so."
              |> Node.withRole StyleRole.Caption ] }
