module Fuaran.Showcase.Responsive

// ============================================================================
//  Every Screen – one tree, phone / tablet / desktop, zero media queries.
//  Pillar: "intent, not implementation".
//
//  You author ONE tree: a dashboard whose grid declares `Cols = 3` – an intent,
//  not a breakpoint. You write no `@media` rule. The shipped `Fuaran.UI.Renderer`
//  reference CSS carries the responsive behaviour, overriding the author's
//  inline `repeat(3, 1fr)` at narrow widths. The wire JSON is identical at every
//  width – it holds the intent; the renderer holds the breakpoints.
//
//  The three frames are the renderer's inline-document `Embed` at genuine
//  device viewport widths (375 / 768 / 1280): a frame's document sees its own
//  width as the viewport, so the shipped media queries fire per frame – the
//  actual renderer reacting, not a re-implementation. The frames are sealed
//  (`sandbox=""`: no scripts, an opaque origin), so the page cannot read them
//  back; each frame's column count is instead read from the shipped rule that
//  applies at its width – the live `@media` rules for `.fuaran-layout-grid`,
//  read from this page's stylesheets by a command and evaluated here. The
//  smoke gate checks that each frame's real grid has the count its caption
//  states. The frames are scaled down to sit side by side; the LAYOUT is at true
//  device width.
// ============================================================================

open System
open Fable.Core
open Fable.Core.JsInterop
open Fuaran.UI
open Fuaran.UI.Types
open Fuaran.UI.OpStream.Abstractions
open Fuaran.MVU
open Fuaran.UI.MVU

module CJson = Fuaran.UI.OpStream.Abstractions.CanonicalJson

// ─── the one authored tree (Cols = 3 – an intent, not a breakpoint) ──────────

/// The columns the tree declares: the renderer writes them inline, and they
/// hold wherever no shipped rule overrides them.
let private authoredCols = 3

let private metricNode (id: string) (label: string) (value: float) (tone: ToneVariant) : Node<'msg> =
  Fuaran.metric
    id
    { Defaults.metric with
        Label = TextSource.Literal label
        Value = Binding.Static(Some value) }
  |> Node.withTone tone

let private tree<'msg> : Node<'msg> =
  Fuaran.box
    "rw-root"
    { Defaults.box with
        Layout = LayoutMode.Flex(Orientation.Vertical, false, Some 16)
        Role = BoxRole.Section
        Heading = Some(TextSource.Literal "Team dashboard")
        Children =
          [ Fuaran.gridLayout
              "rw-grid"
              { Defaults.gridLayout with
                  Cols = authoredCols
                  Children =
                    [ metricNode "rw-m0" "Revenue" 128000.0 ToneVariant.Brand
                      metricNode "rw-m1" "Orders" 1318.0 ToneVariant.Default
                      metricNode "rw-m2" "Margin %" 58.0 ToneVariant.Success
                      metricNode "rw-m3" "Refunds" 42.0 ToneVariant.Warning
                      metricNode "rw-m4" "New users" 904.0 ToneVariant.Default
                      metricNode "rw-m5" "Churn %" 3.1 ToneVariant.Critical ] } ] }

let private treeWire: string = CJson.encodeNode (tree: Node<unit>)

/// The three device frames: a name and the viewport width the frame lays out at.
let private devices = [ "Phone", 375; "Tablet", 768; "Desktop", 1280 ]

// ─── the shipped rules, and their evaluation at a width ─────────────────────

/// One shipped `@media` rule that sets `.fuaran-layout-grid`'s columns, as read
/// from the page's stylesheets.
type GridRule =
  {
    /// The rule's media condition, e.g. `(max-width: 768px)`.
    Media: string
    /// Its `grid-template-columns` value.
    Columns: string
    /// Whether it is `!important` – only then does it beat the inline template.
    Important: bool
    /// The rule as the stylesheet serialises it.
    CssText: string
  }

