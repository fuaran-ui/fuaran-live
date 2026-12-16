// =============================================================================
//  The Design Studio drawer (Phase 3188), exercised headlessly over the Fable
//  output (`app/showcase/output/`).
//
//  What it holds the drawer to:
//   1. THE DEFAULT IS THE PUBLISHED LOOK. With nothing saved and no link, the
//      page's custom properties are the brand theme's, byte for byte, in both
//      modes; the held stems (type, density, radius, measure, separation) stay
//      held until the recipe moves them.
//   2. Every preset, a face swap, every separation policy and every density
//      restyles through the custom properties alone: the fast path writes only
//      the changed properties, in well under 8 ms, and a repeat writes none.
//   3. A `?studio=` link previews for the session and NEVER touches storage;
//      only Save writes, and only the one key.
//   4. Hostile input is refused with a structured code and the last valid theme
//      stays: `url(...)`, `</style><script>`, `expression(...)`, a 1 MB paste,
//      an unknown face, an unsatisfiable 21:1 floor.
//   5. The four exports, and the drawer's sources stay pure Fuaran.
//
//  Requires `pnpm run fable:app` to have produced `app/showcase/output/`.
// =============================================================================

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { afterEach, beforeEach, describe, expect, it } from 'vitest';

import {
  probeApply,
  probeBrandVariables,
  probeExport,
  probeFragment,
  probeImport,
  probeInit,
  probeMap,
  probeRestyle,
  probeStep,
  probeSummary,
  probeVariables,
  readSaved,
  tokenOfHref,
  writeSaved,
  // @ts-expect-error untyped Fable output
} from '../app/showcase/output/StudioDrawer.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

/** The one key the Studio writes (an F# literal, inlined at its uses). */
const StorageKey = 'fuaran.studio.recipe.v1';

type Model = unknown;
type Pairs = [string, string][];
type Summary = {
  Source: string;
  Open: boolean;
  Expert: boolean;
  RecipeJson: string;
  Live: string[];
  RefusalCode: string;
  RefusalMessage: string;
  Banner: boolean;
};

const PRESETS = [
  'mineral-and-copper',
  'source-loch-and-paper',
  'deep-water-and-citron',
  'carbon-and-citron',
  'oxide-and-slate',
  'ultramarine',
];
const SEPARATIONS = ['Whitespace', 'Rules', 'TonalSurfaces', 'Borders', 'Elevation'];
const DENSITIES = ['Compact', 'Standard', 'Spacious'];

const step = (model: Model, name: string, arg = ''): { Model: Model; Outcome: string } =>
  probeStep(name, arg, model);
const summary = (model: Model): Summary => probeSummary(model);
const vars = (model: Model, dark = false): Map<string, string> =>
  new Map(probeVariables(dark, model) as Pairs);
const brand = (dark = false): Map<string, string> => new Map(probeBrandVariables(dark) as Pairs);

/** The properties whose values differ between two maps (or exist in one only). */
function changed(a: Map<string, string>, b: Map<string, string>): string[] {
  const names = new Set([...a.keys(), ...b.keys()]);
  return [...names].filter((n) => a.get(n) !== b.get(n)).sort();
}

// ─── a recording storage, so a write anywhere is seen ─────────────────────────

let storageWrites: string[] = [];
let storageData: Map<string, string>;

function installStorage(initial: Record<string, string> = {}): void {
  storageData = new Map(Object.entries(initial));
  const fake = {
    getItem: (k: string) => (storageData.has(k) ? storageData.get(k)! : null),
    setItem: (k: string, v: string) => {
      storageWrites.push(k);
      storageData.set(k, String(v));
    },
    removeItem: (k: string) => {
      storageWrites.push(`remove:${k}`);
      storageData.delete(k);
    },
    clear: () => storageData.clear(),
    key: () => null,
    length: 0,
  };
  (globalThis as Record<string, unknown>).window = globalThis;
  (globalThis as Record<string, unknown>).localStorage = fake;
}

beforeEach(() => {
  storageWrites = [];
  installStorage();
});

afterEach(() => {
  delete (globalThis as Record<string, unknown>).localStorage;
});

// ─── 1. the default is the published look ─────────────────────────────────────

