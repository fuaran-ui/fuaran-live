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
