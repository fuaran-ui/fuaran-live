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
//  back; each frame's column count is instead read from the rule that applies
//  at its width – the renderer's declared narrow-screen rules
//  (`narrowColumnRules`), each found in this page's stylesheets by its
//  condition and what it sets, never by its selector. The smoke gate checks
//  that each frame's real grid has the count its caption states. The frames
//  are scaled down to sit side by side; the LAYOUT is at true device width.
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

// ─── the declared rules, found in the page's stylesheets ─────────────────────

/// One of the renderer's declared narrow-screen column rules, as
/// `@fuaran-ui/renderer` exports them (`narrowColumnRules`, read from its
/// React-free subpath so this page does not load the TypeScript renderer).
type NarrowColumnRule =
  /// `grid` or `masonry`.
  abstract layout: string
  /// The media condition, as the stylesheet serialises it.
  abstract media: string
  /// The widest viewport, in px, at which it applies.
  abstract maxWidth: int
  /// The property it sets, and the value.
  abstract property: string
  abstract value: string
  abstract important: bool
  /// The columns it lays out, and the smallest authored count it acts on.
  abstract columns: int
  abstract fromCount: int

[<Import("narrowColumnRules", "@fuaran-ui/renderer/narrow-column-rules")>]
let private declaredRules: NarrowColumnRule[] = jsNative

/// One style rule under an `@media` condition in the page's stylesheets, as the
/// browser serialises it: the condition, the rule's text, and its declarations
/// (property, value, important).
type SheetRule = string * string * (string * string * bool)[]

/// A declared rule that applies to this tree's grid, with the text of the rule
/// that carries it in this page's stylesheets (`None` when no stylesheet does).
type GridRule =
  {
    /// The rule's media condition, e.g. `(max-width: 768px)`.
    Media: string
    /// The widest viewport, in px, at which it applies.
    MaxWidth: int
    /// The columns it lays out.
    Columns: int
    /// The shipped rule, as this page's stylesheets serialise it.
    CssText: string option
  }

let private squash (v: string) =
  String.Join(" ", v.Split([| ' '; '\n'; '\t' |], StringSplitOptions.RemoveEmptyEntries))

/// The declared grid rules that act on this tree's grid (a count grid of
/// `authoredCols`), each found in `sheet` by its condition and what it sets –
/// never by its selector, which the renderer is free to rewrite.
let gridRules (declared: NarrowColumnRule[]) (sheet: SheetRule[]) : GridRule[] =
  declared
  |> Array.filter (fun d -> d.layout = "grid" && d.fromCount <= authoredCols)
  |> Array.map (fun d ->
    let carries (media: string, _, decls: (string * string * bool)[]) =
      media = d.media
      && decls
         |> Array.exists (fun (p, v, imp) -> p = d.property && squash v = squash d.value && imp = d.important)

    { Media = d.media
      MaxWidth = d.maxWidth
      Columns = d.columns
      CssText =
        sheet
        |> Array.tryFind carries
        |> Option.map (fun (media, text, _) -> "@media " + media + " {\n  " + text + "\n}") })

/// The rule that decides the columns at `width` – the narrowest shipped rule
/// whose condition holds – or `None` when the tree's own inline template stands.
/// A declared rule no stylesheet on this page carries lays nothing out.
let ruleAt (width: int) (rules: GridRule[]) : GridRule option =
  rules
  |> Array.filter (fun r -> r.CssText.IsSome && width <= r.MaxWidth)
  |> Array.sortBy (fun r -> r.MaxWidth)
  |> Array.tryHead

/// The column count at `width`: the deciding rule's, else the authored intent.
let columnsAt (width: int) (rules: GridRule[]) : int =
  match ruleAt width rules with
  | Some r -> r.Columns
  | None -> authoredCols

// ─── Model, messages, effects ────────────────────────────────────────────────

type private Model =
  { Document: string option
    Rules: GridRule[] option }

[<RequireQualifiedAccess>]
type private Msg = Read of doc: string * rules: GridRule[]

[<RequireQualifiedAccess>]
type private RwEffect =
  /// Read the painted source render's markup, the shipped CSS and the style
  /// rules under every `@media` condition.
  | ReadShipped

