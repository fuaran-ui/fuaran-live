module Fuaran.Showcase.GrepApps

// ============================================================================
//  Grep Your Apps – structural search over a corpus of applications; the results
//  ARE the running apps. Pillar: "the app is a value".
//
//  When apps are data, a corpus of apps is a database and structural search over
//  interfaces is an ordinary query – you cannot SQL a folder of React components.
//  Each corpus entry is a real `Node<unit>` tree, rendered small and LIVE (not a
//  screenshot). The query chips compile to real structural predicates evaluated
//  in-memory over the decoded trees; matched nodes glow inside each result, so the
//  highlight proves the query matched STRUCTURE, not metadata. The reveal panel
//  shows the JSONPath-like predicate each chip compiled to over the wire format.
//
//  Honest scope: the corpus + the predicate engine run for real, client-side,
//  in-memory over the trees (the plan's stated v1 – no store needed). In
//  production the same retrieval rides the shipped signature-searchable pattern
//  bank; here the tree-walk predicates are self-contained and honest.
// ============================================================================

open Fuaran.Core
open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

// ─── Corpus authoring helpers ────────────────────────────────────────────────

let private metric (id: string) (label: string) (value: float) (tone: ToneVariant) : Node<unit> =
  Fuaran.metric
    id
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value) }
  |> Node.withTone tone

let private card (id: string) (heading: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private callout (id: string) (tone: ToneVariant) (heading: string) (body: string) : Node<unit> =
  Fuaran.callout
    id
    { Defaults.callout with
        Heading = Some(TextSource.Literal heading)
        Body = TextSource.Literal body }
  |> Node.withTone tone

let private button (id: string) (label: string) (act: Action<unit>) : Node<unit> =
  Fuaran.primaryButton
    id
    { Defaults.button with
        Label = TextSource.Literal label
        OnClick = act }

let private gridBox (id: string) (children: Node<unit> list) : Node<unit> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Grid(3, None, Some 8)
        Role = BoxRole.Group
        Children = children }

let private dash (id: string) (heading: string) (children: Node<unit> list) : Node<unit> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal heading)
        Children = children }

// ─── The corpus – real app trees, globally-unique node ids ───────────────────

type private App =
  { Id: string
    Name: string
    Tree: Node<unit> }

let private corpus: App list =
  [ { Id = "sales"
      Name = "Sales dashboard"
      Tree =
        dash
          "a1-root"
          "Sales dashboard"
          [ metric "a1-rev" "Revenue" 128000.0 ToneVariant.Default
            metric "a1-ord" "Orders" 1318.0 ToneVariant.Default
            callout "a1-cta" ToneVariant.Brand "Headline" "Revenue up 18% QoQ." ] }
    { Id = "alerts"
      Name = "Ops alerts"
      Tree =
        dash
          "a2-root"
          "Ops alerts"
          [ callout "a2-inc" ToneVariant.Critical "Incident" "Database latency is high."
            Fuaran.markdown "a2-log" "3 alerts currently open." ] }
    { Id = "regions"
      Name = "Region grid"
      Tree =
        dash
          "a3-root"
          "Regions"
          [ gridBox
              "a3-grid"
              [ card "a3-emea" "EMEA" "£5,900"
                card "a3-apac" "APAC" "£4,200"
                card "a3-amer" "Americas" "£6,750" ] ] }
    { Id = "support"
      Name = "Support form"
      Tree =
        dash
          "a4-root"
          "Support"
          [ Fuaran.markdown "a4-f" "Describe your issue and we'll get back to you."
            button "a4-submit" "Submit ticket" (Action.Notify("tickets/submit", JStr "new")) ] }
    { Id = "revreport"
      Name = "Revenue report"
      Tree =
        dash
          "a5-root"
          "Revenue report"
          [ gridBox "a5-grid" [ card "a5-q1" "Q1" "£2.4M"; card "a5-q2" "Q2" "£2.6M" ]
            callout "a5-warn" ToneVariant.Warning "Below target" "Margin is 3 points under plan." ] }
    { Id = "settings"
      Name = "Settings"
      Tree =
        dash
          "a6-root"
          "Settings"
          [ card "a6-prof" "Profile" "Edit your details"
            card "a6-bill" "Billing" "Manage your plan"
            button "a6-save" "Save changes" (Action.SetState("saved", Some(JBool true), None)) ] }
    { Id = "marketing"
      Name = "Product page"
      Tree =
        dash
          "a7-root"
          "Product"
          [ Fuaran.markdown "a7-hero" "The fastest way to ship an interface."
            button "a7-cta" "Get started" (Action.navigate "signup") ] }
    { Id = "kpiwall"
      Name = "KPI wall"
      Tree =
        dash
          "a8-root"
          "KPIs"
          [ metric "a8-users" "Users" 18204.0 ToneVariant.Default
            metric "a8-sess" "Sessions" 44120.0 ToneVariant.Default
            metric "a8-churn" "Churn %" 2.1 ToneVariant.Warning
            metric "a8-mrr" "MRR" 128000.0 ToneVariant.Default ] }
    { Id = "audit"
      Name = "Compliance audit"
      Tree =
        dash
          "a9-root"
          "Audit"
          [ callout "a9-fail" ToneVariant.Critical "2 controls failing" "Access review overdue."
            gridBox "a9-grid" [ card "a9-c1" "SOC 2" "pass"; card "a9-c2" "GDPR" "review" ] ] } ]

