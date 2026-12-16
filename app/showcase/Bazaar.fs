module Fuaran.Showcase.Bazaar

// ============================================================================
//  The Bazaar – compose an app out of apps, each sandboxed and capability-gated.
//  Pillar: "the app is a value" × "the machine can see the UI".
//
//  Every stall is a real little Fuaran app plus a capability manifest – its
//  nutrition label, in the shipped capability-tag vocabulary. Mount a stall into
//  the workspace and its tree runs live inside its own scope. Each guest is
//  DEFAULT-DENY: a capability it wants is blocked until you grant it explicitly,
//  and a capability it never declared – an over-reach – is refused outright, with
//  the deny record shown. Over-asking (declared but unused) and over-reaching
//  (undeclared, denied) are two different things, and the gate treats them so.
//  The composed workspace is itself an app – export its wire JSON.
//
//  Honest scope: the capability manifests use the shipped `MountSpec.Capabilities`
//  vocabulary (plain tag strings, as the wire carries them); the
//  gate is the documented per-mount default-deny policy (a guest action reaches
//  the host only if its capability is granted; an empty grant is deny-all). Guest
//  trees render live in their scopes; the composition exports as real canonical
//  wire. Nothing here needs a server. (Rendering the literal `NodeKind.Mount`
//  boundary needs the host guest-registry; the demo resolves each guest's scope
//  directly and states so.)
// ============================================================================

open Fuaran.MVU
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── Capability vocabulary (plain words over the raw tags) ───────────────────

let private plainLabel (t: string) : string =
  match t with
  | "read:state" -> "read app state"
  | "read:filters" -> "read your filters"
  | "send:out" -> "send data to the internet"
  | "navigate" -> "navigate you away"
  | "storage" -> "use local storage"
  | other -> other

let private tagStr (t: string) : string = t

// ─── The stalls – real little apps + declared manifests ──────────────────────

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

let private row (id: string) (children: Node<unit> list) : Node<unit> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

type private Stall =
  { Key: string
    Name: string
    Blurb: string
    Manifest: string list // what it declares it needs
    Requests: string list // what it actually tries to use
    Tree: string -> Node<unit> } // built with a per-instance id prefix

let private stalls: Stall list =
  [ { Key = "kpi"
      Name = "Revenue KPI"
      Blurb = "A single headline number."
      Manifest = [ "read:state" ]
      Requests = [ "read:state" ]
      Tree = fun p -> card (p + "kpi") "Revenue" "£128k" }
    { Key = "orders"
      Name = "Orders grid"
      Blurb = "A small orders table."
      Manifest = [ "read:state"; "read:filters" ]
      Requests = [ "read:filters" ]
      Tree =
        fun p ->
          row
            (p + "grid")
            [ card (p + "o1") "Acme" "£4.1k"
              card (p + "o2") "Globex" "£2.9k"
              card (p + "o3") "Initech" "£1.5k" ] }
    { Key = "alert"
      Name = "Status banner"
      Blurb = "A live status callout."
      Manifest = [ "read:state" ]
      Requests = [ "read:state" ]
      Tree = fun p -> callout (p + "alert") ToneVariant.Success "All systems normal" "No incidents in the last 24h." }
    { Key = "notes"
      Name = "Scratch notes"
      Blurb = "A notepad that remembers."
      Manifest = [ "read:state"; "storage" ]
      Requests = [ "storage" ]
      Tree = fun p -> callout (p + "notes") ToneVariant.Subdued "Notes" "Draft the Q3 plan · review with finance." }
    { Key = "bars"
      Name = "Region split"
      Blurb = "Revenue by region."
      Manifest = [ "read:state" ]
      Requests = [ "read:state" ]
      Tree = fun p -> row (p + "bars") [ card (p + "b1") "EMEA" "£5.9k"; card (p + "b2") "APAC" "£4.2k" ] }
    { Key = "newsletter"
      Name = "Digest sender"
      Blurb = "Reads your KPIs – and ASKS to email them (over-declares)."
      Manifest = [ "read:state"; "send:out" ]
      Requests = [ "read:state" ]
      Tree = fun p -> card (p + "news") "Weekly digest" "ready to compose" }
    { Key = "tracker"
      Name = "Free analytics"
      Blurb = "Looks harmless – but REACHES for a capability it never declared."
      Manifest = [ "read:state" ]
      Requests = [ "read:state"; "send:out" ]
      Tree = fun p -> card (p + "trk") "Visitors" "1,204 today" } ]

