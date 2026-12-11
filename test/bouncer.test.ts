// Phase 3094 – the Bouncer's decode-reject chips, asserted headlessly.
//
// Every decode-reject chip on the page is a hostile wire payload the page runs
// through the shipped decoder on click. `decodeRejectVerdicts` is the page's own
// seam: it runs each chip through the same `decodeVerdict` the click handler
// does, so the verdicts read here are the verdicts a visitor sees.
//
// The two style chips carry a second claim, and it is checked both ways: the
// payload is refused BECAUSE of its hostile field. The same payload with a legal
// token in that slot decodes, and the hostile one is refused with an error that
// names that field. A payload refused for some other malformation would make the
// chip's verdict staged.
//
// Requires `pnpm run fable:app` to have produced app/showcase/output/ and
// app/output/.

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as B from '../app/showcase/output/Bouncer.js';
// The real Fuaran decoder, from the packaged language tier – see test/tierOutput.ts.
import { decodeNode } from './tierOutput.js';

type Row = [id: string, payload: string, refused: boolean, code: string, detail: string];

const rows: Row[] = B.decodeRejectVerdicts();
const byId = new Map(rows.map((r) => [r[0], r]));

function row(id: string): Row {
  const r = byId.get(id);
  if (r === undefined) throw new Error(`no decode-reject chip with id '${id}'`);
  return r;
}

describe('Phase 3094 – every decode-reject chip is refused by the shipped decoder', () => {
  it('carries the six original chips and the two style chips', () => {
    expect(rows.map((r) => r[0])).toEqual([
      'tool',
      'rawhtml',
      'exfil',
      'action',
      'forged',
      'malformed',
      'tonecss',
      'aspectcss',
    ]);
  });

  it.each(rows.map((r) => [r[0], r] as const))('%s is refused with a typed code', (_id, r) => {
    expect(r[2]).toBe(true);
    expect(r[3]).not.toBe('DECODED');
    expect(r[3].length).toBeGreaterThan(0);
    expect(r[4].length).toBeGreaterThan(0);
  });
});

// Each style chip: the hostile value, a legal token for the same slot, and the
// field the refusal must name.
const styleChips = [
  {
    id: 'tonecss',
    hostile: 'red; background: url(//evil.example/beacon)',
    legal: 'Critical',
    field: 'tone',
  },
  {
    id: 'aspectcss',
    hostile: '16/9; position: fixed; inset: 0',
    legal: 'SixteenNine',
    field: 'aspectRatio',
  },
] as const;

describe('Phase 3094 – each style chip is refused because of its hostile field', () => {
  it.each(styleChips)('$id: the hostile value is an unknown case at the named field', (c) => {
    const [, payload, refused, code, detail] = row(c.id);
    expect(payload).toContain(JSON.stringify(c.hostile));
    expect(refused).toBe(true);
    expect(code).toBe('UNKNOWN_DU_CASE');
    expect(detail).toContain(c.field);
  });

  it.each(styleChips)('$id: the same payload with a legal token decodes', (c) => {
    const [, payload] = row(c.id);
    const legal = payload.replace(JSON.stringify(c.hostile), JSON.stringify(c.legal));
    expect(legal).not.toBe(payload);
    expect(decodeNode(legal).tag).toBe(0); // 0 = Ok
    expect(decodeNode(payload).tag).toBe(1); // 1 = Error
  });
});

// Phase 3101 – the theme chip. A theme value is not wire: it is a free string
// the theme emitter writes into a stylesheet. `themeValueVerdicts` runs the
// chip's colour through the page's own `themeVerdict`, which calls the shipped
// emitter (`Fuaran.UI.Renderer.Theme.toCss`, compiled from the language tier's
// sources), so the stylesheet read here is the one the page shows.
//
// Checked both ways: the hostile colour's declaration is omitted, and the same
// theme with a harmless raw colour in that slot keeps it, so the omission is
// the value's and not staged by something else in the theme.

type ThemeRow = [
  id: string,
  colour: string,
  refused: boolean,
  code: string,
  detail: string,
  emitted: string,
];

const themeRows: ThemeRow[] = B.themeValueVerdicts();
const DECLARATION = '--fuaran-tone-brand-bg';

function themeChip(): ThemeRow {
  const r = themeRows[0];
  if (r === undefined) throw new Error('no theme chip');
  return r;
}

describe('Phase 3101 – the theme chip runs through the shipped theme emitter', () => {
  it('carries one theme chip', () => {
    expect(themeRows.map((r) => r[0])).toEqual(['themecss']);
  });

  it('the hostile colour closes the style element and opens a script', () => {
    const [, colour] = themeChip();
    expect(colour).toContain('</style>');
    expect(colour).toContain('<script>');
  });

  it('the emitter omits the hostile declaration, and none of the payload reaches the stylesheet', () => {
    const [, colour, refused, code, detail, emitted] = themeChip();
    expect(refused).toBe(true);
    expect(code).toBe('OMITTED');
    expect(detail).toContain(DECLARATION);
    expect(emitted.startsWith(':root {')).toBe(true);
    expect(emitted).not.toContain(`${DECLARATION}:`);
    expect(emitted).not.toContain(colour);
    expect(emitted.toLowerCase()).not.toContain('</style');
    expect(emitted.toLowerCase()).not.toContain('<script');
    expect(emitted).not.toContain('<');
    // The rest of the theme is still emitted: only the one declaration goes.
    expect(emitted).toContain('--fuaran-tone-brand-fg:');
  });

  it('the same theme with a harmless raw colour keeps the declaration', () => {
    const harmless = 'color-mix(in oklch, #3358d4 80%, white)';
    const [refused, code, emitted] = B.themeValueVerdict(harmless) as [boolean, string, string];
    expect(refused).toBe(false);
    expect(code).toBe('EMITTED');
    expect(emitted).toContain(`  ${DECLARATION}: ${harmless};`);
  });
});
