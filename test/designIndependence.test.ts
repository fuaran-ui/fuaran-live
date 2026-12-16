// Phase 3189 – design independence, measured: a restyle changes how the gallery
// looks and nothing it is.
//
// The page lives in app/showcase/DesignIndependence.fs and its headless surface in
// app/showcase/testing/DesignIndependenceProbes.fs. The probes drive the page's own
// init, update and view, and hand it designs built exactly as the Design Studio
// builds them: a preset, a reading face and a separation policy, compiled by the
// Studio's compiler and composed into a page theme by the drawer's own `compose`.
//
// The specimens are the Drag the Points page (D dragged across the circle, so the
// side test flips) and the Rosetta page (a metric edited, a host tab selected).
// Over three design swaps, at each state, this asserts:
//   1. the two pages' canonical wire (the Drawing included) hashes the same under
//      every design, and changes only when the state does;
//   2. the specimens' state hashes the same under every design, and a replay of the
//      moves from the start reaches it;
//   3. the recipe and resolved-theme hashes move with the design, the same design
//      gives the same hashes every time, and each design is its own theme;
//   4. no design's palettes put text below WCAG AA on its own ground, its chart
//      palette is clean, and nothing here reaches the network.
// The live page's painted contrast and its resource list are read in a browser
// by the showcase smoke (gates/smoke/showcase.spec.ts).
//
// Requires `pnpm run fable:app` to have produced app/showcase/output/.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

// Fable-generated JS – no .d.ts; vitest runs it via esbuild (no typecheck).
// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/DesignIndependenceProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type Design = unknown;
type Page = unknown;

// Three swaps away from the house look, each moving the preset, the reading face
// and the separation policy at once.
const swaps: [family: string, separation: string][] = [
  ['inter', 'Rules'],
  ['source-serif-4', 'Elevation'],
  ['space-grotesk', 'Borders'],
];

const presetIds = (): string[] => Array.from(P.diPresetIds() as string[]);

// Compiling a design is the slow step: build each one once, and compile afresh
// only where a test is about compiling.
const compileSwaps = (): Design[] => {
  const ids = presetIds();
  return swaps.map(([family, separation], i) =>
    P.diDesign(ids[(i + 1) % ids.length], family, separation),
  );
};
const compileHouse = (): Design => P.diDesign(presetIds()[0], 'ibm-plex-sans', 'Whitespace');

let cached: { house: Design; swaps: Design[] } | undefined;
const built = () => (cached ??= { house: compileHouse(), swaps: compileSwaps() });
const house = (): Design => built().house;
const designs = (): Design[] => built().swaps;

const projections = (page: Page) => ({
  wire: P.diWireHash(page) as string,
  state: P.diStateHash(page) as string,
});

let fetchSpy: ReturnType<typeof vi.fn>;