/// Whether one media condition holds at a viewport `width`. Reads `min-width`
/// and `max-width` in px joined by `and`; anything else does not hold, so a
/// condition this page cannot read never claims a frame.
let mediaHolds (width: int) (media: string) : bool =
  let feature (part: string) =
    let p = part.Trim().TrimStart('(').TrimEnd(')').Split(':')

    if p.Length <> 2 || not (p[1].Trim().EndsWith "px") then
      None
    else
      match Double.TryParse(p[1].Trim().Replace("px", "")) with
      | true, px ->
        match p[0].Trim() with
        | "max-width" -> Some(float width <= px)
        | "min-width" -> Some(float width >= px)
        | _ -> None
      | _ -> None

  let parts = media.Split([| " and " |], StringSplitOptions.None)

  parts.Length > 0 && parts |> Array.forall (fun part -> feature part = Some true)

/// The number of tracks a `grid-template-columns` value lays out:
/// `repeat(n, …)` is n, otherwise the top-level tracks are counted.
let trackCount (columns: string) : int =
  let v = columns.Trim()

  if v.StartsWith "repeat(" then
    let first = v.Substring(7).Split(',')

    match Int32.TryParse(first[0].Trim()) with
    | true, n -> n
    | _ -> 0
  else
    let mutable depth = 0
    let mutable count = 0
    let mutable inTrack = false

    for c in v do
      match c with
      | '(' -> depth <- depth + 1
      | ')' -> depth <- depth - 1
      | ' ' when depth = 0 -> inTrack <- false
      | _ ->
        if not inTrack then
          count <- count + 1
          inTrack <- true

    count

/// The rule that decides the columns at `width` – the LAST important rule whose
/// condition holds (same selector, so source order breaks the tie) – or `None`
/// when the tree's own inline template stands.
let ruleAt (width: int) (rules: GridRule list) : GridRule option =
  rules
  |> List.filter (fun r -> r.Important && mediaHolds width r.Media)
  |> List.tryLast

/// The column count at `width`: the deciding rule's, else the authored intent.
let columnsAt (width: int) (rules: GridRule list) : int =
  match ruleAt width rules with
  | Some r -> trackCount r.Columns
  | None -> authoredCols

// ─── Model, messages, effects ────────────────────────────────────────────────

type private Model =
  { Document: string option
    Rules: GridRule list option }

[<RequireQualifiedAccess>]
type private Msg = Read of doc: string * rules: GridRule list

[<RequireQualifiedAccess>]
type private RwEffect =
  /// Read the painted source render's markup, the shipped CSS and the grid's
  /// `@media` rules.
  | ReadShipped

/// Serialise the shipped rules the tree needs – every rule that mentions a
/// `fuaran` class/token, plus `:root` custom properties, `@media` (the shipped
/// responsive breakpoints), and `@font-face`, copied VERBATIM from the live
/// stylesheets – and the `@media` rules that set `.fuaran-layout-grid`'s
/// columns. Waits until the source render has painted.
[<Emit("""(function(cb){
  var find=function(){return document.querySelector("[data-fuaran-node-id='rw-source']");};
  var read=function(el){
    var css='', rules=[];
    // The tree's grid as the renderer emits it (a count grid: neither declared nor single), so a
    // breakpoint rule counts exactly when it selects that grid (Phase 3206's rules exclude the others).
    var grid=document.createElement('div'); grid.className='fuaran-layout-grid';
    for (var i=0;i<document.styleSheets.length;i++){
      var rs; try { rs=document.styleSheets[i].cssRules; } catch(e){ continue; }
      if(!rs) continue;
      for (var j=0;j<rs.length;j++){
        var r=rs[j], t=r.cssText;
        if(!t) continue;
        if(t.indexOf('fuaran')>=0 || t.indexOf(':root')>=0 || t.indexOf('@media')>=0 || t.indexOf('@font-face')>=0){ css+=t+'\n'; }
        if(r.media && r.cssRules){
          for (var k=0;k<r.cssRules.length;k++){
            var s=r.cssRules[k];
            if(s.selectorText && s.selectorText.indexOf('.fuaran-layout-grid')===0 && grid.matches(s.selectorText) && s.style && s.style.getPropertyValue('grid-template-columns')){
              rules.push([r.media.mediaText, s.style.getPropertyValue('grid-template-columns'), s.style.getPropertyPriority('grid-template-columns')==='important', t]);
            }
          }
        }
      }
    }
    var root='';
    ['data-theme','class'].forEach(function(n){
      var v=document.documentElement.getAttribute(n);
      if(v && /^[\w -]+$/.test(v)) root+=' '+n+'="'+v+'"';
    });
    cb([el?el.innerHTML:'', css, rules, root]);
  };
  var tick=function(left){ var el=find(); if(el||left<=0){ requestAnimationFrame(function(){ read(el); }); } else { requestAnimationFrame(function(){ tick(left-1); }); } };
  requestAnimationFrame(function(){ tick(120); });
})($0)""")>]
let private readShipped (onRead: obj -> unit) : unit = jsNative