describe('with nothing saved and no link, the page is the published look', () => {
  it('composes the brand theme byte for byte, light and dark', () => {
    const model = probeInit('', '');
    expect(summary(model).Source).toBe('published');
    expect(summary(model).Live).toEqual([]);
    for (const dark of [false, true]) {
      const page = vars(model, dark);
      expect(page.size).toBeGreaterThan(150);
      expect(changed(page, brand(dark)), `mode dark=${dark}`).toEqual([]);
    }
  });

  it('restyles nothing until something moves, and shows no banner', () => {
    const model = probeInit('', '');
    expect(probeRestyle(false, model, model).Count).toBe(0);
    expect(summary(model).Banner).toBe(false);
    expect(summary(model).Open).toBe(false);
  });

  it('opens and closes from the trigger without touching the theme', () => {
    const open = step(probeInit('', ''), 'toggle');
    expect(open.Outcome).toBe('nothing');
    expect(summary(open.Model).Open).toBe(true);
    expect(changed(vars(open.Model), brand())).toEqual([]);
    expect(summary(step(open.Model, 'toggle').Model).Open).toBe(false);
  });
});

// ─── 2. presets, faces, separation and density, by custom property ────────────

describe('every restyle reaches the page through the custom properties only', () => {
  it('each of the six presets commits, changes colours, and keeps the code pane', () => {
    const base = probeInit('', '');
    const seen = new Set<string>();
    for (const preset of PRESETS) {
      const r = step(base, 'preset', preset);
      expect(r.Outcome, preset).toBe('commit');
      const recipe = JSON.parse(summary(r.Model).RecipeJson);
      expect(recipe.presetId, preset).toBe(preset);
      const page = vars(r.Model);
      seen.add(page.get('--fuaran-surface-bg')! + page.get('--fuaran-tone-brand-solid-bg'));
      // The code pane and the chart palette are the brand's whatever the preset.
      for (const held of ['--fuaran-code-bg', '--fuaran-code-fg']) {
        if (brand().has(held)) expect(page.get(held), `${preset} ${held}`).toBe(brand().get(held));
      }
    }
    expect(seen.size).toBe(PRESETS.length);
  });

  it('a face swap moves the font stack and nothing else, and stays in the pack', () => {
    const base = probeInit('', '');
    const r = step(base, 'display-family', 'eb-garamond');
    const diff = changed(vars(base), vars(r.Model));
    expect(diff).toEqual(['--fuaran-font-display']);
    expect(vars(r.Model).get('--fuaran-font-display')).toMatch(
      /^'EB Garamond', 'EB Garamond Fallback'/,
    );
  });

  it('each separation policy is a section-token change only, and the published one is held', () => {
    const base = probeInit('', '');
    const variants = new Set<string>();
    for (const policy of SEPARATIONS) {
      const r = step(base, 'separation', policy);
      const diff = changed(vars(base), vars(r.Model));
      for (const name of diff) expect(name, policy).toMatch(/--fuaran-(section|aside)-auto-/);
      variants.add(JSON.stringify(diff.map((n) => vars(r.Model).get(n))));
      if (policy === 'Borders') expect(diff).toEqual([]);
    }
    expect(variants.size).toBeGreaterThanOrEqual(4);
  });

  it('each density moves spacing only once it leaves the published value', () => {
    const base = probeInit('', '');
    for (const density of DENSITIES) {
      const r = step(base, 'density', density);
      const diff = changed(vars(base), vars(r.Model));
      if (density === 'Standard') expect(diff).toEqual([]);
      else expect(diff.some((n) => n.startsWith('--fuaran-space-'))).toBe(true);
    }
  });

  it('a drag is the fast path; a held stem goes live only once moved', () => {
    const base = probeInit('', '');
    const r = step(base, 'base-size', '16');
    expect(r.Outcome).toBe('restyle');
    expect(summary(r.Model).Live).toContain('Type');
    const back = step(r.Model, 'base-size', '14');
    expect(summary(back.Model).Live).not.toContain('Type');
    expect(changed(vars(back.Model), brand())).toEqual([]);
  });

  it('the fast path writes only the changed properties, in under 8 ms, and a repeat writes none', () => {
    const base = probeInit('', '');
    const models = PRESETS.map((p) => step(base, 'preset', p).Model);
    // What a restyle writes: exactly the changed properties.
    for (let i = 0; i < models.length; i++) {
      const before = models[i];
      const after = models[(i + 1) % models.length];
      const r = probeRestyle(i % 2 === 1, before, after);
      expect(r.Count).toBe(changed(vars(before, i % 2 === 1), vars(after, i % 2 === 1)).length);
      expect(r.Count).toBeLessThan(191);
    }
    // What a frame costs: the diff and the writes, the maps already made (the
    // restyle call makes them; the frame callback only diffs and writes).
    // The median over many frames: one frame's time under a loaded, parallel
    // suite also carries a collector pause that is not the fast path's. The
    // browser smoke reads the real flush's own time on the page.
    const maps = models.flatMap((m) => [probeMap(false, m), probeMap(true, m)]);
    const times: number[] = [];
    for (let i = 0; i < 240; i++) {
      const t0 = performance.now();
      probeApply(maps[i % maps.length], maps[(i + 1) % maps.length]);
      times.push(performance.now() - t0);
    }
    times.sort((a, b) => a - b);
    expect(times[times.length >> 1]).toBeLessThan(8);
    expect(probeApply(maps[2], maps[2])).toBe(0);
  });
});

