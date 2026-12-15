// Phase 3157 — Colour Designer Studio showcase route, exercised headlessly over
// the Fable output (`app/showcase/output/`).
//
// Verifies:
//   1. `Studio.init ()` and multi-grammar switching between `fuaran-reference`
//      and the Apache-2.0 synthetic `fuaran-warm-paper` grammar (inverted Chrome
//      rail polarity beside a warm paper Canvas);
//   2. Scoped preview CSS emission (`.cd-preview-stage` only — never `:root`),
//      dark-mode scoping, `Compiler.toThemeManifest` round-trip, and
//      `ThemeBridge.verify`;
//   3. Client-only JSON import (`ChromaticBrief`, `ThemeSpecification`,
//      `ThemeManifest` seed) and refusal of malformed payloads;
//   4. Showcase registry registration (`colour-designer`) and hash routing for
//      both `#/colour-designer` and `#/demo/colour-designer`;
//   5. Zero network egress, zero storage persistence, and no inline raw-HTML
//      sinks in both source and compiled Fable output.
//
// Requires `pnpm run fable:app` to have produced `app/showcase/output/`.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/ColourDesignerProbes.js';
// @ts-expect-error untyped Fable output
import * as Pages from '../app/showcase/output/Pages.js';
// @ts-expect-error untyped Fable output
import * as Registry from '../app/showcase/output/Registry.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

interface StudioSummary {
  grammarId: string;
  grammarIds: string[];
  briefName: string;
  colourValueCount: number;
  cssVarCount: number;
  scopedCss: string;
  fullCss: string;
  themeJson: string;
  specJson: string;
  briefJson: string;
  verifyPassed: boolean;
  compilerErrorCount: number;
  bridgeViolationCount: number;
  chartFindingCount: number;
  lightChromePolarity: string;
  lightCanvasBg: string;
  lightChromeBg: string;
  brandFg: string;
  importStatus: string;
  compileError: string;
}

interface ManifestRoundTrip {
  decodedOk: boolean;
  decodedTokenCount: number;
  verifyPassed: boolean;
  violationCount: number;
  chartFindingCount: number;
  seededOk: boolean;
  seededName: string;
}

describe('Phase 3157 — Colour Designer Studio & multi-grammar compilation', () => {
  it('initialises on scientific-modernism with all three Apache-2.0 grammars and zero diagnostics', () => {
    const s = P.initState() as StudioSummary;
    expect(s.grammarId).toBe('scientific-modernism');
    expect(Array.from(s.grammarIds)).toEqual([
      'scientific-modernism',
      'fuaran-reference',
      'fuaran-warm-paper',
    ]);
    expect(s.verifyPassed).toBe(true);
    expect(s.compilerErrorCount).toBe(0);
    expect(s.bridgeViolationCount).toBe(0);
    expect(s.chartFindingCount).toBe(0);
    expect(s.colourValueCount).toBeGreaterThanOrEqual(1200);
    expect(s.cssVarCount).toBe(191);
    expect(s.lightChromePolarity).toBe('LightSurface');
    expect(s.compileError).toBe('');
  });

  it('switches cleanly to fuaran-warm-paper with an inverted DarkSurface Chrome rail', () => {
    const ref = P.tuneAndCompile('fuaran-reference', 205, 0.14, 0.0, 'Light') as StudioSummary;
    const warm = P.switchGrammar('fuaran-warm-paper') as StudioSummary;

    expect(ref.lightChromePolarity).toBe('LightSurface');
    expect(warm.grammarId).toBe('fuaran-warm-paper');
    expect(warm.verifyPassed).toBe(true);
    expect(warm.compilerErrorCount).toBe(0);
    expect(warm.bridgeViolationCount).toBe(0);
    expect(warm.lightChromePolarity).toBe('DarkSurface');
    expect(warm.lightCanvasBg).not.toBe(ref.lightCanvasBg);
    expect(warm.lightChromeBg).not.toBe(warm.lightCanvasBg);
  });

  it('emits scoped preview CSS under .cd-preview-stage (never :root) and supports Dark mode', () => {
    const light = P.tuneAndCompile('fuaran-warm-paper', 205, 0.14, 0.35, 'Light') as StudioSummary;
    const dark = P.tuneAndCompile('fuaran-warm-paper', 205, 0.14, 0.35, 'Dark') as StudioSummary;

    expect(light.verifyPassed).toBe(true);
    expect(light.scopedCss).toContain('.cd-preview-stage {');
    expect(light.scopedCss).toContain('.cd-preview-stage .fuaran-surface-chrome');
    expect(light.scopedCss).not.toContain(':root');
    expect(light.fullCss).toContain(':root {');

    expect(dark.verifyPassed).toBe(true);
    expect(dark.scopedCss).toContain('.cd-preview-stage.cd-preview-dark {');
    expect(dark.scopedCss).not.toContain(':root');
    expect(dark.brandFg).toBe(light.brandFg);
  });

  it('round-trips Compiler.toThemeManifest through Decode/Encode, ThemeBridge.verify, and Brief seeding', () => {
    for (const grammarId of ['scientific-modernism', 'fuaran-reference', 'fuaran-warm-paper']) {
      const rt = P.roundTripManifest(grammarId) as ManifestRoundTrip;
      expect(rt.decodedOk).toBe(true);
      expect(rt.decodedTokenCount).toBeGreaterThanOrEqual(160);
      expect(rt.verifyPassed).toBe(true);
      expect(rt.violationCount).toBe(0);
      expect(rt.chartFindingCount).toBe(0);
      expect(rt.seededOk).toBe(true);
      expect(rt.seededName.length).toBeGreaterThan(0);
    }
  });

  it('imports ChromaticBrief, ThemeSpecification, and ThemeManifest JSON client-side and refuses invalid JSON', () => {
    const warm = P.switchGrammar('fuaran-warm-paper') as StudioSummary;

    const fromBrief = P.importPayload(warm.briefJson) as StudioSummary;
    expect(fromBrief.grammarId).toBe('fuaran-warm-paper');
    expect(fromBrief.verifyPassed).toBe(true);
    expect(fromBrief.importStatus).toContain('Imported brief');

    const fromSpec = P.importPayload(warm.specJson) as StudioSummary;
    expect(fromSpec.grammarId).toBe('fuaran-warm-paper');
    expect(fromSpec.verifyPassed).toBe(true);
    expect(fromSpec.importStatus).toContain('Resolved ThemeSpecification');

    const fromManifest = P.importPayload(warm.themeJson) as StudioSummary;
    expect(fromManifest.verifyPassed).toBe(true);
    expect(fromManifest.importStatus).toContain('Seeded ChromaticBrief from ThemeManifest');

    const invalid = P.importPayload('{not valid json') as StudioSummary;
    expect(invalid.importStatus).toContain('Import refused');
  });
});

