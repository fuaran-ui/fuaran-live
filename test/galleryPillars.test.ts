// Gallery six-pillar structure, routing, and featured-tour invariants.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as Pillars from '../app/showcase/output/Pillars.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Showcase gallery — six-pillar information architecture', () => {
  it('exposes all six pillars with unique slugs, concise nav labels, titles, and blurbs', () => {
    const all = Array.from(Pillars.allPillars as Iterable<unknown>);
    const slugs = all.map((p) => Pillars.pillarSlug(p) as string);
    const navLabels = all.map((p) => Pillars.pillarNavLabel(p) as string);
    const titles = all.map((p) => Pillars.pillarTitle(p) as string);
    const blurbs = all.map((p) => Pillars.pillarBlurb(p) as string);

    expect(slugs).toEqual(['value', 'wire', 'machine', 'intent', 'compute', 'visual']);
    expect(navLabels).toEqual(['Value', 'Wire', 'Machine', 'Intent', 'Compute', 'Visualisation']);
    expect(new Set(titles).size).toBe(6);
    for (const b of blurbs) {
      expect(b.length).toBeGreaterThan(40);
    }
    for (const s of slugs) {
      expect(Pillars.pillarBySlug(s)).toBeDefined();
    }
    expect(Pillars.pillarBySlug('nonexistent')).toBeUndefined();
  });

  it('registers all 67 exhibits across the six pillars with unique ids and one featured exhibit per pillar', () => {
    const src = readFileSync(join(repoRoot, 'app/showcase/Registry.fs'), 'utf8');
    const entryRe =
      /^\s*page\s*\n\s*"([^"]+)"\s*\n\s*"[^"]+"\s*\n\s*Pillar\.(\w+)\s*\n\s*(?:None|g\w+)\s*\n\s*(true|false)/gm;

    const entries: Array<{ id: string; pillar: string; featured: boolean }> = [];
    for (const m of src.matchAll(entryRe)) {
      const id = m[1];
      const pillar = m[2];
      if (id && pillar) {
        entries.push({ id, pillar, featured: m[3] === 'true' });
      }
    }

    expect(entries.length).toBe(67);
    expect(new Set(entries.map((e) => e.id)).size).toBe(67);

    const byPillar = new Map<string, typeof entries>();
    for (const e of entries) {
      const list = byPillar.get(e.pillar) ?? [];
      list.push(e);
      byPillar.set(e.pillar, list);
    }

    expect(Array.from(byPillar.keys()).sort()).toEqual([
      'Compute',
      'Intent',
      'Machine',
      'Value',
      'Visual',
      'Wire',
    ]);

    for (const [pillar, list] of byPillar) {
      expect(list.length, `pillar ${pillar} count`).toBeGreaterThanOrEqual(7);
      const featured = list.filter((e) => e.featured);
      expect(featured.length, `pillar ${pillar} featured count`).toBe(1);
    }

    // Spot-check key placements across the pillars.
    const pillarOf = (id: string) => entries.find((e) => e.id === id)?.pillar;
    expect(pillarOf('living-sheet')).toBe('Compute');
    expect(pillarOf('show-your-working')).toBe('Compute');
    expect(pillarOf('pivot-sandbox')).toBe('Compute');
    expect(pillarOf('scenario-desk')).toBe('Compute');
    expect(pillarOf('seeded-reproducibility')).toBe('Compute');
    expect(pillarOf('solver-and-units-bench')).toBe('Compute');
    expect(pillarOf('git-for-pipelines')).toBe('Compute');
    expect(pillarOf('chart-atlas')).toBe('Visual');
    expect(pillarOf('chart-as-data')).toBe('Visual');
    expect(pillarOf('chart-handles')).toBe('Visual');
    expect(pillarOf('chart-explorer')).toBe('Visual');
    expect(pillarOf('charts-3d')).toBe('Visual');
    expect(pillarOf('drag-the-curve')).toBe('Visual');
    expect(pillarOf('geometry')).toBe('Visual');
    expect(pillarOf('viewport-3d')).toBe('Visual');
    expect(pillarOf('magnetic-bivector')).toBe('Visual');
    expect(pillarOf('method-of-images')).toBe('Visual');
    expect(pillarOf('wavefront-trilateration')).toBe('Visual');
    expect(pillarOf('bounded-programs')).toBe('Machine');
    expect(pillarOf('repair-bench')).toBe('Machine');
    expect(pillarOf('egress-firewall')).toBe('Machine');
    expect(pillarOf('colour-designer')).toBe('Intent');
    expect(pillarOf('design-independence')).toBe('Intent');
  });
});