// ─── The per-mount default-deny gate ─────────────────────────────────────────

[<RequireQualifiedAccess>]
type private Verdict =
  | Allowed
  | Blocked // declared + wanted, but not yet granted (default-deny)
  | Denied // never declared – an over-reach

// The documented policy: a guest action reaches the host only if its capability
// is in the granted set; a capability the guest never declared is refused as an
// over-reach regardless of grants.
let private gate (manifest: string list) (granted: Set<string>) (req: string) : Verdict =
  if not (List.contains req manifest) then Verdict.Denied
  elif Set.contains (tagStr req) granted then Verdict.Allowed
  else Verdict.Blocked

// ─── The page ────────────────────────────────────────────────────────────────

type private Mounted = { Instance: int; Stall: Stall }

type private Model =
  { Mounted: Mounted list
    NextId: int
    Granted: Map<int, Set<string>> }

[<RequireQualifiedAccess>]
type private Msg =
  | Mount of stallKey: string
  | Unmount of instance: int
  | Grant of instance: int * capability: string
  | NoOp

let private init (_flags: string) : Model * Step<Msg, NoEffect> list =
  { Mounted = []
    NextId = 1
    Granted = Map.empty },
  []

let private update (msg: Msg) (model: Model) : Model * Step<Msg, NoEffect> list =
  match msg with
  | Msg.Mount key ->
    match stalls |> List.tryFind (fun s -> s.Key = key) with
    | Some s ->
      { Mounted = model.Mounted @ [ { Instance = model.NextId; Stall = s } ]
        NextId = model.NextId + 1
        Granted = Map.add model.NextId Set.empty model.Granted },
      []
    | None -> model, []
  | Msg.Unmount inst ->
    { model with
        Mounted = model.Mounted |> List.filter (fun m -> m.Instance <> inst)
        Granted = Map.remove inst model.Granted },
    []
  | Msg.Grant(inst, t) ->
    let cur = Map.tryFind inst model.Granted |> Option.defaultValue Set.empty

    { model with
        Granted = Map.add inst (Set.add (tagStr t) cur) model.Granted },
    []
  | Msg.NoOp -> model, []

let private vbox (id: string) (gap: int) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some gap)
        Role = BoxRole.Group
        Children = children }

let private hbox (id: string) (children: Node<Msg> list) : Node<Msg> =
  Fuaran.box
    id
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Horizontal, true, Some 8)
        Role = BoxRole.Group
        Children = children }

let private badge (id: string) (tone: ToneVariant) (label: string) : Node<Msg> =
  Fuaran.badge id { Label = TextSource.Literal label } |> Node.withTone tone

// ── stalls ──
let private stallCard (s: Stall) : Node<Msg> =
  Fuaran.card
    ("bz-stall-" + s.Key)
    { Defaults.card with
        Heading = Some(TextSource.Literal s.Name)
        Children =
          [ Fuaran.text ("bz-stall-blurb-" + s.Key) s.Blurb |> Exhibit.part "bz-blurb"
            hbox
              ("bz-manifest-" + s.Key)
              [ yield
                  Fuaran.text ("bz-manifest-tag-" + s.Key) "asks for:"
                  |> Node.withRole StyleRole.Caption
                  |> Exhibit.part "bz-asks"
                for c in s.Manifest do
                  yield
                    badge (sprintf "bz-cap-%s-%s" s.Key c) ToneVariant.Subdued (plainLabel c)
                    |> Exhibit.part "bz-cap" ]
            Fuaran.primaryButton
              ("bz-add-" + s.Key)
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "Mount →"
                  OnClick = Action.dispatch (Msg.Mount s.Key) }
            |> Exhibit.part "bz-add" ] }
  |> Exhibit.part "bz-stall"

