module Fuaran.Showcase.ExhibitPatterns

// ============================================================================
//  Six composition patterns for an exhibit's body (Phase 3189).
//
//  Each is a pure `Fuaran.UI` tree over the language's landmarks: a framed
//  region is a `BoxRole.Section`, a margin column is a `BoxRole.Aside`, and a
//  ledger's entries are parted by `Divider`s. None of them names a colour, a
//  face or a size, and none sets an appearance: a section and an aside are
//  left at `Appearance.Auto`, so the stylesheet's separation policy (the
//  `--fuaran-section-auto-*` and `--fuaran-aside-auto-rule-start` custom
//  properties a theme sets) draws them, and a restyle changes how they are
//  separated without touching the tree.
//
//  Columns are a `BoxLayout.Grid` with a track template. The stylesheet folds
//  every grid to one column below 640 px; the gallery's `tiles` rule lets a
//  column shrink below its content's width, so a wide table scrolls inside its
//  column instead of pushing the page sideways.
//
//  The patterns, by what an exhibit is doing:
//    interactiveWorkbench  a stage you act on, with its controls beside it
//    scientificInstrument  an instrument, with its readouts beside it
//    technicalAtlas        one wide plate, with its legend in columns under it
//    comparativePlate      like things side by side, in equal columns
//    evidenceLedger        entries read in order, each parted by a rule
//    editorialEssay        running argument, with marginal notes
// ============================================================================

open System
open Fuaran.UI
open Fuaran.UI.Types

let private columns (id: string) (template: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Grid(1, Some template, Some 20)
        Role = BoxRole.Group
        Children = children }
  |> Exhibit.part "tiles"

let private withNote (id: string) (note: string) (children: Node<'msg> list) : Node<'msg> list =
  if String.IsNullOrWhiteSpace note then
    children
  else
    (Fuaran.markdown (id + "-note") note |> Exhibit.part "note") :: children

/// A framed region of an exhibit: a `BoxRole.Section` whose frame is the
/// separation policy's, with a quiet note under its title (an empty title draws
/// none). The landmark form of `Exhibit.panelTree`, which draws a fixed outlined
/// card instead.
let region (id: string) (title: string) (note: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Section
        Heading =
          if String.IsNullOrWhiteSpace title then
            None
          else
            Some(TextSource.Literal title)
        Children = withNote id note children }
  |> Exhibit.part "panel"

/// A margin column: a `BoxRole.Aside` holding unframed parts, set off from the
/// region beside it by the separation policy's leading rule.
let margin (id: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Aside
        Children = children }
  |> Exhibit.part "margin"

/// A stage you act on, with its controls in a margin beside it: three parts of
/// the width to the stage, two to the bench.
let interactiveWorkbench (id: string) (stage: Node<'msg>) (bench: Node<'msg> list) : Node<'msg> =
  columns id "minmax(0, 3fr) minmax(0, 2fr)" [ stage; margin (id + "-bench") bench ]

/// An instrument with its readouts beside it: two parts of the width to the
/// instrument, one to the readouts.
let scientificInstrument (id: string) (instrument: Node<'msg>) (readouts: Node<'msg> list) : Node<'msg> =
  columns id "minmax(0, 2fr) minmax(0, 1fr)" [ instrument; margin (id + "-readouts") readouts ]

/// One plate across the full width, with its legend under it in as many equal
/// columns as fit.
let technicalAtlas (id: string) (plate: Node<'msg>) (legend: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 20)
        Role = BoxRole.Group
        Children =
          [ plate
            columns (id + "-legend") "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))" legend ] }

/// Like things side by side, in equal columns: as many as fit at 22 rem each.
let comparativePlate (id: string) (plates: Node<'msg> list) : Node<'msg> =
  columns id "repeat(auto-fit, minmax(min(100%, 22rem), 1fr))" plates

/// One entry of a ledger: its parts in a column, untitled.
let entry (id: string) (children: Node<'msg> list) : Node<'msg> =
  Fuaran.box
    id
    { Defaults.box<'msg> with
        Layout = BoxLayout.Flex(Orientation.Vertical, false, Some 12)
        Role = BoxRole.Group
        Children = children }

/// Entries read in order inside one titled region, each parted from the next
/// by a `Divider`.
let evidenceLedger (id: string) (title: string) (note: string) (entries: Node<'msg> list) : Node<'msg> =
  let ruled =
    entries
    |> List.mapi (fun i entry ->
      if i = 0 then
        [ entry ]
      else
        [ Fuaran.divider (sprintf "%s-rule-%d" id i); entry ])
    |> List.concat

  region id title note ruled

/// Running argument with marginal notes beside it: two parts of the width to
/// the argument, one to the notes.
let editorialEssay (id: string) (essay: Node<'msg>) (marginalia: Node<'msg> list) : Node<'msg> =
  columns id "minmax(0, 2fr) minmax(0, 1fr)" [ essay; margin (id + "-margin") marginalia ]
