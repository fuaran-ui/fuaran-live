// Phase 2761 – the curve you can drag, exercised headlessly over the Fable output.
//
// The page lives in app/showcase/DragTheCurve.fs and its headless surface in
// app/showcase/testing/DragTheCurveProbes.fs. A Curve control's knot list is
// the value a pipeline reads through a named parameter (InterpolateParam).
//
// Four legs, one per acceptance line:
//   1. The pipeline reads the knots by name: no knot list is written into it,
//      and the control's value and the parameter are one binding.
//   2. The value at each knot is exact: the pipeline read at each knot's own x
//      equals the knot's y, under every method and over knot lists chosen to
//      break an approximate evaluator. The beds re-score from the knots, and the
//      linear and step scores are recomputed here independently.
//   3. An out-of-order move is refused: the knot rule names it in its own words,
//      the pipeline handed that list refuses it with the same words, and the
//      control's clamp never writes a list the rule refuses.
//   4. The publication-boundary sweep over the files this phase added.
//
// Requires `pnpm run fable:app` to have produced app/showcase/output/.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// Fable-generated JS – no .d.ts; vitest runs it via esbuild (no typecheck).
// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/DragTheCurveProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type Knots = [number, number][];

const methods: string[] = Array.from(P.methodTokens as string[]);

// The beds, restated independently of the page: name, hours of sun, area.
const beds: [string, number, number][] = [
  ['North wall', 2.0, 6.0],
  ['Orchard edge', 3.0, 8.0],
  ['Hedge bed', 4.5, 5.0],
  ['Path border', 5.0, 4.0],
  ['Herb spiral', 6.0, 3.0],
  ['Long bed', 7.0, 12.0],
  ['Raised bed', 8.0, 6.0],
  ['Glasshouse', 9.0, 10.0],
  ['South slope', 10.0, 9.0],
  ['Open field', 11.5, 20.0],
];

const initial: Knots = [
  [0, 0],
  [3, 1.2],
  [6, 3.6],
  [9, 4.8],
  [12, 5],
];

// Knot lists chosen to break an evaluator that is only approximately right at a
// knot: fractions with no exact binary form, a flat run, a fall, uneven gaps.
const knotLists: Knots[] = [
  initial,
  [
    [0, 0.1],
    [0.3, 0.7],
    [2.9, 0.30000000000000004],
    [7.1, 5.9],
    [12, 0.2],
  ],
  [
    [1, 2],
    [2, 2],
    [3, 2],
    [11, 6],
  ],
  [
    [0, 6],
    [4.4, 3.3],
    [8.8, 1.1],
    [12, 0],
  ],
  [
    [0.1, 0.1],
    [0.2, 0.2],
  ],
];

const json = (k: Knots): string => JSON.stringify(k);

/** Interpolation restated here: linear, or the right-continuous step, clamped. */
function reference(method: 'linear' | 'step', knots: Knots, x: number): number {
  if (x <= knots[0]![0]) return knots[0]![1];
  const last = knots[knots.length - 1]!;
  if (x >= last[0]) return last[1];
  for (let k = 0; k + 1 < knots.length; k++) {
    const [x0, y0] = knots[k]!;
    const [x1, y1] = knots[k + 1]!;
    if (x >= x0 && x < x1) {
      return method === 'step' ? y0 : y0 + (y1 - y0) * ((x - x0) / (x1 - x0));
    }
  }
  throw new Error('unreachable');
}

/** Strictly increasing x, every coordinate inside the page's scales. */
function holdsTheRule(k: Knots): boolean {
  return k.every(
    ([x, y], i) => x >= 0 && x <= 12 && y >= 0 && y <= 6 && (i === 0 || x > k[i - 1]![0]),
  );
}

describe('Phase 2761 – the pipeline reads the knots by name', () => {
  it('draws in the scales the page names', () => {
    expect(P.sunScale).toBe('0|12');
    expect(P.yieldScale).toBe('0|6');
    expect(P.initialKnotBytes).toBe('[[0,0],[3,1.2],[6,3.6],[9,4.8],[12,5]]');
  });

  it('reads one named parameter and writes no knot into the pipeline', () => {
    for (const m of methods) {
      expect(Array.from(P.scoringParams(m) as string[])).toEqual(['response']);
      const wire = P.deskWire(m) as string;
      expect(wire).toContain('"$type":"Curve"');
      expect(wire).toContain('"param":"response"');
      expect(wire).not.toContain('"knots":');
      expect(wire).toContain(`"kind":"${m}"`);
    }
  });
});