/// The sealed document. `root` is the page's own theme marker: the stylesheets
/// choose the light or the dark values by it, and the document has its own root.
let private documentOf (root: string) (css: string) (html: string) : string =
  "<!doctype html><html"
  + root
  + "><head><style>"
  + css
  + " html,body{margin:0} body{padding:14px;background:var(--fuaran-color-surface,#fbfbfd)}</style></head><body>"
  + html
  + "</body></html>"

let private handle (eff: RwEffect) : Handled<Msg> =
  match eff with
  | RwEffect.ReadShipped ->
    { Invocation =
        { Kind = "every-screen/read-shipped"
          Args = None
          Destination = Local }
      Perform =
        fun _ ->
          Reply(fun deliver ->
            readShipped (fun r ->
              let parts: obj[] = unbox r
              let html: string = unbox parts[0]
              let css: string = unbox parts[1]
              let root: string = unbox parts[3]

              let rules =
                (unbox<obj[][]> parts[2])
                |> Array.map (fun x ->
                  { Media = unbox x[0]
                    Columns = unbox x[1]
                    Important = unbox x[2]
                    CssText = unbox x[3] })
                |> List.ofArray

              deliver "read" (Msg.Read((if html = "" then "" else documentOf root css html), rules)))) }

let private init (_flags: string) : Model * Step<Msg, RwEffect> list =
  { Document = None; Rules = None }, [ Do RwEffect.ReadShipped ]

let private update (_stamp: Stamp) (msg: Msg) (model: Model) : Model * Step<Msg, RwEffect> list =
  match msg with
  | Msg.Read(doc, rules) ->
    { Document = (if doc = "" then None else Some doc)
      Rules = Some rules },
    []

// ─── the view ────────────────────────────────────────────────────────────────

let private caption (id: string) (text: string) : Node<Msg> =
  Fuaran.text id text |> Node.withRole StyleRole.Caption

let private plural (n: int) = if n = 1 then "" else "s"

let private frameNode (rules: GridRule list option) (doc: string) (name: string, width: int) : Node<Msg> =
  let count =
    match rules with
    | None -> "reading the shipped rules…"
    | Some rs ->
      let n = columnsAt width rs

      match ruleAt width rs with
      | Some r -> sprintf "%d column%s – the shipped rule @media %s" n (plural n) r.Media
      | None -> sprintf "%d column%s – the tree's own Cols = %d; no shipped rule applies" n (plural n) authoredCols

  Fuaran.box
    (sprintf "rw-frame-%d" width)
    { Defaults.box with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 8)
        Role = BoxRole.Group
        Children =
          [ Fuaran.text (sprintf "rw-name-%d" width) (sprintf "%s · %dpx" name width)
            |> Node.withEmphasis Emphasis.Loud
            caption (sprintf "rw-cols-%d" width) count
            Fuaran.box
              (sprintf "rw-screen-%d" width)
              { Defaults.box with
                  Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
                  Role = BoxRole.Group
                  Children =
                    [ Fuaran.embedHtml (sprintf "rw-embed-%d" width) doc (sprintf "The dashboard at %dpx" width) ] } ] }

