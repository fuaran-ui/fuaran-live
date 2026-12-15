// Phase 3093 — Bring Your Own Tokens, exercised headlessly over the Fable output.
//
// The page reads a visitor's token set through the shipped projectors, binds
// roles, and mounts ONLY the bridge emitter's literal-mode output. This suite
// runs the page's own pipeline (ingest -> bind -> emit, through the probe) and
// checks the three claims the phase names:
//
//   (a) a hostile value is refused: it never reaches the stylesheet, and the
//       coverage report names the token. Proven both ways: the same set with a
//       harmless value in that token keeps the declaration, so the refusal is
//       the value's and not staged by something else in the set;
//   (b) the preset leaves no contrast flag, by the shipped StyleObserver
//       derivation over the colours the emitted stylesheet resolves each tone's
//       text and background to (the page runs the same derivation over the
//       DOM's computed colours; this suite has no DOM);
//   (c) the page makes no network request and stores nothing, checked against
//       the generated module as well as the source, with a positive control.
//
// Requires `pnpm run fable:app` to have produced app/showcase/output/.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/BringYourOwnTokensProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

interface Run {
  error: string;
  css: string;
  mapped: string[];
  refused: string[];
  fallbacks: string[];
  unused: string[];
}

const CSS = 'Preset: CSS custom properties';
const DTCG = 'Preset: DTCG tokens.json';
const HOSTILE = 'Preset with a hostile value';

const run = (format: string, text: string, bindingsOf: string): Run =>
  P.run(format, text, bindingsOf) as Run;

describe('Bring Your Own Tokens – the presets', () => {
  it('ships the three presets, each read by its own projector', () => {
    expect(Array.from(P.presetLabels as string[])).toEqual([CSS, DTCG, HOSTILE]);
    expect(P.presetFormat(CSS)).toBe('css');
    expect(P.presetFormat(DTCG)).toBe('dtcg');
    expect(P.presetFormat(HOSTILE)).toBe('css');
  });

  for (const label of [CSS, DTCG]) {
    it(`${label}: binds every role, maps the brand, and is refused nothing`, () => {
      const r = run(P.presetFormat(label), P.presetText(label), label);
      expect(r.error).toBe('');
      expect(r.refused).toEqual([]);
      expect(r.css).toContain('.byot-stage {');
      expect(r.css).toContain('--fuaran-tone-brand-fg: #6b2fb3;');
      expect(r.css).toContain('--fuaran-tone-default-bg: #fdfcf8;');
      // Conventionally named tokens map with no binding.
      expect(r.css).toContain('--fuaran-radius-md: 10px;');
      expect(r.css).toContain('--fuaran-space-md: 14px;');
    });
  }

  it('keeps a dark block as name@dark tokens, ingested but unbound', () => {
    const r = run('css', P.presetText(CSS), CSS);
    expect(r.unused).toEqual(expect.arrayContaining(['ink@dark', 'paper@dark', 'shadow-card']));
  });

  it('(b) leaves no contrast flag on any tone, over its own background or the page surface', () => {
    for (const label of [CSS, DTCG, HOSTILE]) {
      const flags = Array.from(
        P.contrastFlags(P.presetFormat(label), P.presetText(label), label) as string[],
      );
      expect(flags).toEqual([]);
    }
  });

  it('(b) is a probe that can fail: a pale brand accent is flagged', () => {
    const pale = P.presetText(CSS).replace('#6b2fb3', '#e9e3f5');
    const flags = Array.from(P.contrastFlags('css', pale, CSS) as string[]);
    expect(flags.length).toBeGreaterThan(0);
    expect(flags.every((f) => f.startsWith('tone-brand-fg'))).toBe(true);
  });

  it('binding changes the manifest role bindings and nothing else', () => {
    expect(P.bindTouchesOnlyRoles(CSS)).toBe(true);
    expect(P.bindTouchesOnlyRoles(DTCG)).toBe(true);
  });

  it('mounts the reference defaults under the bridge, written by the same emitter', () => {
    const layer = P.referenceLayer as string;
    expect(layer).toContain('.byot-stage {');
    expect(layer).toContain('--fuaran-tone-brand-fg: #1d4ed8;');
    expect(layer).toContain('--fuaran-space-md: 12px;');
  });
});

