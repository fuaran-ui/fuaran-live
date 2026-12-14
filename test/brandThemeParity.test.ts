// The brand duplication lock: the injected Theme (app/shared/Brand.fs) and the
// shared brand stylesheet (app/brand/fuaran-brand.css) both emit the same
// --fuaran-* variables, and whichever mounts later wins in the cascade — so
// they may NEVER disagree. This test parses the stylesheet's light and dark
// blocks and asserts every variable the compiled Theme emits carries the
// identical value in the matching CSS block.
//
// Requires `pnpm run fable:app` to have produced app/output/ (same as
// closedLoop.test.ts).

import { readFileSync } from 'node:fs';
import { join, dirname } from 'node:path';
import { fileURLToPath } from 'node:url';
import { describe, it, expect } from 'vitest';

// Fable-generated JS — no .d.ts; vitest runs it via esbuild (no typecheck).
// @ts-expect-error untyped Fable output
import { lightTheme, darkTheme } from '../app/output/shared/Brand.js';
// The packaged language tier — see test/tierOutput.ts.
import { toCssVariables } from './tierOutput.js';

const here = dirname(fileURLToPath(import.meta.url));
const css = readFileSync(join(here, '../app/brand/fuaran-brand.css'), 'utf8');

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

/** The variable families both fuaran-brand.css and 0.118.0 Theme.toCssVariables emit (80 variables). */
const shared = (name: string): boolean =>
  /^--fuaran-tone-[a-z]+-(bg|fg|border)$/.test(name) ||
  /^--fuaran-tone-[a-z]+-(hover|active)-(bg|fg)$/.test(name) ||
  /^--fuaran-tone-[a-z]+-focus-border$/.test(name) ||
  /^--fuaran-tone-[a-z]+-disabled-(bg|fg|border)$/.test(name) ||
  /^--fuaran-focus-ring-(color|width|offset)$/.test(name);

describe('Brand.fs themes agree with fuaran-brand.css', () => {
  for (const [label, theme, decls] of [
    ['light', lightTheme, lightDecls],
    ['dark', darkTheme, darkDecls],
  ] as const) {
    it(`${label} theme emits 191 variables and matches the ${label} CSS block`, () => {
      const pairs = Array.from(toCssVariables(theme) as Iterable<[string, string]>);
      expect(pairs).toHaveLength(191);
      const mismatches: string[] = [];
      let compared = 0;
      for (const [name, value] of pairs) {
        if (!shared(name)) continue;
        const cssValue = decls.get(name);
        if (cssValue === undefined) {
          mismatches.push(`${name}: emitted by Theme but absent from the CSS block`);
        } else if (cssValue.toLowerCase() !== value.trim().toLowerCase()) {
          mismatches.push(`${name}: Theme=${value.trim()} CSS=${cssValue}`);
        }
        compared++;
      }
      expect(mismatches).toEqual([]);
      // 21 idle + 14 hover + 14 active + 7 focus-border + 21 disabled + 3 focus-ring = 80 shared variables.
      expect(compared).toBe(80);
    });
  }
});