describe('Phase 2761 – the pipeline panel shows the steps the page runs', () => {
  it('words each step off the step itself, naming the parameter and no knot', () => {
    for (const m of methods) {
      const lines = (P.pipelineWords(m) as string).split('\n');
      expect(lines).toEqual([
        expect.stringMatching(
          /^table: derive kg_per_m2 = interpolate\(sun\) through the knots in \$response, /,
        ),
        'table: derive kg = kg_per_m2 × area',
        expect.stringMatching(/^total: derive kg_per_m2 = interpolate\(sun\)/),
        'total: derive kg = kg_per_m2 × area',
        'total: over every row, kg = sum(kg)',
        expect.stringMatching(/^chart: derive kg_per_m2 = interpolate\(sun\)/),
      ]);
      // The method named is the one the page runs, and no knot figure appears.
      const name = { linear: 'Linear', step: 'Step', monotoneCubic: 'Monotone cubic' }[m];
      expect(lines[0]).toContain(`, ${name}, `);
      expect(lines.join('\n')).not.toMatch(/\b(1\.2|3\.6|4\.8)\b/);
    }
  });

  it('shows bytes that decode back to exactly the table’s pipeline', () => {
    for (const m of methods) {
      expect(P.pipelineRoundTrips(m)).toBe(true);
      const bytes = P.pipelineBytes(m) as string;
      expect(bytes).toContain('"param":"response"');
      expect(bytes).not.toContain('"knots":');
    }
  });
});

describe('Phase 2761 – the value at each knot is exact', () => {
  for (const m of methods) {
    it(`equals each knot's own y under ${m}`, () => {
      for (const knots of knotLists) {
        const lines = (P.atKnots(m, json(knots)) as string).split('\n');
        expect(lines).toHaveLength(knots.length);
        lines.forEach((line, k) => {
          const [knotY, curve, equal] = line.split('|');
          expect(Number(knotY)).toBe(knots[k]![1]);
          expect(Number(curve)).toBe(knots[k]![1]);
          expect(equal).toBe('true');
        });
      }
    });
  }

  for (const m of ['linear', 'step'] as const) {
    it(`re-scores the beds from the knots under ${m}, as recomputed here`, () => {
      for (const knots of knotLists) {
        const rows = (P.scored(m, json(knots)) as string).split('\n').map((l) => l.split('|'));
        expect(rows.map((r) => r[0])).toEqual(beds.map((b) => b[0]));
        rows.forEach((r, i) => {
          const [, sun, area] = beds[i]!;
          const perM2 = reference(m, knots, sun);
          expect(Number(r[3])).toBeCloseTo(perM2, 12);
          expect(Number(r[4])).toBeCloseTo(perM2 * area, 12);
        });
      }
    });
  }

  it('moves the score when a knot moves', () => {
    const moved: Knots = initial.map(([x, y], k) => (k === 2 ? [x, y + 1] : [x, y]));
    const before = P.scored('monotoneCubic', json(initial)) as string;
    const after = P.scored('monotoneCubic', json(moved)) as string;
    expect(after).not.toBe(before);
    // The Herb spiral sits on knot 3 (six hours): its score is the knot's y, exactly.
    const herb = (text: string) => text.split('\n').find((l) => l.startsWith('Herb spiral|'))!;
    expect(herb(before).split('|')[3]).toBe('3.6');
    expect(herb(after).split('|')[3]).toBe('4.6');
  });
});