describe('Bring Your Own Tokens – (a) a hostile value never reaches a stylesheet', () => {
  it('refuses a url() brand value and names the token in the coverage report', () => {
    const r = run('css', P.presetText(HOSTILE), HOSTILE);
    expect(r.error).toBe('');
    expect(r.refused).toEqual(['--fuaran-tone-brand-fg|accent|UnsafeValue']);
    expect(r.css).not.toContain('url(');
    expect(r.css).not.toContain('beacon');
    expect(r.css).not.toContain('--fuaran-tone-brand-fg');
    // Everything else in the set still maps.
    expect(r.css).toContain('--fuaran-tone-success-fg: #1f6f43;');
  });

  it('keeps the declaration when the same token carries a harmless value', () => {
    const harmless = P.presetText(HOSTILE).replace('url(//beacon.invalid/pixel.gif)', '#6b2fb3');
    const r = run('css', harmless, HOSTILE);
    expect(r.refused).toEqual([]);
    expect(r.css).toContain('--fuaran-tone-brand-fg: #6b2fb3;');
  });

  it('refuses a DTCG value that would close the rule or the style element', () => {
    for (const hostile of ['red; } body { display: none', '#fff</style><b>x</b>']) {
      const text = P.presetText(DTCG).replace('"#6b2fb3"', JSON.stringify(hostile));
      const r = run('dtcg', text, DTCG);
      expect(r.refused).toEqual(['--fuaran-tone-brand-fg|color.accent|UnsafeValue']);
      expect(r.css).not.toContain('display');
      expect(r.css).not.toContain('</style');
    }
  });

  it('reads no paste over the cap, through either projector', () => {
    const big = ':root { --a: #000; }' + ' '.repeat(P.maxInputChars as number);
    expect(run('css', big, CSS).error).toMatch(/reads at most/);
    expect(run('dtcg', big, DTCG).error).toMatch(/reads at most/);
  });

  it('mounts only emitter output: no style element, the stage themed by scope from the bridge', () => {
    const src = readFileSync(join(repoRoot, 'app/showcase/BringYourOwnTokens.fs'), 'utf8');
    expect(src).not.toMatch(/Html\.style\b/);
    expect(src).toContain('Fuaran.withThemeScope scope');
    expect(src).toContain('result.Coverage.Mapped |> List.map (fun m -> m.FuaranVar, m.Rhs)');
    expect(src).toContain('EmissionGrammar.isSafeThemeScopeValue');
    expect(src).not.toMatch(/dangerouslySetInnerHTML/);
    expect(src).toContain('Mode = EmitMode.Literal');
    expect(src).not.toMatch(/\bemitCss\b/);
  });
});

describe('Bring Your Own Tokens – (c) no network, no storage, publication boundary', () => {
  const generated = readFileSync(
    join(repoRoot, 'app/showcase/output/BringYourOwnTokens.js'),
    'utf8',
  );
  const sources = [
    'app/showcase/BringYourOwnTokens.fs',
    'app/showcase/infinite-skins-audit.ts',
  ].map((f) => readFileSync(join(repoRoot, f), 'utf8'));

  it('is reading the right files (positive control)', () => {
    expect(generated).toContain('projectFromCssCustomProperties');
    expect(generated).toContain('tryEmitCss');
    expect(generated.length).toBeGreaterThan(1000);
  });

  it('reaches no network and no storage', () => {
    for (const text of [generated, ...sources]) {
      for (const sink of [
        'fetch(',
        'XMLHttpRequest',
        'WebSocket',
        'EventSource',
        'sendBeacon',
        'localStorage',
        'sessionStorage',
        'indexedDB',
        'document.cookie',
        'eval(',
        'new Function',
      ]) {
        expect(text).not.toContain(sink);
      }
    }
  });

  it('names no local path and no http origin', () => {
    const text = [
      ...sources,
      readFileSync(join(repoRoot, 'app/showcase/testing/BringYourOwnTokensProbes.fs'), 'utf8'),
    ].join('\n');
    expect(text.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(text.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(text.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
