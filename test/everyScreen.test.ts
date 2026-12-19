// =============================================================================
//  The Every Screen exhibit finds the renderer's narrow-screen rules by what
//  they are, never by their selectors (Phase 3221), exercised headlessly over
//  the Fable output (`app/showcase/output/Responsive.js`).
//
//  The renderer declares its narrow-screen column rules as data
//  (`narrowColumnRules` in `@fuaran-ui/renderer`). The exhibit finds each in the
//  page's stylesheets by its media condition and the declaration it sets. The
//  fixture below is the shape the exhibit reads from the browser – one entry per
//  style rule under an `@media` condition – first as the shipped sheet writes
//  it, then with every selector renamed: the exhibit must show the same rules
//  and the same column counts for both.
//
//  Requires `pnpm run fable:app` to have produced `app/showcase/output/`.
// =============================================================================

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { narrowColumnRules } from '@fuaran-ui/renderer/narrow-column-rules';
import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import { columnsAt, gridRules } from '../app/showcase/output/Responsive.js';

type Decl = [property: string, value: string, important: boolean];
type SheetRule = [media: string, cssText: string, decls: Decl[]];
interface GridRule {
  Media: string;
  MaxWidth: number;
  Columns: number;
  CssText: string | undefined;
}

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

const rule = (media: string, selector: string, ...decls: Decl[]): SheetRule => [
  media,
  `${selector} { ${decls.map(([p, v, imp]) => `${p}: ${v}${imp ? ' !important' : ''};`).join(' ')} }`,
  decls,
];

/** The narrow-screen rules as the browser serialises the shipped sheet, with two decoys. */
const shipped: SheetRule[] = [
  rule('(prefers-reduced-motion: reduce)', '.fuaran-skeleton', ['animation', 'none', false]),
  rule(
    '(max-width: 768px)',
    '.fuaran-layout-grid:where(:not(.fuaran-layout-grid-declared):not(.fuaran-layout-grid-single))',
    ['grid-template-columns', 'repeat(2, 1fr)', true],
  ),
  rule('(max-width: 768px)', '.fuaran-layout-masonry:where(:not(.fuaran-layout-masonry-single))', [
    'column-count',
    '2',
    true,
  ]),
  // A decoy with the grid's selector that sets something else: never a column rule.
  rule('(max-width: 768px)', '.fuaran-layout-grid.fuaran-layout-grid-declared', [
    'overflow-x',
    'auto',
    false,
  ]),
  rule('(max-width: 640px)', '.fuaran-stack-horizontal:where(:not(.fuaran-stack-wrap))', [
    'flex-direction',
    'column',
    false,
  ]),
  rule('(max-width: 640px)', '.fuaran-layout-grid:where(:not(.fuaran-layout-grid-declared))', [
    'grid-template-columns',
    '1fr',
    true,
  ]),
  rule('(max-width: 640px)', '.fuaran-layout-masonry', ['column-count', '1', true]),
];

/** The same sheet after a selector rewrite: every class renamed, nothing else touched. */
const renamed: SheetRule[] = shipped.map(([media, text, decls]) => [
  media,
  text.replace(/\.fuaran-layout-grid/g, '.reflow-grid').replace(/\.fuaran-/g, '.renamed-'),
  decls,
]);

const read = (sheet: SheetRule[]): GridRule[] => gridRules(narrowColumnRules, sheet);
const facts = (rules: GridRule[]) =>
  rules.map(({ Media, MaxWidth, Columns, CssText }) => ({
    Media,
    MaxWidth,
    Columns,
    carried: CssText !== undefined,
  }));

describe('Every Screen reads the declared narrow-screen rules (Phase 3221)', () => {
  it("finds the renderer's two grid rules in the shipped sheet", () => {
    const rules = read(shipped);
    expect(facts(rules)).toEqual([
      { Media: '(max-width: 768px)', MaxWidth: 768, Columns: 2, carried: true },
      { Media: '(max-width: 640px)', MaxWidth: 640, Columns: 1, carried: true },
    ]);
    expect(rules[0]!.CssText).toContain('repeat(2, 1fr) !important');
    expect(rules[0]!.CssText!.startsWith('@media (max-width: 768px) {')).toBe(true);
  });

  it('shows the same rules, and the same column counts, after the selectors are renamed', () => {
    const before = read(shipped);
    const after = read(renamed);
    expect(facts(after)).toEqual(facts(before));
    for (const r of after) {
      expect(r.CssText).toContain('.reflow-grid');
      expect(r.CssText).not.toContain('fuaran-layout-grid');
    }
    for (const [width, cols] of [
      [375, 1],
      [640, 1],
      [700, 2],
      [768, 2],
      [1280, 3],
    ] as const) {
      expect(columnsAt(width, before), `${width}px, shipped`).toBe(cols);
      expect(columnsAt(width, after), `${width}px, renamed`).toBe(cols);
    }
  });

  it('a declared rule no stylesheet carries is shown as missing and lays nothing out', () => {
    const without640 = shipped.filter(
      ([media, , decls]) =>
        !(media === '(max-width: 640px)' && decls[0]![0] === 'grid-template-columns'),
    );
    const rules = read(without640);
    expect(rules.map((r) => r.CssText !== undefined)).toEqual([true, false]);
    expect(columnsAt(375, rules)).toBe(2);
    expect(columnsAt(1280, rules)).toBe(3);
  });

  it('does not take a rule that sets the value without !important', () => {
    const soft = shipped.map(([media, text, decls]): SheetRule => [
      media,
      text,
      decls.map(([p, v]) => [p, v, false] as Decl),
    ]);
    expect(read(soft).every((r) => r.CssText === undefined)).toBe(true);
    expect(columnsAt(375, read(soft))).toBe(3);
  });

  it('Responsive.fs reads no selector text', () => {
    const source = readFileSync(join(repoRoot, 'app/showcase/Responsive.fs'), 'utf8');
    expect(source).not.toMatch(/fuaran-layout-grid|selectorText\.indexOf|\.matches\(/);
    expect(source).toContain(
      '[<Import("narrowColumnRules", "@fuaran-ui/renderer/narrow-column-rules")>]',
    );
  });
});
