module Fuaran.Showcase.WhatIf

// ============================================================================
//  The What-If Machine – parallel universes of your plan, side by side. Pillar:
//  "the app is a value" (its business face).
//
//  A scenario is not a copy of a spreadsheet – it is a BRANCH: a small op-set that
//  changes one assumption, with every derived value recomputed. Each active
//  what-if renders as its own live column (a counterfactual mount over a DAG
//  branch of one artefact). The ops drawer shows the real structural tree-diff
//  between the baseline tree and the scenario tree – a scenario is three or four
//  ops, its consequences ripple everywhere. Combine two scenarios that touch
//  different assumptions and they compose; two that touch the SAME assumption
//  genuinely conflict, and the page says so rather than faking a merge. Adopt a
//  column and it becomes the new baseline.
//
//  Honest scope: the revenue model + the compute run in F# (a toy but honest
//  ~4-assumption model, formulas one disclosure away); the ops are the real
//  `TreeOpDiff`; the compose/conflict is decided on the assumption the branch
//  touched. Nothing here needs a server – a plan is a value.
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU
open Fuaran.UI.Ops.Types

module Diff = Fuaran.UI.OpStream.Replay.TreeOpDiff

// ─── The (toy, honest) revenue model ─────────────────────────────────────────

type private Assumptions =
  { Price: float // £ / unit
    Units: float // k units / yr
    Fx: float // % adjustment
    Opex: float } // £k

type private Derived =
  { Revenue: float // £k
    GrossProfit: float // £k
    Margin: float } // %

let private baseline0: Assumptions =
  { Price = 50.0
    Units = 200.0
    Fx = 0.0
    Opex = 6000.0 }

let private compute (a: Assumptions) : Derived =
  let revenue = a.Price * a.Units * (1.0 + a.Fx / 100.0)
  let gp = revenue - a.Opex

  { Revenue = revenue
    GrossProfit = gp
    Margin = (if revenue > 0.0 then gp / revenue * 100.0 else 0.0) }

let private fmtM (k: float) : string = sprintf "£%.1fM" (k / 1000.0)
let private fmtPct (x: float) : string = sprintf "%.0f%%" x

// ─── Scenarios = branch ops on one assumption ────────────────────────────────

type private Scenario =
  { Key: string
    Label: string
    Field: string
    Apply: Assumptions -> Assumptions }

let private scenarios: Scenario list =
  [ { Key = "price10"
      Label = "Price −10%"
      Field = "Price"
      Apply = fun a -> { a with Price = a.Price * 0.9 } }
    { Key = "price20"
      Label = "Price −20%"
      Field = "Price"
      Apply = fun a -> { a with Price = a.Price * 0.8 } }
    { Key = "units15"
      Label = "Units +15%"
      Field = "Units"
      Apply = fun a -> { a with Units = a.Units * 1.15 } }
    { Key = "fx5"
      Label = "FX +5%"
      Field = "Fx"
      Apply = fun a -> { a with Fx = a.Fx + 5.0 } }
    { Key = "opex"
      Label = "Trim opex 15%"
      Field = "Opex"
      Apply = fun a -> { a with Opex = a.Opex * 0.85 } } ]

let private scenarioByKey (k: string) : Scenario option =
  scenarios |> List.tryFind (fun s -> s.Key = k)

// ─── Building the plan tree (canonical ids for diffs, prefixed for render) ───

let private card (id: string) (heading: string) (value: string) : Node<unit> =
  Fuaran.card
    id
    { Defaults.card with
        Heading = Some(TextSource.Literal heading)
        Children = [ Fuaran.markdown (id + "-v") value ] }

let private group (id: string) (heading: string) (children: Node<unit> list) : Node<unit> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Heading = Some(TextSource.Literal heading)
        Children = children }

let private planTree (prefix: string) (a: Assumptions) : Node<unit> =
  let d = compute a

  Fuaran.box
    (prefix + "root")
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
        Role = BoxRole.Section
        Children =
          [ group
              (prefix + "assume")
              "Assumptions"
              [ card (prefix + "price") "Price / unit" (sprintf "£%.0f" a.Price)
                card (prefix + "units") "Units (k)" (sprintf "%.0f" a.Units)
                card (prefix + "fx") "FX adj" (fmtPct a.Fx)
                card (prefix + "opex") "Opex" (fmtM a.Opex) ]
            group
              (prefix + "derived")
              "Derived"
              [ card (prefix + "rev") "Revenue" (fmtM d.Revenue)
                card (prefix + "gp") "Gross profit" (fmtM d.GrossProfit)
                card (prefix + "margin") "Margin" (fmtPct d.Margin) ] ] }