/// Serialise the shipped rules the tree needs – every rule that mentions a
/// `fuaran` class/token, plus `:root` custom properties and `@media` (the
/// shipped responsive breakpoints), copied VERBATIM from the live stylesheets –
/// and every style rule under an `@media` condition, with its declarations.
/// A sealed frame's origin is opaque, so it is refused any font it would fetch:
/// each `@font-face` whose face the page itself has loaded (the source render is
/// the same tree) is carried into the frame inline, as a `data:` URL, and the
/// others are left out. Waits until the source render has painted.
[<Emit("""(function(cb){
  var find=function(){return document.querySelector("[data-fuaran-node-id='rw-source']");};
  var faceKey=function(family,style,weight,range){
    return [String(family||'').replace(/["']/g,'').trim(), style||'normal', weight||'normal', String(range||'U+0-10FFFF').replace(/\s+/g,'').toUpperCase()].join('|');
  };
  var dataUrl=function(url){
    return fetch(url).then(function(r){ return r.ok ? r.blob() : null; }).then(function(b){
      return b ? new Promise(function(res){ var fr=new FileReader(); fr.onload=function(){ res(String(fr.result)); }; fr.onerror=function(){ res(null); }; fr.readAsDataURL(b); }) : null;
    }).catch(function(){ return null; });
  };
  var read=function(el){
    var loaded={};
    document.fonts.forEach(function(f){ if(f.status==='loaded') loaded[faceKey(f.family,f.style,f.weight,f.unicodeRange)]=true; });
    var css=[], fonts=[], sheet=[];
    var walk=function(rs, media){
      for (var j=0;j<rs.length;j++){
        var r=rs[j];
        if(r.media && r.cssRules){ walk(r.cssRules, r.media.mediaText); }
        else if(r.selectorText){
          if(media && r.style){
            var decls=[];
            for (var k=0;k<r.style.length;k++){ var p=r.style.item(k); decls.push([p, r.style.getPropertyValue(p), r.style.getPropertyPriority(p)==='important']); }
            sheet.push([media, r.cssText, decls]);
          }
        }
        else if(r.cssRules){ walk(r.cssRules, media); }
      }
    };
    for (var i=0;i<document.styleSheets.length;i++){
      var ss=document.styleSheets[i], rs; try { rs=ss.cssRules; } catch(e){ continue; }
      if(!rs) continue;
      walk(rs, '');
      for (var j=0;j<rs.length;j++){
        var r=rs[j], t=r.cssText;
        if(!t) continue;
        if(typeof CSSFontFaceRule!=='undefined' && r instanceof CSSFontFaceRule){
          var st=r.style, src=st.getPropertyValue('src'), urls=src.match(/url\(/g), m=/url\((['"]?)([^'")]+)\1\)/.exec(src);
          if(!m || !urls || urls.length!==1 || t.indexOf(m[0])<0) continue;
          if(m[2].indexOf('data:')===0){ css.push(t); continue; }
          if(loaded[faceKey(st.getPropertyValue('font-family'),st.getPropertyValue('font-style'),st.getPropertyValue('font-weight'),st.getPropertyValue('unicode-range'))])
            fonts.push([t, m[0], new URL(m[2], ss.href||document.baseURI).href]);
          continue;
        }
        if(t.indexOf('fuaran')>=0 || t.indexOf(':root')>=0 || t.indexOf('@media')>=0){ css.push(t); }
      }
    }
    var root='';
    ['data-theme','class'].forEach(function(n){
      var v=document.documentElement.getAttribute(n);
      if(v && /^[\w -]+$/.test(v)) root+=' '+n+'="'+v+'"';
    });
    Promise.all(fonts.map(function(f){ return dataUrl(f[2]).then(function(d){ return d ? f[0].replace(f[1], 'url("'+d+'")') : ''; }); }))
      .then(function(faces){ cb([el?el.innerHTML:'', faces.concat(css).join('\n'), sheet, root]); });
  };
  var tick=function(left){ var el=find(); if(el||left<=0){ requestAnimationFrame(function(){ document.fonts.ready.then(function(){ read(el); }); }); } else { requestAnimationFrame(function(){ tick(left-1); }); } };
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
              let sheet: SheetRule[] = unbox parts[2]
              let root: string = unbox parts[3]
              let rules = gridRules declaredRules sheet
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

let private frameNode (rules: GridRule[] option) (doc: string) (name: string, width: int) : Node<Msg> =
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
        ("/* the renderer's declared narrow-screen rules for this grid, as this page's stylesheets carry them – you author none of this */\n"
         + (rules
            |> Array.map (fun r ->
              r.CssText
              |> Option.defaultValue (
                sprintf "/* declared, but in none of this page's stylesheets: @media %s */" r.Media
              ))
            |> String.concat "\n"))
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
      "The frames are sealed: `sandbox=\"\"` grants nothing, so no script runs in them and their origin is opaque, and the page cannot read them back. Each column count is therefore read from the rule that applies at that width – the renderer declares its narrow-screen rules as data (`narrowColumnRules` in `@fuaran-ui/renderer`), each is found in this page's stylesheets by its condition and what it sets, and the narrowest that holds at the frame's width decides – and the site's smoke gate checks that each frame's real grid lays out the count its caption states. An opaque origin is also refused any font it would fetch, so the faces the page has loaded travel into each frame inline."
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
