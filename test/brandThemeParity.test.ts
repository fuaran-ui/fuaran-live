// The brand duplication lock: the injected Theme (app/shared/Brand.fs) and the
// shared brand stylesheet (app/brand/fuaran-brand.css) both emit the same
// --fuaran-* variables, and whichever mounts later wins in the cascade — so
// they may NEVER disagree. Both are generated from one recipe by
// app/brand/generate-brand.fsx; this test parses the stylesheet's light and
// dark blocks and asserts that EVERY variable the compiled Theme emits carries
// the identical value there (a dark variable the dark block does not restate
// must equal the light value it inherits).
//
// Requires `pnpm run fable:app` to have produced app/output/ (same as
// closedLoop.test.ts).

import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, it, expect } from 'vitest';

// Fable-generated JS — no .d.ts; vitest runs it via esbuild (no typecheck).
// @ts-expect-error untyped Fable output
import { lightTheme, darkTheme } from '../app/output/shared/Brand.js';
// The packaged language tier — see test/tierOutput.ts.
import { toCssVariables } from './tierOutput.js';

const here = dirname(fileURLToPath(import.meta.url));
const brandDir = join(here, '../app/brand');
const css = readFileSync(join(brandDir, 'fuaran-brand.css'), 'utf8');

/** Extract `--name: value;` pairs from a CSS slice. */
const declsOf = (slice: string): Map<string, string> => {
  const out = new Map<string, string>();
  for (const m of slice.matchAll(/(--[a-z0-9-]+)\s*:\s*([^;]+);/g)) {
    const name = m[1];
    const value = m[2];
    if (name !== undefined && value !== undefined) {
      out.set(name, value.trim().replace(/\s+/g, ' '));
    }
  }
  return out;
};

const darkStart = css.indexOf(":root[data-theme='dark']");
expect(darkStart).toBeGreaterThan(0);
// The section banner (box-drawing rule), NOT the file-header layer list —
// which also contains the words "5. Brand components".
const componentsStart = css.indexOf('─── 5. Brand components');
expect(componentsStart).toBeGreaterThan(darkStart);
const lightDecls = declsOf(css.slice(0, darkStart));
const darkDecls = declsOf(css.slice(darkStart, componentsStart));

const themeVars = (theme: unknown): [string, string][] =>
  Array.from(toCssVariables(theme) as Iterable<[string, string]>).map(([n, v]) => [n, v.trim()]);

const norm = (v: string): string => v.trim().replace(/\s+/g, ' ').toLowerCase();

describe('Brand.fs themes agree with fuaran-brand.css', () => {
  for (const [label, theme, lookup] of [
    ['light', lightTheme, (n: string) => lightDecls.get(n)],
    ['dark', darkTheme, (n: string) => darkDecls.get(n) ?? lightDecls.get(n)],
  ] as const) {
    it(`every one of the ${label} theme's variables carries the same value in the ${label} CSS block`, () => {
      const pairs = themeVars(theme);
      // The renderer's :root contract (bijective with Defaults.theme).
      expect(pairs).toHaveLength(191);
      const mismatches: string[] = [];
      for (const [name, value] of pairs) {
        const cssValue = lookup(name);
        if (cssValue === undefined) {
          mismatches.push(`${name}: emitted by Theme but absent from the CSS`);
        } else if (norm(cssValue) !== norm(value)) {
          mismatches.push(`${name}: Theme=${value} CSS=${cssValue}`);
        }
      }
      expect(mismatches).toEqual([]);
    });
  }

  it('the light and dark themes differ only in colour', () => {
    const light = new Map(themeVars(lightTheme));
    const changed = themeVars(darkTheme)
      .filter(([n, v]) => light.get(n) !== v)
      .map(([n]) => n);
    expect(changed.length).toBeGreaterThan(0);
    for (const name of changed) {
      expect(name).toMatch(/^--fuaran-(tone|surface|selection|focus-ring-color|accent|code-bg)/);
    }
  });
});

// Two rules the brand once carried are answered by the renderer stylesheet it
// layers over: a segmented control's track and dividers fall back to
// --fuaran-tone-subdued-bg and --fuaran-surface-rule (which this brand sets to
// its panel and border colours), and form controls inherit the page typeface.
// Restating either here would be a second copy to keep in step.
describe('rules the renderer answers stay out of the brand', () => {
  it('declares no --fuaran-segmented-* variable', () => {
    expect(css).not.toMatch(/--fuaran-segmented-[a-z-]+\s*:/);
  });

  it('carries no font-family override for the renderer form controls', () => {
    expect(css).not.toMatch(
      /^\.fuaran-(button|input|textarea|select)\b[^{}]*\{[^}]*font-family:\s*inherit/m,
    );
  });
});

describe('the brand fonts', () => {
  const fontsDir = join(brandDir, 'fonts');
  const faces = Array.from(css.matchAll(/@font-face\s*\{([^}]*)\}/g)).map((m) => m[1] ?? '');
  const files = faces.flatMap((f) =>
    Array.from(f.matchAll(/url\('([^']+)'\)/g)).map((m) => m[1] ?? ''),
  );

  it('every @font-face source is a file of this pack, served from the same origin', () => {
    expect(files.length).toBeGreaterThan(0);
    for (const f of files) {
      expect(f).toMatch(/^\.\/fonts\/[a-z0-9-]+\.woff2$/);
      expect(statSync(join(brandDir, f)).isFile()).toBe(true);
    }
  });

  it('every file of the pack is declared by an @font-face, and the pack fits 520 KB', () => {
    const onDisk = readdirSync(fontsDir).filter((f) => f.endsWith('.woff2'));
    expect(onDisk.map((f) => `./fonts/${f}`).sort()).toEqual([...new Set(files)].sort());
    const total = onDisk.reduce((sum, f) => sum + statSync(join(fontsDir, f)).size, 0);
    expect(total).toBeLessThanOrEqual(520 * 1024);
  });

  it('the theme font stacks name a declared face and its metric-matched fallback', () => {
    const declared = new Set(
      faces.map((f) => /font-family:\s*'([^']+)'/.exec(f)?.[1]).filter((x) => x !== undefined),
    );
    for (const theme of [lightTheme, darkTheme]) {
      for (const [name, value] of themeVars(theme)) {
        if (!/^--fuaran-font-(display|sans|mono)$/.test(name)) continue;
        const [family, fallback] = value.split(',').map((s) => s.trim().replace(/'/g, ''));
        expect(declared.has(family ?? '')).toBe(true);
        expect(fallback).toBe(`${family} Fallback`);
        expect(declared.has(fallback ?? '')).toBe(true);
      }
    }
  });

  it('each fallback face carries the size, ascent, descent and line-gap overrides', () => {
    const fallbacks = faces.filter((f) => /font-family:\s*'[^']+ Fallback'/.test(f));
    expect(fallbacks).toHaveLength(6);
    for (const f of fallbacks) {
      for (const d of ['size-adjust', 'ascent-override', 'descent-override', 'line-gap-override']) {
        expect(f).toContain(`${d}:`);
      }
      expect(f).toMatch(/src:\s*local\(/);
    }
  });
});