// ─── Structural facts + predicates ───────────────────────────────────────────

let private idOf (n: Node<unit>) : string = n.Id

let private toneStr (t: ToneVariant) : string =
  match t with
  | ToneVariant.Brand -> "Brand"
  | ToneVariant.Critical -> "Critical"
  | ToneVariant.Warning -> "Warning"
  | ToneVariant.Success -> "Success"
  | ToneVariant.Info -> "Info"
  | ToneVariant.Subdued -> "Subdued"
  | ToneVariant.Default -> "Default"

let private txt (ts: TextSource) : string =
  match ts with
  | TextSource.Literal s -> s
  | _ -> ""

let rec private dispatches (a: Action<unit>) : bool =
  match a with
  | Action.Chain xs -> List.exists dispatches xs
  | _ -> true

type private Fact =
  { Id: string
    Kind: string
    Tone: string
    Text: string
    Dispatches: bool }

let private childrenOf (n: Node<unit>) : Node<unit> list =
  match n.Kind with
  | NodeKind.Box s -> s.Children
  | _ -> []

let private factOf (n: Node<unit>) : Fact =
  let kind, tone, text, disp =
    match n.Kind with
    | NodeKind.Box s ->
      let k =
        match s.Layout with
        | LayoutMode.Grid _ -> "Grid"
        | _ -> "Box"

      k, "Default", (s.Heading |> Option.map txt |> Option.defaultValue ""), false
    | NodeKind.Metric s ->
      let t = n.Style |> Option.map _.Tone |> Option.defaultValue ToneVariant.Default
      "Metric", toneStr t, txt s.Label, false
    | NodeKind.Callout s ->
      let t = n.Style |> Option.map _.Tone |> Option.defaultValue ToneVariant.Default
      "Callout", toneStr t, (s.Heading |> Option.map txt |> Option.defaultValue "") + " " + txt s.Body, false
    | NodeKind.Markdown s -> "Markdown", "Default", txt s.Text, false
    | NodeKind.Heading s -> "Heading", "Default", txt s.Text, false
    | NodeKind.Button s -> "Button", "Default", txt s.Label, dispatches s.OnClick
    | _ -> "Other", "Default", "", false

  { Id = idOf n
    Kind = kind
    Tone = tone
    Text = text
    Dispatches = disp }

let rec private flatten (n: Node<unit>) : Node<unit> list =
  n :: (childrenOf n |> List.collect flatten)

let private facts (app: App) : Fact list = flatten app.Tree |> List.map factOf

// A chip: a label, the predicate string it compiles to, and a matcher returning
// the node ids that satisfy it in an app.
type private Chip =
  { Key: string
    Label: string
    Predicate: string
    Match: App -> string list }