describe('Phase 2761 – an out-of-order move is refused', () => {
  it('names the move in the knot rule’s own words, and the control writes only what holds', () => {
    const [askedFor, rule, wrote, ruleAfter] = (P.push(json(initial)) as string).split('\n');
    expect(JSON.parse(askedFor!)).toEqual([
      [0, 0],
      [3, 1.2],
      [10, 3.6],
      [9, 4.8],
      [12, 5],
    ]);
    expect(rule).toBe("knot 3's x does not strictly increase on knot 2's");
    const written = JSON.parse(wrote!) as Knots;
    expect(holdsTheRule(written)).toBe(true);
    expect(written[2]![0]).toBeLessThan(9);
    expect(written[2]![0]).toBeGreaterThan(8.9);
    expect(ruleAfter).toBe('holds');
  });

  it('is refused by the pipeline in the same words when handed the list anyway', () => {
    const outOfOrder: Knots = [
      [0, 0],
      [3, 1.2],
      [10, 3.6],
      [9, 4.8],
      [12, 5],
    ];
    expect(P.rule(json(outOfOrder))).toBe("knot 3's x does not strictly increase on knot 2's");
    for (const m of methods) {
      const result = P.scored(m, json(outOfOrder)) as string;
      expect(result.startsWith('error:')).toBe(true);
      expect(result).toContain("knot 3's x does not strictly increase on knot 2's");
    }
  });

  it('never writes a list the rule refuses, whatever the move', () => {
    const targets = [-5, 0, 2.999, 3, 6, 8.9999, 9, 12, 40];
    for (const knots of knotLists.filter(holdsTheRule)) {
      for (let k = 0; k < knots.length; k++) {
        for (const x of targets) {
          for (const y of [-1, 0, 3.3, 6, 9]) {
            const written = JSON.parse(P.moveTo(json(knots), k, x, y) as string) as Knots;
            expect(holdsTheRule(written)).toBe(true);
            expect(P.rule(json(written))).toBe('holds');
          }
        }
      }
    }
  });
});

// ─── the control's layout ───────────────────────────────────────────────────

describe('the curve control lays its drawing and table out in a row', () => {
  // The reference stylesheet makes `.fuaran-curve` a COLUMN flex box. The page's
  // `flex: 1 1 20rem` on the drawing is a basis along the main axis, so under a
  // column it became a 20rem HEIGHT: a 320px box round a 188px plot, with a blank
  // band below it. The page wraps the control as a row, so it must say so.
  const css = readFileSync(join(repoRoot, 'app/showcase/app.css'), 'utf8');
  const block = (selector: string): string => {
    const at = css.indexOf(selector + ' {');
    expect(at).toBeGreaterThanOrEqual(0);
    return css.slice(at, css.indexOf('}', at));
  };

  it('declares flex-direction: row on the control that gives its drawing a flex basis', () => {
    const drawing = block("[data-fuaran-node-id='px-page-drag-the-curve'] .fuaran-curve-drawing");
    expect(drawing).toMatch(/flex:\s*1 1 20rem/);
    const control = block("[data-fuaran-node-id='px-page-drag-the-curve'] .fuaran-curve");
    expect(control).toMatch(/flex-direction:\s*row/);
  });
});

// ─── the publication-boundary sweep ─────────────────────────────────────────

describe('Phase 2761 – the new files keep to the publication boundary', () => {
  // The same two halves as the other page sweeps: a SHAPE check that needs no list
  // (no machine path, no off-machine URL), and the maintainers' deny-list read from
  // FUARAN_DENY_LIST, reported by index so no failure prints a pattern.
  const files = [
    'app/showcase/DragTheCurve.fs',
    'app/showcase/testing/DragTheCurveProbes.fs',
    'test/dragTheCurve.test.ts',
  ];
  const text = files.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');

  const denyPatterns = (process.env['FUARAN_DENY_LIST'] ?? '')
    .split(/[\r\n,]+/)
    .map((line) => line.trim())
    .filter((line) => line.length > 0 && !line.startsWith('#'));

  it('names no machine path and no off-machine URL', () => {
    expect(text.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(text.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(text.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });

  it.skipIf(denyPatterns.length === 0)('carries nothing the configured deny-list names', () => {
    const lower = text.toLowerCase();
    const hits = denyPatterns
      .map((pattern, index) => ({ index, hit: new RegExp(pattern, 'i').test(lower) }))
      .filter((row) => row.hit)
      .map((row) => `deny-list entry #${row.index + 1}`);
    expect(hits).toEqual([]);
  });
});