// ─── 3. a link previews for the session; only Save writes ─────────────────────

describe('a ?studio= link is a session preview, and only Save writes storage', () => {
  const carbon = () => probeFragment(step(probeInit('', ''), 'preset', 'carbon-and-citron').Model);

  it('reads the token from a hash route or a query', () => {
    expect(tokenOfHref('https://x.test/#/demo/charts?studio=v1.abc.e30')).toBe('v1.abc.e30');
    expect(tokenOfHref('https://x.test/?studio=v1.abc.e30#t=zz')).toBe('v1.abc.e30');
    expect(tokenOfHref('https://x.test/#/demo/charts?t=1&studio=v1.x.y&z=1')).toBe('v1.x.y');
    expect(tokenOfHref('https://x.test/#/demo/charts')).toBeUndefined();
    expect(tokenOfHref('https://x.test/#/demo/nostudio=1')).toBeUndefined();
  });

  it('previews the link, shows the banner, and writes nothing', () => {
    const fragment: string = carbon();
    expect(fragment.startsWith('?studio=v1.')).toBe(true);
    const model = probeInit('', tokenOfHref('https://x.test/#/' + fragment));
    expect(summary(model).Source).toBe('session');
    expect(summary(model).Banner).toBe(true);
    expect(changed(vars(model), brand()).length).toBeGreaterThan(10);
    let m = model;
    const steps: [string, string][] = [
      ['toggle', ''],
      ['preset', 'ultramarine'],
      ['base-size', '17'],
      ['revert', ''],
    ];
    for (const [name, arg] of steps) m = step(m, name, arg).Model;
    expect(storageWrites).toEqual([]);
    expect(readSaved()).toBeUndefined();
  });

  it('Revert from a preview returns to the published look when nothing is saved', () => {
    const preview = probeInit('', tokenOfHref('#/?studio=' + carbon().slice('?studio='.length)));
    const reverted = step(preview, 'revert');
    expect(reverted.Outcome).toBe('commit');
    expect(summary(reverted.Model).Source).toBe('published');
    expect(changed(vars(reverted.Model), brand())).toEqual([]);
  });

  it('Save hands the host the recipe for the one key, and a reload restores it', () => {
    const preview = probeInit('', tokenOfHref('#/?studio=' + carbon().slice('?studio='.length)));
    const saved = step(preview, 'save');
    expect(saved.Outcome).toBe('persist');
    expect(storageWrites).toEqual([]);
    // The host's Save effect is this call, and nothing else writes.
    expect(writeSaved(summary(saved.Model).RecipeJson)).toBe(true);
    expect(storageWrites).toEqual([StorageKey]);
    expect(readFileSync(join(repoRoot, 'app/showcase/StudioDrawer.fs'), 'utf8')).toContain(
      `let StorageKey = "${StorageKey}"`,
    );
    const reloaded = probeInit(readSaved(), '');
    expect(summary(reloaded).Source).toBe('saved');
    expect(changed(vars(reloaded), vars(saved.Model))).toEqual([]);
  });

  it('Reset to Mineral & Copper returns the published look and asks the host to forget the save', () => {
    const saved = probeInit(
      summary(step(probeInit('', ''), 'preset', 'oxide-and-slate').Model).RecipeJson,
      '',
    );
    expect(summary(saved).Source).toBe('saved');
    const reset = step(saved, 'reset');
    expect(reset.Outcome).toBe('reset');
    expect(summary(reset.Model).Source).toBe('published');
    expect(changed(vars(reset.Model, true), brand(true))).toEqual([]);
  });
});

// ─── 4. hostile input is refused and the last valid theme stays ───────────────