// The op-set a scenario carries = the real tree-diff from baseline to scenario.
let private scenarioOps (baseA: Assumptions) (scenA: Assumptions) : TreeOp<unit> list =
  Diff.diffBatched (planTree "wi-" baseA) (planTree "wi-" scenA)
  |> List.collect (fun op ->
    match op with
    | TreeOp.Batch xs -> xs
    | _ -> [ op ])

let private opSummary (op: TreeOp<unit>) : string =
  let idOf (NodeId s) = s

  match op with
  | TreeOp.UpdateProp(n, path, _) -> sprintf "UpdateProp %s.%s" (idOf n) path
  | TreeOp.ReplaceBinding(n, slot, _) -> sprintf "ReplaceBinding %s.%s" (idOf n) slot
  | TreeOp.InsertChild(p, c) -> sprintf "InsertChild %s ← %s" (idOf p) c.Id
  | TreeOp.RemoveNode n -> sprintf "RemoveNode %s" (idOf n)
  | _ -> "op"

// ─── The page ────────────────────────────────────────────────────────────────

type private Column =
  { Key: string
    Title: string
    Assumptions: Assumptions
    Conflict: string option }

type private Model =
  { Baseline: Assumptions
    Active: string list
    Composed: bool
    OpenOps: string option }

[<RequireQualifiedAccess>]
type private Msg =
  | Toggle of string
  | ToggleCompose
  | ToggleOps of string
  | Adopt of string
  | NoOp

/// The columns to show: baseline, each active scenario, and the composite of
/// the first two active scenarios when the visitor asks to combine them.
let private columnsOf (model: Model) : Column list =
  let baseline = model.Baseline

  let scenCols =
    model.Active
    |> List.choose (fun k ->
      scenarioByKey k
      |> Option.map (fun s ->
        { Key = k
          Title = s.Label
          Assumptions = s.Apply baseline
          Conflict = None }))

  let compositeCol =
    match model.Composed, model.Active with
    | true, a :: b :: _ ->
      match scenarioByKey a, scenarioByKey b with
      | Some sa, Some sb ->
        if sa.Field = sb.Field then
          Some
            { Key = "composite"
              Title = sprintf "%s + %s" sa.Label sb.Label
              Assumptions = baseline
              Conflict =
                Some(
                  sprintf
                    "both change %s – the branches conflict; you cannot hold two %s values at once."
                    sa.Field
                    sa.Field
                ) }
        else
          Some
            { Key = "composite"
              Title = sprintf "Composite · %s + %s" sa.Label sb.Label
              Assumptions = sb.Apply(sa.Apply baseline)
              Conflict = None }
      | _ -> None
    | _ -> None

  { Key = "base"
    Title = "Baseline"
    Assumptions = baseline
    Conflict = None }
  :: scenCols
  @ (compositeCol |> Option.toList)

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Baseline = baseline0
    Active = []
    Composed = false
    OpenOps = None },
  []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Toggle k ->
    let model = { model with Composed = false }

    if List.contains k model.Active then
      { model with
          Active = model.Active |> List.filter (fun x -> x <> k) },
      []
    elif List.length model.Active >= 3 then
      model, [] // three scenarios + baseline is the cap
    else
      { model with
          Active = model.Active @ [ k ] },
      []
  | Msg.ToggleCompose ->
    { model with
        Composed = not model.Composed },
    []
  | Msg.ToggleOps k ->
    { model with
        OpenOps = (if model.OpenOps = Some k then None else Some k) },
    []
  | Msg.Adopt k ->
    match columnsOf model |> List.tryFind (fun c -> c.Key = k) with
    | Some c ->
      { Baseline = c.Assumptions
        Active = []
        Composed = false
        OpenOps = None },
      []
    | None -> model, []
  | Msg.NoOp -> model, []

