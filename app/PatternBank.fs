namespace Fuaran.Live

// ============================================================================
//  The Pattern Bank – the fast path. Composition by lookup, not by generation.
//
//  Before reaching for a model, look up a known-good pattern by its structure:
//  describe the kind of node you want + the holes you can fill, and the bank
//  returns which patterns you can run – instantly, with no key and no model call.
//  Pick one and it loads into the playground as a real Fuaran tree you can then
//  edit by prompt.
//
//  The search is the REAL `Fuaran.Core.FunctionRegistry.findBySignature` (the
//  same engine that powers the public `Fuaran.UI.FastPath` package), compiled to
//  JavaScript via Fable: deterministic, total, in-memory. No server. The bank
//  itself (engine + seed catalogues) is the shared shared/PatternBank.fs; this
//  module is the playground's panel over it.
//
//  The panel is a pure `Node` view over its own model (Phase 2078): the two
//  choices — the kind to produce and the context groups to provide — live in
//  the page model, and picking a pattern is a message whose update hands the
//  instantiated tree back to the page to load.
// ============================================================================

module PatternBank =

  open Fuaran.UI
  open Fuaran.UI.Types
  open PatternBankEngine

  let private theBank: Bank<obj> = bank (PatternBankSeeds.playground ())


  // ── the "provide" context groups → the holes they supply ─────────────────
  let private textAddrs =
    [ "metric.label"
      "m0.label"
      "m1.label"
      "m2.label"
      "card.label"
      "card.value"
      "title"
      "headline"
      "sub"
      "heading"
      "body"
      "message"
      "f0"
      "f1"
      "f2" ]


  let private kinds =
    [ None, "Any"
      Some "Box", "Layout"
      Some "Metric", "Metric"
      Some "Card", "Card"
      Some "Callout", "Callout"
      Some "Markdown", "Text" ]

  let private groups = [ "text", "text"; "numbers", "numbers"; "data", "data" ]

  /// The panel's two choices: the node kind to produce (`None` is any), and the
  /// context groups whose holes the visitor can fill.
  type Model =
    { Produce: string option
      Context: Set<string> }

  let init: Model =
    { Produce = None
      Context = Set.ofList [ "text"; "numbers" ] }

  [<RequireQualifiedAccess>]
  type Msg =
    | SetProduce of string option
    | Toggle of group: string
    | Load of patternId: string

  /// The patterns the current choices can run.
  let private matches (model: Model) : Pattern<obj> list =
    findRunnable (query (groupHoles textAddrs model.Context) model.Produce) theBank

  /// Fold a message. The second value is the tree to load into the playground,
  /// when the message picked a pattern.
  let update (msg: Msg) (model: Model) : Model * Node<obj> option =
    match msg with
    | Msg.SetProduce kind -> { model with Produce = kind }, None
    | Msg.Toggle group ->
      { model with
          Context =
            if model.Context.Contains group then
              Set.remove group model.Context
            else
              Set.add group model.Context },
      None
    | Msg.Load patternId -> model, tryPattern patternId theBank |> Option.map (fun p -> instantiate p Map.empty)

  /// A choice button: solid while it is chosen, outlined otherwise.
  let private choice (nodeId: string) (chosen: bool) (label: string) (msg: Msg) : Node<Msg> =
    Fuaran.button
      nodeId
      { Defaults.button<Msg> with
          Label = TextSource.Literal label
          OnClick = Action.dispatch msg }
    |> Node.withAppearance (if chosen then Appearance.Solid else Appearance.Outline)
    |> (if chosen then Node.withTone ToneVariant.Brand else id)

  let private row (nodeId: string) (children: Node<Msg> list) : Node<Msg> =
    Fuaran.box
      nodeId
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 6)
          Children = children }

  /// The pattern-bank panel – pick a pattern and it loads into the playground.
  let view (model: Model) : Node<Msg> =
    let found = matches model

    Fuaran.box
      "fl-pb"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
          Children =
            [ Fuaran.text "fl-pb-intro" "Or search the pattern bank – a known-good app, no key, no model:"
              row
                "fl-pb-kinds"
                [ for kind, label in kinds ->
                    choice ("fl-pb-kind-" + label.ToLowerInvariant()) (model.Produce = kind) label (Msg.SetProduce kind) ]
              row
                "fl-pb-groups"
                [ for group, label in groups ->
                    let on = model.Context.Contains group

                    choice ("fl-pb-group-" + group) on ((if on then "✓ " else "") + label) (Msg.Toggle group) ]
              Fuaran.text "fl-pb-count" (sprintf "%d match · deterministic · 0 ms" (List.length found))
              |> Node.withRole StyleRole.Caption
              Fuaran.box
                "fl-pb-list"
                { Defaults.box with
                    Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 4)
                    Children =
                      [ for p in found ->
                          Fuaran.button
                            ("fl-pb-item-" + p.Id)
                            { Defaults.button<Msg> with
                                Label = TextSource.Literal(p.Title + " " + p.Summary)
                                OnClick = Action.dispatch (Msg.Load p.Id) }
                          |> Node.withAppearance Appearance.Subtle ] } ] }
