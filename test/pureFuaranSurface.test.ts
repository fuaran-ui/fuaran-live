// =============================================================================
//  Pure-Fuaran surface lock (Phase 2078).
//
//  The site's two app projects draw their pages as Fuaran trees: the showcase
//  since Phase 3186, the playground since Phase 2078, when its Elmish shell and
//  its last Feliz slots gave way to one `Fuaran.MVU` component whose view is one
//  tree. Nothing in either needs Feliz, Elmish or a React hook, and the lock
//  below keeps it so: it reads every F# source under `app/` (never a compiled
//  `output/`) and fails on any use of them.
//
//  A USE IS CODE, NOT A WORD. Comments are removed before the scan, so a
//  comment that says the page uses no Feliz is not a use of Feliz. What counts:
//  opening or naming Feliz or Elmish, the Feliz element builders (`Html.`,
//  `Svg.`), the React hooks, a `[<ReactComponent>]`, `Fable.React`, a
//  `ReactElement`, and an import from `react` / `react-dom`.
//
//  THE ALLOWLIST IS AN INVENTORY. A file may keep a use only where an element
//  that cannot be a `Node` is unavoidable, and it is named here with the
//  reason. An entry whose file no longer uses anything fails too: the list
//  records what the app actually does, not what it once did.
// =============================================================================

import { readFileSync, readdirSync, statSync } from 'node:fs';
import { join, relative, resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const repoRoot = resolve(__dirname, '..');
const appRoot = join(repoRoot, 'app');

/** Directories under `app/` that hold no source of the app's own. */
const SKIPPED_DIRS = new Set(['output', 'bin', 'obj', 'node_modules']);

/** What a use looks like, each with the name the failure prints. */
const USES: readonly { name: string; pattern: RegExp }[] = [
  { name: 'open Feliz', pattern: /\bopen\s+Feliz\b/ },
  { name: 'Feliz.', pattern: /\bFeliz\./ },
  { name: 'Html.', pattern: /\bHtml\./ },
  { name: 'Svg.', pattern: /\bSvg\./ },
  { name: 'useState', pattern: /\buseState\b/ },
  { name: 'useEffect', pattern: /\buseEffect\b/ },
  { name: 'useMemo', pattern: /\buseMemo\b/ },
  { name: 'useRef', pattern: /\buseRef\b/ },
  { name: '[<ReactComponent>]', pattern: /\[<\s*ReactComponent\b/ },
  { name: 'Elmish', pattern: /\bElmish\b/ },
  { name: 'Fable.React', pattern: /\bFable\.React\b/ },
  { name: 'ReactElement', pattern: /\bReactElement\b/ },
  { name: 'an import from react', pattern: /"react(-dom)?(\/[\w-]+)?"/ },
];

/**
 * The files that may build a React element, each with its reason. Nothing else.
 */
const ALLOWED: Readonly<Record<string, string>> = {
  'app/ElementSeam.fs':
    'The one seam for the two elements the playground cannot express as a Node: the ' +
    'key field (an uncontrolled password input, so the key is never a controlled value, ' +
    'an attribute or a model field) and the parity host frames (the vocabulary has no ' +
    'frame). Built with React createElement.',
  'app/measure/Capture.fs':
    'The render-latency harness (measure.html only, never the shipped page): it times the ' +
    "renderer's commit, so it owns the React root it commits into (createRoot, flushSync).",
};

function sources(dir: string): string[] {
  const out: string[] = [];
  for (const name of readdirSync(dir)) {
    const path = join(dir, name);
    if (statSync(path).isDirectory()) {
      if (!SKIPPED_DIRS.has(name)) out.push(...sources(path));
    } else if (name.endsWith('.fs') || name.endsWith('.fsx')) {
      out.push(path);
    }
  }
  return out;
}

/**
 * The source with its comments removed: `(* … *)` blocks, and `//` to the end of
 * a line where the `//` is not inside a string literal (a URL in a string keeps
 * the code after it on the line).
 */
function codeOf(text: string): string {
  const withoutBlocks = text.replace(/\(\*[\s\S]*?\*\)/g, '');
  return withoutBlocks
    .split('\n')
    .map((line) => {
      let inString = false;
      for (let i = 0; i < line.length; i++) {
        const c = line[i];
        if (c === '\\' && inString) {
          i++;
        } else if (c === '"') {
          inString = !inString;
        } else if (!inString && c === '/' && line[i + 1] === '/') {
          return line.slice(0, i);
        }
      }
      return line;
    })
    .join('\n');
}

function usesIn(text: string): string[] {
  const code = codeOf(text);
  return USES.filter((u) => u.pattern.test(code)).map((u) => u.name);
}

const files = sources(appRoot).map((path) => ({
  path: relative(repoRoot, path).replace(/\\/g, '/'),
  uses: usesIn(readFileSync(path, 'utf8')),
}));

describe('pure-Fuaran surface lock (Phase 2078)', () => {
  it('reads the app sources (the lock is observing something)', () => {
    const paths = files.map((f) => f.path);
    expect(paths).toContain('app/App.fs');
    expect(paths).toContain('app/showcase/App.fs');
    expect(paths.some((p) => p.includes('/output/'))).toBe(false);
  });

  it('finds no Feliz, Elmish or raw React use outside the allowlist', () => {
    const found = files
      .filter((f) => f.uses.length > 0 && !(f.path in ALLOWED))
      .map((f) => `${f.path}: ${f.uses.join(', ')}`);
    expect(
      found,
      'A page reaches past the tree. Draw it as a Node; where an element that cannot ' +
        'be a Node is unavoidable, build it in app/ElementSeam.fs, the one seam.',
    ).toEqual([]);
  });

  it('keeps no allowlist entry that nothing needs (the list is an inventory)', () => {
    const idle = Object.keys(ALLOWED).filter(
      (path) => (files.find((f) => f.path === path)?.uses.length ?? 0) === 0,
    );
    expect(
      idle,
      'These files no longer use anything the lock watches: drop their entries.',
    ).toEqual([]);
  });

  it('counts a comment as no use, and code after a string URL as code', () => {
    expect(usesIn('// open Feliz, zero Html.div\n(* Elmish *)\nlet x = 1')).toEqual([]);
    expect(usesIn('let u = "https://example.org" in Html.div []')).toEqual(['Html.']);
    expect(usesIn('[<Import("createElement", "react")>]')).toEqual(['an import from react']);
  });
});