let private hbox (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private button (id: string) (primary: bool) (label: string) (disabled: bool) (msg: Msg) : Node<Msg> =
  let spec =
    { Defaults.button<Msg> with
        Label = TextSource.Literal label
        OnClick = Action.dispatch msg
        Disabled = (if disabled then Some(Binding.Static(Some true)) else None) }

  if primary then
    Fuaran.primaryButton id spec
  else
    Fuaran.secondaryButton id spec

let private honestyNotes =
  [ "Each column is the same artefact on its own branch – a counterfactual rendered live, side by side. A scenario is a small op-set (open the branch ops), yet its consequences recompute everywhere. Nothing here is a copied spreadsheet."
    "Combine two universes that touch different assumptions and they compose into a fourth column; two that touch the same assumption genuinely conflict – you cannot hold two prices at once – and the page says so rather than faking a merge."
    "Adopt a column and it becomes the new baseline; every scenario then re-branches from there. Planning with an audit trail by construction – which what-if you asked, which ops it carried, when you adopted it."
    "This is the mirror of the Time Machine: not where the app has been, but where it could go. The [app-is-a-value](#/pillar/value) thesis, at the planning layer – no server, a plan is a value." ]

let private view (model: Model) : TreeView<Msg> =
  let baseD = compute model.Baseline
  let active = model.Active

  let chipBar =
    hbox
      "wi-chips"
      [ yield Fuaran.text "wi-chips-label" "Ask a what-if:" |> Node.withRole StyleRole.Caption
        for s in scenarios do
          let on = List.contains s.Key active
          yield button ("wi-chip-" + s.Key) on s.Label (not on && List.length active >= 3) (Msg.Toggle s.Key) ]

  let combineRow =
    if List.length active >= 2 then
      [ button
          "wi-combine-btn"
          false
          (if model.Composed then
             "Un-combine"
           else
             "Combine the first two universes →")
          false
          Msg.ToggleCompose ]
    else
      []

  let deltaBadge (key: string) (delta: float) : Node<Msg> =
    Fuaran.badge
      ("wi-delta-" + key)
      { Label = TextSource.Literal(sprintf "%s%s rev" (if delta >= 0.0 then "+" else "") (fmtM delta)) }
    |> Node.withTone (
      if delta >= 0.0 then
        ToneVariant.Success
      else
        ToneVariant.Critical
    )

  let opsDrawer (c: Column) : Node<Msg> =
    let ops = scenarioOps model.Baseline c.Assumptions

    Fuaran.box
      ("wi-ops-" + c.Key)
      { Defaults.box with
          Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 6)
          Role = BoxRole.Group
          Heading =
            Some(TextSource.Literal(sprintf "this scenario is %d ops – small cause, large effect" (List.length ops)))
          Children =
            [ Fuaran.markdown
                ("wi-ops-list-" + c.Key)
                (ops |> List.map (fun op -> "- `" + opSummary op + "`") |> String.concat "\n") ] }
    |> Node.withSurface SurfaceRole.Sunken

  let columnCard (c: Column) : Node<Msg> =
    let d = compute c.Assumptions
    let delta = d.Revenue - baseD.Revenue
    let isBase = c.Key = "base"

    let body =
      match c.Conflict with
      | Some msg ->
        [ Fuaran.callout
            ("wi-conflict-" + c.Key)
            { Defaults.callout with
                Body = TextSource.Literal("⛔ " + msg) }
          |> Node.withTone ToneVariant.Critical ]
      | None ->
        [ yield planTree ("c-" + c.Key + "-") c.Assumptions |> Node.mapMsg (fun () -> Msg.NoOp)
          if not isBase then
            yield
              hbox
                ("wi-col-actions-" + c.Key)
                [ button
                    ("wi-op-btn-" + c.Key)
                    false
                    (if model.OpenOps = Some c.Key then
                       "Hide the branch ops"
                     else
                       "Show the branch ops")
                    false
                    (Msg.ToggleOps c.Key)
                  button ("wi-adopt-btn-" + c.Key) true "Adopt as the plan" false (Msg.Adopt c.Key) ]
          if model.OpenOps = Some c.Key then
            yield opsDrawer c ]

    Fuaran.card
      ("wi-col-" + c.Key)
      { Defaults.card with
          Heading = Some(TextSource.Literal c.Title)
          Children = (if isBase then [] else [ deltaBadge c.Key delta ]) @ body }
    |> Node.withTone (
      if c.Key = "composite" then
        ToneVariant.Brand
      else
        ToneVariant.Subdued
    )

  let board = hbox "wi-board" (columnsOf model |> List.map columnCard)

  let formula =
    Fuaran.disclosure
      "wi-formula"
      { Defaults.disclosure<Msg> with
          Heading = TextSource.Literal "The formulas (for the engineer reading over the CFO's shoulder)"
          Children =
            [ Fuaran.codeBlock
                "wi-formula-body"
                "text"
                "revenue      = price × units × (1 + fx/100)\ngross_profit = revenue − opex\nmargin       = gross_profit / revenue\n\nA scenario changes ONE assumption; every derived value recomputes.\nThe branch ops are the tree-diff from baseline to the scenario tree." ] }

  Exhibit.frameTree
    "wi"
    "The What-If Machine"
    (Exhibit.ledeTree
      "px-lede-wi"
      "Ask “what if we cut price 10%, or grow units 15%?” – and parallel universes of your plan open side by side, each a real live app on its own branch. Pick the future you like; it becomes the plan.")
    ([ chipBar ] @ combineRow @ [ board; formula ])
    (Exhibit.honestyMarkdownTree "px-honesty-wi" "Scenario planning is version control in a business suit" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