let private byFact (pred: Fact -> bool) (app: App) : string list =
  facts app |> List.filter pred |> List.map (fun f -> f.Id)

// The Dashboard-with->=3-children structural predicate (whole-tree, not per-node).
let private dashboardWide (app: App) : string list =
  flatten app.Tree
  |> List.filter (fun n ->
    match n.Kind with
    | NodeKind.Box s -> s.Role = BoxRole.Section && List.length s.Children >= 3
    | _ -> false)
  |> List.map idOf

let private chips: Chip list =
  [ { Key = "metric"
      Label = "has: Metric"
      Predicate = "$..* [ kind.$type == \"Metric\" ]"
      Match = byFact (fun f -> f.Kind = "Metric") }
    { Key = "grid"
      Label = "has: DataGrid"
      Predicate = "$..* [ kind.layout.$type == \"Grid\" ]"
      Match = byFact (fun f -> f.Kind = "Grid") }
    { Key = "callout"
      Label = "has: Callout"
      Predicate = "$..* [ kind.$type == \"Callout\" ]"
      Match = byFact (fun f -> f.Kind = "Callout") }
    { Key = "button"
      Label = "has: Button"
      Predicate = "$..* [ kind.$type == \"Button\" ]"
      Match = byFact (fun f -> f.Kind = "Button") }
    { Key = "critical"
      Label = "tone: Critical"
      Predicate = "$..* [ style.tone == \"Critical\" ]"
      Match = byFact (fun f -> f.Tone = "Critical") }
    { Key = "brand"
      Label = "tone: Brand"
      Predicate = "$..* [ style.tone == \"Brand\" ]"
      Match = byFact (fun f -> f.Tone = "Brand") }
    { Key = "dispatch"
      Label = "dispatches: an action"
      Predicate = "$..* [ kind.$type == \"Button\" && onClick != Chain[] ]"
      Match = byFact (fun f -> f.Dispatches) }
    { Key = "dash3"
      Label = "children-of: Section >= 3"
      Predicate = "$..[ role == \"Section\" && children.length >= 3 ]"
      Match = dashboardWide } ]

// ─── Highlight for matched nodes ─────────────────────────────────────────────
//
// The match is structural, so the highlight is too: every matched node is
// restyled in the tree itself (loud emphasis, outline appearance) before it is
// rendered, rather than painted onto the DOM afterwards.

let rec private highlight (ids: Set<string>) (n: Node<unit>) : Node<unit> =
  let n =
    match n.Kind with
    | NodeKind.Box s ->
      { n with
          Kind =
            NodeKind.Box
              { s with
                  Children = s.Children |> List.map (highlight ids) } }
    | _ -> n

  if Set.contains n.Id ids then
    n |> Node.withEmphasis Emphasis.Loud |> Node.withAppearance Appearance.Outline
  else
    n

// ─── The page ────────────────────────────────────────────────────────────────

type private Model = { Active: Set<string>; Term: string }

[<RequireQualifiedAccess>]
type private Msg =
  | Toggle of string
  | SetTerm of string
  | NoOp

let private init (_flags: string) : Model * Step<Msg, NoEffect> list = { Active = Set.empty; Term = "" }, []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Toggle k ->
    { model with
        Active =
          (if Set.contains k model.Active then
             Set.remove k model.Active
           else
             Set.add k model.Active) },
    []
  | Msg.SetTerm t -> { model with Term = t }, []
  | Msg.NoOp -> model, []

let private honestyNotes =
  [ "Every result is a real app tree rendered live and small – not a screenshot. Matched nodes are outlined inside each result, because the query matched structure, not a metadata tag."
    "Each chip compiles to a real structural predicate over the canonical wire format, evaluated in-memory across the corpus – you cannot do this to a folder of React components, because they are not data. Your UI has a schema, so it has a query language."
    "Honest scope: this is a curated in-memory corpus and a tree-walk predicate engine – the plan's v1, no store required. In production the same retrieval rides the shipped signature-searchable pattern bank; the demo's predicates are self-contained."
    "A corpus of apps is a database – structural search is the marketplace, the pattern bank, and coverage ledgers wearing a friendly face. The [app-is-a-value](#/pillar/value) thesis, at corpus scale." ]