beforeEach(() => {
  fetchSpy = vi.fn(() => Promise.reject(new Error('no network in this test')));
  vi.stubGlobal('fetch', fetchSpy);
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe('design independence: the trees and the state do not move with the design', () => {
  it('drives both specimens through their moves under three design swaps', () => {
    let page: Page = P.diApply(P.diMount(), house());

    // Three swaps away from the house look and back, with each design's own hashes.
    const sequence = [...designs(), house()].map(
      (d) => [d, [P.diRecipeHash(d), P.diResolvedHash(d)]] as const,
    );

    // The states the specimens pass through. The first and the last are taken
    // under all three swaps and the way back; each one between under the design
    // its move was made in and the next swap (measuring is the costly step).
    const states: { wire: string; state: string; wires: string[] }[] = [];

    // The page measures every design it is handed; read back its own row each time.
    const measureUnder = (designsHere: typeof sequence) => {
      const at = projections(page);
      const wires = [P.diGeometryWire(page) as string, P.diRosettaWire(page) as string];
      // The row the move itself added, in the design already applied.
      const [moveWire, moveState] = Array.from(P.diLastRow(page) as string[]);
      expect({ wire: moveWire, state: moveState }).toEqual(at);
      for (const [d, hashes] of designsHere) {
        page = P.diApply(page, d);
        const [wire, state, recipe, resolved] = Array.from(P.diLastRow(page) as string[]);
        // 1 and 2: the same tree and the same state, whatever the design.
        expect({ wire, state }).toEqual(at);
        // 3: the row carries this design's own hashes.
        expect([recipe, resolved]).toEqual(hashes);
      }
      states.push({ ...at, wires });
    };

    measureUnder(sequence);
    expect(P.diSide(page)).toBe('inside');

    // Drag D out across the circle: the side test flips, and the figure's tree moves.
    page = P.diDragD(page, 54, 1);
    expect(P.diSide(page)).toBe('outside');
    measureUnder(sequence.slice(0, 1));

    // Rosetta: edit a metric, then select the next host tab.
    page = P.diNudgeValueA(page);
    measureUnder(sequence.slice(1, 2));
    page = P.diNextTab(page);
    measureUnder(sequence);

    // Every move changed the state and the tree; no design did.
    expect(new Set(states.map((s) => s.state)).size).toBe(states.length);
    expect(new Set(states.map((s) => s.wire)).size).toBe(states.length);
    // The drag moved the Drawing, and only the geometry page's tree.
    expect(states[1]?.wires[0]).not.toBe(states[0]?.wires[0]);
    expect(states[1]?.wires[1]).toBe(states[0]?.wires[1]);
    // The metric edit moved only the Rosetta page's tree.
    expect(states[2]?.wires[0]).toBe(states[1]?.wires[0]);
    expect(states[2]?.wires[1]).not.toBe(states[1]?.wires[1]);

    // The page's own verdicts over every row it measured: one tree per state, one
    // theme per recipe, every replay at the state it replayed.
    expect(P.diRowCount(page)).toBe(1 + 4 + 2 + 2 + 5);
    expect(Array.from(P.diVerdicts(page) as boolean[])).toEqual([true, true, true]);
    expect(fetchSpy).not.toHaveBeenCalled();
  }, 120_000); // each measured row hashes two whole page trees

  it('carries the Drawing in the measured wire, so a restyle reaching it would show', () => {
    const page = P.diMount();
    const wire = P.diGeometryWire(page) as string;
    expect(wire).toContain('"Drawing"');
    // Its paint is theme tokens, not colours: the design reaches it only through CSS.
    expect(wire).toContain('var(--fuaran-');
    expect(wire).not.toMatch(/#[0-9a-fA-F]{6}\b/);
  });
});

describe('design independence: the design hashes move, deterministically', () => {
  it('gives each design its own recipe and resolved-theme hash', () => {
    const all = [house(), ...designs()];
    const recipes = all.map((d) => P.diRecipeHash(d) as string);
    const resolved = all.map((d) => P.diResolvedHash(d) as string);
    expect(new Set(recipes).size).toBe(all.length);
    expect(new Set(resolved).size).toBe(all.length);
    for (const h of [...recipes, ...resolved]) expect(h).toMatch(/^[0-9a-f]{64}$/);
  });

  it('gives the same design the same hashes every time it is compiled', () => {
    const first = [house(), ...designs()];
    const again = [compileHouse(), ...compileSwaps()];
    expect(again.map((d) => P.diRecipeHash(d))).toEqual(first.map((d) => P.diRecipeHash(d)));
    expect(again.map((d) => P.diResolvedHash(d))).toEqual(first.map((d) => P.diResolvedHash(d)));
  });

  it('moves the resolved theme for a face change alone and for a separation change alone', () => {
    const id = presetIds()[0];
    const base = P.diResolvedHash(P.diDesign(id, 'ibm-plex-sans', 'Whitespace'));
    expect(P.diResolvedHash(P.diDesign(id, 'inter', 'Whitespace'))).not.toBe(base);
    expect(P.diResolvedHash(P.diDesign(id, 'ibm-plex-sans', 'Borders'))).not.toBe(base);
  });

  it('moves the page that reports them, and only by the design it reports', () => {
    const mounted = P.diMount();
    const a = P.diApply(mounted, house());
    const b = P.diApply(mounted, designs()[0]);
    expect(P.diPageWire(a)).not.toBe(P.diPageWire(b));
    expect(projections(a)).toEqual(projections(b));
  });
});

describe('design independence: every design stays readable and local', () => {
  it('puts no text below WCAG AA on its own ground, light or dark, in any swap', () => {
    for (const d of [house(), ...designs()]) {
      expect(Array.from(P.diContrastBreaches(d) as string[])).toEqual([]);
    }
  });

  it('passes the chart palette check in every swap', () => {
    for (const d of [house(), ...designs()]) {
      expect(Array.from(P.diPaletteFindings(d) as string[])).toEqual([]);
    }
  });

  it('reaches nothing off the page', () => {
    const src = readFileSync(join(repoRoot, 'app/showcase/DesignIndependence.fs'), 'utf8');
    expect(src).not.toMatch(/\bfetch\s*\(/);
    expect(src).not.toMatch(/https?:\/\//);
    expect(src).not.toMatch(/XMLHttpRequest|WebSocket|EventSource/);
  });
});