describe('Phase 3157 — Showcase registry & hash routing', () => {
  it('registers colour-designer in Registry under the intent pillar', () => {
    const entry = Registry.pageById('colour-designer') as { Id: string; Title: string } | undefined;
    expect(entry).toBeDefined();
    expect(entry?.Id).toBe('colour-designer');
    expect(entry?.Title).toBe('Colour Designer Studio');
  });

  it('routes both #/colour-designer and #/demo/colour-designer to DemoPage("colour-designer")', () => {
    const direct = Pages.parseHash('#/colour-designer');
    const demo = Pages.parseHash('#/demo/colour-designer');
    expect(direct).toEqual(demo);
    expect(JSON.stringify(direct)).toContain('colour-designer');
  });
});

describe('Phase 3157 — Zero egress, strict CSP & publication boundary', () => {
  const source = readFileSync(join(repoRoot, 'app/showcase/ColourDesignerPage.fs'), 'utf8');
  const probeSource = readFileSync(
    join(repoRoot, 'app/showcase/testing/ColourDesignerProbes.fs'),
    'utf8',
  );
  const generated = readFileSync(
    join(repoRoot, 'app/showcase/output/ColourDesignerPage.js'),
    'utf8',
  );

  it('is reading the real page and compiled module (positive control)', () => {
    expect(source).toContain('Studio.init');
    expect(source).toContain('ThemeBridge.verify');
    expect(generated).toContain('emitScopedPreviewCss');
    expect(generated.length).toBeGreaterThan(1000);
  });

  it('themes the preview by container scope, validated twice, with zero style sinks', () => {
    expect(source).not.toMatch(/Html\.style\b/);
    expect(source).toContain('Fuaran.withThemeScope scopes.Stage');
    expect(source).toContain('EmissionGrammar.isSafeThemeScopeValue');
    expect(source).toContain('scopes.Refused');
    expect(source).not.toMatch(/dangerouslySetInnerHTML/);
  });

  it('performs zero network egress, zero storage persistence, and names no http origin or local path', () => {
    for (const text of [generated, source, probeSource]) {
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

    const combined = `${source}\n${probeSource}`;
    expect(combined.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(combined.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(combined.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