let private view (model: Model) : TreeView<Msg> =
  let activeChips = chips |> List.filter (fun c -> Set.contains c.Key model.Active)
  let termTrim = model.Term.Trim().ToLower()

  // An app matches when EVERY active chip matches AND (if a term is set) some
  // node's text contains it. Matched ids = union of all matching node ids.
  let matchApp (app: App) : bool * string list =
    let chipHits = activeChips |> List.map (fun c -> c.Match app)
    let chipsOk = chipHits |> List.forall (fun ids -> not (List.isEmpty ids))

    let termIds =
      if termTrim = "" then
        []
      else
        facts app
        |> List.filter (fun f -> f.Text.ToLower().Contains termTrim)
        |> List.map (fun f -> f.Id)

    let termOk = termTrim = "" || not (List.isEmpty termIds)
    let allIds = (List.concat chipHits) @ termIds |> List.distinct
    (chipsOk && termOk, allIds)

  let shown =
    corpus
    |> List.map (fun app -> app, matchApp app)
    |> List.filter (fun (_, (ok, _)) -> ok)

  let chipBar =
    Fuaran.box
      "gy-chips"
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
          Role = BoxRole.Group
          Children =
            [ for c in chips ->
                let spec =
                  { Defaults.button<Msg> with
                      Label = TextSource.Literal c.Label
                      OnClick = Action.dispatch (Msg.Toggle c.Key) }

                if Set.contains c.Key model.Active then
                  Fuaran.primaryButton ("gy-chip-" + c.Key) spec
                else
                  Fuaran.secondaryButton ("gy-chip-" + c.Key) spec ] }

  let termField =
    Fuaran.filters
      "gy-term"
      [ { Name = "term"
          Label = TextSource.Literal "bound-to:"
          Kind = FormFieldKind.textControl (Binding.Static(Some model.Term), Msg.SetTerm >> Action.dispatch) } ]

  let reveal =
    if List.isEmpty activeChips && termTrim = "" then
      []
    else
      let preds =
        [ for c in activeChips do
            yield c.Predicate
          if termTrim <> "" then
            yield sprintf "$..* [ text ~ \"%s\" ]" termTrim ]

      [ Fuaran.box
          "gy-reveal"
          { Defaults.box with
              Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 6)
              Role = BoxRole.Group
              Heading = Some(TextSource.Literal "The query compiled to these structural predicates over the wire")
              Children = [ Fuaran.codeBlock "gy-preds" "text" (String.concat "\n" preds) ] }
        |> Node.withSurface SurfaceRole.Sunken ]

  let countLine =
    Fuaran.text
      "gy-count"
      (sprintf
        "%d of %d apps match – the results below are the live apps, matched nodes highlighted"
        (List.length shown)
        (List.length corpus))
    |> Node.withRole StyleRole.Caption

  let wall =
    Fuaran.box
      "gy-wall"
      { Defaults.box with
          Layout = LayoutMode.Grid(3, None, Some 12)
          Role = BoxRole.Group
          Children =
            [ for (app, (_, ids)) in shown ->
                Fuaran.card
                  ("gy-thumb-" + app.Id)
                  { Defaults.card with
                      Heading = Some(TextSource.Literal app.Name)
                      Children = [ highlight (Set.ofList ids) app.Tree |> Node.mapMsg (fun () -> Msg.NoOp) ] } ] }

  Exhibit.frameTree
    "gy"
    "Grep Your Apps"
    (Exhibit.ledeTree
      "px-lede-gy"
      "Query a database of applications – “find every app with a data grid, or a Critical alert, or bound to revenue” – and the search results ARE the running apps.")
    ([ chipBar; termField ] @ reveal @ [ countLine; wall ])
    (Exhibit.honestyMarkdownTree "px-honesty-gy" "The results are the apps" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
