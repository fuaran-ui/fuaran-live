module Fuaran.Showcase.Testing.DrawnLabels

// ============================================================================
//  TEST-ONLY. What a reader sees of a lowered `DrawingSpec`'s text: every
//  `Shape.Label`, with the box its glyphs occupy. Shared by the probes whose
//  suites assert that a label stays inside its drawing and that no two labels
//  overlap.
//
//  The box is the one the language tier measures a label by, so a test and
//  the lowering that placed the label cannot disagree about its extent: the
//  width is `Fuaran.UI.TextMetrics.width` (the deterministic per-glyph advance
//  table, the same estimate the chart lowering and the 3D projection use), the
//  height one line of `TextMetrics.lineHeight` at the chart style's line-height
//  factor, standing on the baseline, and the anchor places the width.
// ============================================================================

open Fuaran.UI
open Fuaran.UI.Types

module Charts = Fuaran.UI.Charts

/// One drawn label and its box, in drawing (viewBox) units.
type DrawnLabel =
  { Text: string
    X: float
    Y: float
    Anchor: string
    FontSize: float
    Rotation: float
    Left: float
    Top: float
    Right: float
    Bottom: float }

let private anchorName (a: TextAnchor option) : string =
  match a with
  | Some TextAnchor.Middle -> "middle"
  | Some TextAnchor.End -> "end"
  | _ -> "start"

/// Every label of `spec`, in paint order. A group's font size and anchor reach
/// the labels inside it that do not set their own, as SVG inheritance does.
let labelsOf (spec: DrawingSpec) : DrawnLabel list =
  let lineFactor = Charts.ChartStyle.defaults.TextLineHeightFactor

  let rec walk (inherited: DrawStyle option) (shape: Shape) : DrawnLabel list =
    match shape with
    | Shape.Group(children, style) ->
      let merged =
        match inherited with
        | Some outer ->
          { style with
              FontSize = style.FontSize |> Option.orElse outer.FontSize
              TextAnchor = style.TextAnchor |> Option.orElse outer.TextAnchor }
        | None -> style

      children |> List.collect (walk (Some merged))
    | Shape.Label(x, y, text, style) ->
      let fontSize =
        style.FontSize
        |> Option.orElse (inherited |> Option.bind _.FontSize)
        |> Option.defaultValue 0.0

      let anchor =
        style.TextAnchor |> Option.orElse (inherited |> Option.bind _.TextAnchor)

      let s =
        match text with
        | TextSource.Literal s -> s
        | _ -> ""

      let w = TextMetrics.width fontSize s

      let left =
        match anchor with
        | Some TextAnchor.Middle -> x - w / 2.0
        | Some TextAnchor.End -> x - w
        | _ -> x

      [ { Text = s
          X = x
          Y = y
          Anchor = anchorName anchor
          FontSize = fontSize
          Rotation = style.Rotation |> Option.defaultValue 0.0
          Left = left
          Top = y - TextMetrics.lineHeight fontSize lineFactor
          Right = left + w
          Bottom = y } ]
    | _ -> []

  spec.Shapes |> List.collect (walk None)

/// The drawing a node carries, when it is a `Drawing`.
let drawingOf (node: Node<'msg>) : DrawingSpec option =
  match node.Kind with
  | NodeKind.Drawing spec -> Some spec
  | _ -> None

/// The flat shape the vitest suites read: the viewBox first, as
/// `viewBox<TAB>minX<TAB>minY<TAB>width<TAB>height`, then one row per label,
/// `text<TAB>x<TAB>y<TAB>anchor<TAB>fontSize<TAB>rotation<TAB>left<TAB>top<TAB>right<TAB>bottom`.
let rows (spec: DrawingSpec) : string array =
  let vb = spec.ViewBox
  let f (v: float) = string v

  [| yield String.concat "\t" [ "viewBox"; f vb.MinX; f vb.MinY; f vb.Width; f vb.Height ]
     for l in labelsOf spec do
       yield
         String.concat
           "\t"
           [ l.Text
             f l.X
             f l.Y
             l.Anchor
             f l.FontSize
             f l.Rotation
             f l.Left
             f l.Top
             f l.Right
             f l.Bottom ] |]

/// `rows` of a node's drawing; a node that is not a `Drawing` reads as no rows.
let nodeRows (node: Node<'msg>) : string array =
  match drawingOf node with
  | Some spec -> rows spec
  | None -> [||]