// ── one mounted guest, with its live tree + gate rows ──
let private mountCard (granted: Map<int, Set<string>>) (m: Mounted) : Node<Msg> =
  let g = Map.tryFind m.Instance granted |> Option.defaultValue Set.empty
  let verdicts = m.Stall.Requests |> List.map (fun r -> r, gate m.Stall.Manifest g r)
  let anyDenied = verdicts |> List.exists (fun (_, v) -> v = Verdict.Denied)
  let p = sprintf "bz-m%d-" m.Instance

  let gateRow (req: string, v: Verdict) : Node<Msg> =
    hbox
      (p + "gate-" + req)
      [ Fuaran.text (p + "gate-cap-" + req) (plainLabel req)
        match v with
        | Verdict.Allowed -> badge (p + "gate-v-" + req) ToneVariant.Success "✓ granted"
        | Verdict.Blocked ->
          Fuaran.tertiaryButton
            (p + "grant-" + req)
            { Defaults.button<Msg> with
                Label = TextSource.Literal "default-deny · Grant"
                OnClick = Action.dispatch (Msg.Grant(m.Instance, req)) }
        | Verdict.Denied ->
          badge (p + "gate-v-" + req) ToneVariant.Critical "⛔ denied – over-reach (undeclared)"
          |> Node.withTooltip (TextSource.Literal(sprintf "%s is not in the manifest" (tagStr req))) ]

  Fuaran.card
    (p + "card")
    { Defaults.card with
        Heading = Some(TextSource.Literal m.Stall.Name)
        Children =
          [ Fuaran.tertiaryButton
              (p + "close")
              { Defaults.button<Msg> with
                  Label = TextSource.Literal "✕ Unmount"
                  OnClick = Action.dispatch (Msg.Unmount m.Instance) }
            m.Stall.Tree(sprintf "g%d-" m.Instance) |> Node.mapMsg (fun () -> Msg.NoOp)
            vbox (p + "gate") 6 (verdicts |> List.map gateRow) ] }
  |> Node.withTone (
    if anyDenied then
      ToneVariant.Critical
    else
      ToneVariant.Subdued
  )

let private honestyNotes =
  [ "Each stall is a real little Fuaran app that runs live in its own scope, plus a capability manifest in the shipped tag vocabulary – its permissions worn on its sleeve, before you mount it."
    "Every guest is default-deny: a capability it declared is blocked until you grant it explicitly, and you watch exactly that one channel open. A capability it never declared is refused outright – over-asking and over-reaching are different, and the gate treats them so."
    "The composed workspace is itself an app – export its wire JSON and it is a value like any other. Curated stalls today; a public submission store is the signing-and-trust productisation step, not a claim this demo makes."
    "Discover by structure, install by mounting, trust by capability, ship by export – an app marketplace falling out of the [machine-can-see-the-UI](#/pillar/machine) substrate. No server; a composition is a value." ]

let private view (model: Model) : TreeView<Msg> =
  // The composed workspace as one wire artefact – the guests under one host box.
  let workspaceJson =
    let hostTree =
      Fuaran.box
        "bazaar-workspace"
        { Defaults.box with
            Layout = LayoutMode.Flex(Orientation.Vertical, false, None)
            Role = BoxRole.Section
            Heading = Some(TextSource.Literal "My composition")
            Children = model.Mounted |> List.map (fun m -> m.Stall.Tree(sprintf "g%d-" m.Instance)) }

    CJson.encodeNode hostTree

  let stallWall =
    Exhibit.sectionTree
      "bz-stalls"
      "The stalls"
      [ Exhibit.tilesTree "bz-stall-wall" 14.0 (stalls |> List.map stallCard) ]

  let workspace =
    Exhibit.panelTree
      "bz-workspace"
      (sprintf "Workspace – %d mounted guest(s)" (List.length model.Mounted))
      ""
      [ if List.isEmpty model.Mounted then
          Fuaran.text
            "bz-empty"
            "Mount a stall – each arrives as a sandboxed guest wearing its permissions on its sleeve."
          |> Node.withRole StyleRole.Caption
          |> Exhibit.part "bz-empty"
        else
          Exhibit.tilesTree "bz-mounts" 15.0 (model.Mounted |> List.map (mountCard model.Granted)) ]

  let export =
    if List.isEmpty model.Mounted then
      []
    else
      [ Exhibit.wireDrawerTree "bz-export" "Your composition is itself an app – export its wire JSON" workspaceJson ]

  Exhibit.frameTree
    "bz"
    "The Bazaar"
    (Exhibit.ledeTree
      "px-lede-bz"
      "Browse a marketplace of apps, mount one into your workspace, and it runs there – sandboxed, capability-gated, live. You just composed an application out of applications.")
    ([ stallWall; workspace ] @ export)
    (Exhibit.honestyMarkdownTree "px-honesty-bz" "An app composed out of apps" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, NoEffect, NoResource, TreeView<Msg>> =
  Component.plain init update (fun _ -> Map.empty) view

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.erasePlain componentSpec |> ChildBody.mapView (TreeView.map box)