let private view (model: Model) : TreeView<Msg> =
  let frames =
    match model.Document with
    | None -> caption "rw-loading" "Rendering the tree at three widths…"
    | Some doc ->
      Fuaran.box
        "rw-frames"
        { Defaults.box with
            Layout = BoxLayout.Flex(Orientation.Horizontal, true, Some 20)
            Role = BoxRole.Group
            Children = devices |> List.map (frameNode model.Rules doc) }

  // The off-screen render – the source of the frames' markup (width-independent).
  let source =
    Fuaran.box
      "rw-source"
      { Defaults.box with
          Layout = BoxLayout.Flex(Orientation.Vertical, false, None)
          Role = BoxRole.Group
          Children = [ tree ] }
    |> Node.withExtraAttribute "aria-hidden" "true"

  let shipped =
    match model.Rules with
    | None -> caption "rw-css-wait" "Reading the shipped rules from this page's stylesheets…"
    | Some rules ->
      Fuaran.codeBlock
        "rw-css"
        "css"
        ("/* read from this page's stylesheets – shipped by the renderer; you author none of this */\n"
         + (rules |> List.map (fun r -> r.CssText) |> String.concat "\n"))
      |> Exhibit.part "code-light"

  let notWritten =
    Exhibit.panelTree "rw-notwritten" "The media queries you didn't write" "Shipped by the renderer." [ shipped ]

  let wire =
    Exhibit.panelTree
      "rw-wire"
      "The wire"
      "It is the same at every width."
      [ Exhibit.wireDrawerTree "rw-wire-json" "Show the wire – one artefact behind all three frames" treeWire ]

  let honestyNotes =
    [ "The three frames are the renderer's inline-document frame at genuine device viewport widths (375 / 768 / 1280). A frame's document sees its own width as the viewport, so the shipped responsive CSS fires per frame – this is the actual renderer reacting, not a re-implementation."
      "The frames are sealed: `sandbox=\"\"` grants nothing, so no script runs in them and their origin is opaque, and the page cannot read them back. Each column count is therefore read from the shipped rule that applies at that width – the live `@media` rules for the grid, read from this page's stylesheets and evaluated at the frame's width – and the site's smoke gate checks that each frame's real grid lays out the count its caption states."
      "You authored one tree with a grid that declares Cols = 3 – an intent, not a breakpoint. You wrote zero media queries. The renderer ships the breakpoint rules shown above; the wire JSON carries only the intent, so it is byte-identical at every width."
      "The frames are scaled down so they sit side by side, but each lays out at its true device width – the fold from three columns to one is the shipped renderer's, decided by each frame's own viewport."
      "Declare the shape; the substrate resolves the CSS. This is the [intent-not-implementation](#/pillar/intent) thesis, applied to responsive layout." ]

  Exhibit.frameTree
    "rw"
    "Every Screen"
    (Exhibit.ledeTree
      "px-lede-rw"
      "One tree at phone, tablet, and desktop widths – reflowing itself from three columns to one, with not a single media query written. You declare the grid; the renderer decides the breakpoints.")
    [ frames
      source
      Fuaran.gridLayoutTemplated
        "rw-grid2"
        "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))"
        { Defaults.gridLayout<Msg> with
            Children = [ notWritten; wire ] } ]
    (Exhibit.honestyMarkdownTree "px-honesty-rw" "How honest is this?" honestyNotes)
  |> TreeView.ofTree

let private componentSpec: Component<string, Model, Msg, RwEffect, NoResource, TreeView<Msg>> =
  { Init = init
    Update = update
    Resources = fun _ -> Map.empty
    View = view }

/// Lazy-linked child body erased at the module's concrete types.
let childBody: ChildBody<string, TreeView<obj>> =
  ChildBody.eraseEffects handle componentSpec
  |> ChildBody.mapView (TreeView.map box)