describe('hostile recipes are refused with a structured code and the theme is kept', () => {
  const valid = () => JSON.parse(summary(probeInit('', '')).RecipeJson);
  const withJson = (mutate: (r: Record<string, any>) => void): string => {
    const r = valid();
    mutate(r);
    return JSON.stringify(r);
  };

  const corpus: [string, string][] = [
    [
      'a url() in an override',
      withJson((r) => {
        r.overrides = { 'color.accent.fg': 'url(https://evil.example/x.png)' };
      }),
    ],
    [
      'a url() as a face',
      withJson((r) => {
        r.typography.displayFamily = 'url(https://evil.example/font.woff2)';
      }),
    ],
    [
      'a style breakout in an override',
      withJson((r) => {
        r.overrides = { 'color.accent.fg': '</style><script>alert(1)</script>' };
      }),
    ],
    ['a style breakout as a link', '?studio=</style><script>alert(1)</script>'],
    [
      'an expression() value',
      withJson((r) => {
        r.overrides = { 'color.accent.fg': 'expression(alert(1))' };
      }),
    ],
    ['a 1 MB payload', '{"pad":"' + 'x'.repeat(1024 * 1024) + '"}'],
    ['a 1 MB link', '?studio=v1.mineral-and-copper.' + 'A'.repeat(1024 * 1024)],
    [
      'an unknown face',
      withJson((r) => {
        r.typography.interfaceFamily = 'comic-sans-ms';
      }),
    ],
    [
      'an unsatisfiable 21:1 floor',
      withJson((r) => {
        r.colour.textContrastFloor = 21;
      }),
    ],
    ['malformed JSON', '{"schemaVersion":1,'],
  ];

  for (const [name, text] of corpus) {
    it(`refuses ${name}`, () => {
      const verdict = probeImport(text);
      expect(verdict.Ok, name).toBe(false);
      expect(verdict.Code, name).not.toBe('');

      // Through the drawer: a styled page stays styled exactly as it was.
      const styled = step(probeInit('', ''), 'preset', 'deep-water-and-citron').Model;
      const pasted = step(step(styled, 'import-text', text).Model, 'import');
      expect(pasted.Outcome).toBe('nothing');
      expect(summary(pasted.Model).RefusalCode).toBe(verdict.Code);
      expect(changed(vars(pasted.Model), vars(styled))).toEqual([]);
    });
  }

  it('a refused link on load keeps the published look and says why', () => {
    const model = probeInit('', '</style><script>alert(1)</script>');
    expect(summary(model).Source).toBe('published');
    expect(summary(model).RefusalCode).not.toBe('');
    expect(summary(model).Banner).toBe(true);
    expect(changed(vars(model), brand())).toEqual([]);
  });

  it('a corrupt saved recipe is refused at load and the published look is kept', () => {
    const model = probeInit('{"schemaVersion":99}', '');
    expect(summary(model).Source).toBe('published');
    expect(summary(model).RefusalCode).not.toBe('');
    expect(changed(vars(model), brand())).toEqual([]);
  });

  it('a valid paste is accepted (the refusals above are not a blanket no)', () => {
    const json = summary(step(probeInit('', ''), 'preset', 'ultramarine').Model).RecipeJson;
    expect(probeImport(json).Ok).toBe(true);
    const r = step(step(probeInit('', ''), 'import-text', json).Model, 'import');
    expect(r.Outcome).toBe('commit');
    expect(summary(r.Model).RefusalCode).toBe('');
  });
});

// ─── 5. exports, and the drawer's own sources ─────────────────────────────────

describe('the four exports and the pure-Fuaran drawer', () => {
  it('exports DesignRecipe, ThemeManifest, ResolvedTheme and CSS', () => {
    const model = step(probeInit('', ''), 'preset', 'source-loch-and-paper').Model;
    const recipe = JSON.parse(probeExport('recipe', model));
    expect(recipe.presetId).toBe('source-loch-and-paper');
    expect(probeImport(probeExport('recipe', model)).Ok).toBe(true);
    const manifest = JSON.parse(probeExport('manifest', model));
    expect(typeof manifest).toBe('object');
    expect(JSON.stringify(manifest)).toContain('source-loch-and-paper');
    const resolved = JSON.parse(probeExport('resolved', model));
    expect(typeof resolved).toBe('object');
    const css: string = probeExport('css', model);
    expect(css).toContain('--fuaran-surface-bg');
    expect(css).not.toMatch(/url\(|expression\(|<\/style/i);
  });

  it('the drawer source draws a tree: no Feliz, no hook, no markup sink, no network', () => {
    const src = readFileSync(join(repoRoot, 'app/showcase/StudioDrawer.fs'), 'utf8');
    const code = src.replace(/\/\/.*$/gm, '');
    for (const banned of [
      /\bFeliz\b/,
      /\bHtml\./,
      /\buse(State|Effect|Ref|Memo)\b/,
      /innerHTML/,
      /dangerouslySetInnerHTML/,
      /\bfetch\b/,
      /XMLHttpRequest/,
      /sessionStorage/,
      /https?:\/\//,
    ])
      expect(code, String(banned)).not.toMatch(banned);
  });

  it('the fast path writes properties, never markup', () => {
    const src = readFileSync(join(repoRoot, 'app/shared/ThemeMount.fs'), 'utf8');
    const code = src.replace(/\/\/.*$/gm, '');
    expect(code).toMatch(/setProperty/);
    expect(code).not.toMatch(/innerHTML|outerHTML|insertAdjacentHTML|document\.write/);
  });
});
