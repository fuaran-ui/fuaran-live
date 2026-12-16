namespace Fuaran.Showcase

// ============================================================================
//  The Pattern Bank – composition by lookup, not by generation. Pillar: "the
//  machine can see the UI".
//
//  Describe the shape you want – the holes you can fill, the kind of node you
//  want to produce – and the bank returns which known patterns you can run,
//  instantly. The search is the REAL `Fuaran.Core.FunctionRegistry.findBySignature`
//  (the same engine that powers the shipped `Fuaran.UI.FastPath` package),
//  compiled to JavaScript via Fable: deterministic, total, in-memory. No model
//  call, no server, zero latency. Pick a match and it instantiates into a real
//  Fuaran tree you can render, export, or keep building on.
//
//  This is the fast path: before reaching for a model, look up a known-good
//  pattern by its structure. It is the anti-generative half of AI composition –
//  a pattern can't be hallucinated, and it resolves in microseconds.
//
//  The bank itself – the engine and the seed catalogues – is the one shared
//  definition in ../shared/PatternBank.fs, which the playground compiles too;
//  this module is the showcase page over it. Nothing needs a server.
// ============================================================================

module PatternBank =

  open Fuaran.MVU
  open Fuaran.UI
  open Fuaran.UI.Types
  open Fuaran.UI.MVU
  open Fuaran.UI.OpStream.Abstractions
  open Fuaran.Live.PatternBankEngine

  let private theBank: Bank<unit> = bank (Fuaran.Live.PatternBankSeeds.showcase ())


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
      "cta"
      "heading"
      "body"
      "message"
      "f0"
      "f1"
      "f2" ]

  let private kinds =
    [ None, "Any"
      Some "Box", "Dashboard"
      Some "Metric", "Metric"
      Some "Card", "Card"
      Some "Callout", "Callout"
      Some "Markdown", "Text" ]

  let private groups =
    [ "text", "labels & copy"; "numbers", "numbers"; "data", "a data table" ]

  type private Model =
    { Produce: string option
      Context: Set<string>
      Selected: string option }

  [<RequireQualifiedAccess>]
  type private Msg =
    | SetProduce of string option
    | SetContext of group: string * on: bool
    | Select of string
    | NoOp

  let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
    { Produce = None
      Context = Set.ofList [ "text"; "numbers" ]
      Selected = None },
    []

  let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
    match msg with
    | Msg.SetProduce k -> { model with Produce = k }, []
    | Msg.SetContext(g, true) ->
      { model with
          Context = Set.add g model.Context },
      []
    | Msg.SetContext(g, false) ->
      { model with
          Context = Set.remove g model.Context },
      []
    | Msg.Select id -> { model with Selected = Some id }, []
    | Msg.NoOp -> model, []

  // ── the query panel ──────────────────────────────────────────────────────
  let private kindKey (k: string option) : string = defaultArg k "any"

  let private queryPanel (model: Model) : Node<Msg> =
    let produce: FilterSpec<Msg> =
      { Name = "produce"
        Label = TextSource.Literal "I want to produce"
        Kind =
          FormFieldKind.segmentedChoiceControl (
            Binding.Static(
              Some
                [ for k, label in kinds ->
                    ({ Value = kindKey k
                       Label = TextSource.Literal label }
                    : SelectOption) ]
            ),
            Binding.Static(Some(kindKey model.Produce)),
            fun v ->
              let chosen = defaultArg v "any"

              kinds
              |> List.tryFind (fun (k, _) -> kindKey k = chosen)
              |> Option.map fst
              |> Option.defaultValue None
              |> Msg.SetProduce
              |> Action.dispatch
          ) }

    let provide (g: string, label: string) : FilterSpec<Msg> =
      { Name = "provide-" + g
        Label = TextSource.Literal("I can provide " + label)
        Kind =
          FormFieldKind.checkboxControl (
            Binding.Static(Some(model.Context.Contains g)),
            fun on -> Action.dispatch (Msg.SetContext(g, on))
          ) }

    Exhibit.panelTree
      "pb-query"
      "Describe the shape you want"
      "The node kind you want to produce, and the holes you can fill."
      [ Fuaran.filters "pb-query-controls" (produce :: List.map provide groups)
        |> Exhibit.part "pills" ]

  // ── the results ──────────────────────────────────────────────────────────
  let private resultCard (model: Model) (p: Pattern<unit>) : Node<Msg> =
    let chosen = model.Selected = Some p.Id

    Fuaran.card
      ("pb-result-" + p.Id)
      { Defaults.card with
          Heading = Some(TextSource.Literal p.Title)
          Children =
            [ Fuaran.markdown ("pb-result-summary-" + p.Id) p.Summary
              |> Exhibit.part "pb-summary"
              Fuaran.markdown
                ("pb-result-needs-" + p.Id)
                ("needs " + (holeNames p |> List.distinct |> String.concat ", "))
              |> Node.withRole StyleRole.Caption
              |> Exhibit.part "pb-needs"
              (if chosen then
                 Fuaran.primaryButton
               else
                 Fuaran.secondaryButton)
                ("pb-result-pick-" + p.Id)
                { Defaults.button<Msg> with
                    Label = TextSource.Literal(if chosen then "Instantiated below" else "Instantiate")
                    OnClick = Action.dispatch (Msg.Select p.Id) } ] }
    |> (if chosen then Node.withTone ToneVariant.Brand else id)
    |> Exhibit.part (if chosen then "pb-result pb-result-on" else "pb-result")

  let private resultsPanel (model: Model) (matches: Pattern<unit> list) : Node<Msg> =
    Exhibit.sectionTree
      "pb-results"
      (sprintf "%d patterns match" (List.length matches))
      [ Fuaran.text "pb-results-note" "no model · no server · 0 ms"
        |> Exhibit.part "pb-latency"
        if List.isEmpty matches then
          Fuaran.markdown "pb-empty" "Nothing matches – turn on more context above."
        else
          Exhibit.tilesTree "pb-results-grid" 16.0 [ for p in matches -> resultCard model p ] ]

  // ── the selected pattern preview ─────────────────────────────────────────
  let private previewPanel (model: Model) : Node<Msg> =
    match model.Selected |> Option.bind (fun id -> tryPattern id theBank) with
    | None ->
      Fuaran.markdown "pb-preview-hint" "Pick a match to instantiate it into a real Fuaran app."
      |> Node.withRole StyleRole.Caption
    | Some p ->
      let tree = instantiate p Map.empty
      let wire = CanonicalJson.encodeNode tree

      Exhibit.panelTree
        "pb-preview"
        ("Instantiated: " + p.Title)
        "a real Fuaran tree – render it, export it, keep building"
        [ tree |> Node.mapMsg (fun () -> Msg.NoOp)
          Exhibit.wireDrawerTree "pb-wire" "The wire" wire ]

  let private liveNote: Node<Msg> =
    Fuaran.markdown
      "pb-live-note"
      ("**The fast path.** In the ["
       + "fuaran-live playground]("
       + Fuaran.Showcase.Pillars.playgroundOrigin
       + "), this is what happens before you reach for a model: look up a known-good pattern by its structure, get a real app instantly, then edit or prompt from there.")
    |> Node.withSurface SurfaceRole.Sunken
    |> Exhibit.part "pb-live-note"

  let private honestyNotes: string list =
    [ "The search is the real Fuaran.Core signature-search engine (findBySignature), compiled to JavaScript via Fable – the same engine that powers the shipped Fuaran.UI.FastPath package. It is deterministic and total: a pattern is matched by its structure (the node kind it produces + the holes it requires), never guessed, and it resolves in-memory with no model call and no network."
      "Each match instantiates into a genuine Fuaran tree, rendered here through the real renderer; the wire JSON is the canonical encoding. Two patterns are compute-bound – their value is a real transform pipeline evaluated client-side, so even a data-driven figure needs no server."
      "This is composition by lookup, the anti-generative half of AI-built UI: the pattern bank is what the machine consults first, and only when it misses does generation take over. The bank here is the site's own, one definition the playground's pattern bank shares."
      "The interface is structured data a machine can search – the [machine-can-see-the-UI](#/pillar/machine) thesis, applied to composition itself." ]

  let private view (model: Model) : TreeView<Msg> =
    let matches =
      findRunnable (query (groupHoles textAddrs model.Context) model.Produce) theBank

    Exhibit.frameTree
      "pb"
      "The Pattern Bank"
      (Exhibit.ledeTree
        "px-lede-pb"
        "Describe the shape you want – the bank finds a runnable pattern instantly. No model call, no server, zero latency. Composition by lookup, not by generation.")
      [ queryPanel model; resultsPanel model matches; previewPanel model; liveNote ]
      (Exhibit.honestyMarkdownTree "px-honesty-pb" "How honest is this?" honestyNotes)
    |> TreeView.ofTree

  let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
    Component.plain init update (fun _ -> Map.empty) view

  /// Lazy-linked child body erased at the module's concrete types.
  let childBody: ChildBody<string, TreeView<obj>> =
    ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
