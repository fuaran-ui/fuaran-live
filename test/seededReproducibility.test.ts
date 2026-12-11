// Seeded Reproducibility Lab showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/SeededReproducibilityProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Seeded Reproducibility Lab – deterministic SHA-256 replay', () => {
  it('reproduces identical SHA-256 digests for equal seeds and diverges on seed change', () => {
    const h1 = P.srFingerprint(42, 3, 200, 0.05) as string;
    const h2 = P.srFingerprint(42, 3, 200, 0.05) as string;
    const hShift = P.srFingerprint(43, 3, 200, 0.05) as string;
    const hAlt = P.srFingerprint(1337, 3, 200, 0.05) as string;

    expect(h1).toMatch(/^[0-9a-f]{64}$/);
    expect(h2).toBe(h1);
    expect(hShift).toMatch(/^[0-9a-f]{64}$/);
    expect(hShift).not.toBe(h1);
    expect(hAlt).not.toBe(h1);
    expect(hAlt).not.toBe(hShift);
  });

  it('produces identical canonical compute bytes on repeated evaluations of the same seed', () => {
    const b1 = P.srCanonicalBytes(42, 3) as string;
    const b2 = P.srCanonicalBytes(42, 3) as string;
    const parsed = JSON.parse(b1) as { seed: string; k: number; replicates: number };

    expect(b2).toBe(b1);
    expect(parsed.seed).toBe('42');
    expect(parsed.k).toBe(3);
    expect(parsed.replicates).toBe(200);
  });
});

describe('Seeded Reproducibility Lab – DataFrame KMeans and typed k > rows refusal', () => {
  it('clusters all 18 observations deterministically with valid centroids and silhouette', () => {
    const summary = Array.from(P.srKMeansSummary(42, 3) as string[]);
    expect(summary[0]).toBe('ok');
    expect(Number(summary[1])).toBe(3); // k
    expect(Number(summary[2])).toBeGreaterThanOrEqual(1); // iterations
    expect(Number(summary[3])).toBeGreaterThan(0); // withinSS
    expect(summary[4]).toBe('true'); // converged
    expect(Number(summary[5])).toBeGreaterThan(0.4); // silhouette for 3 clean clusters
    expect(Number(summary[6])).toBe(18); // assigned rows
    expect(Number(summary[7])).toBe(3); // centroids
    expect(Number(summary[8])).toBe(18); // sum of cluster sizes

    const a1 = Array.from(P.srKMeansAssignments(42, 3) as Int32Array);
    const a2 = Array.from(P.srKMeansAssignments(42, 3) as Int32Array);
    expect(a1).toHaveLength(18);
    expect(a2).toEqual(a1);
    for (const c of a1) {
      expect(c).toBeGreaterThanOrEqual(1);
      expect(c).toBeLessThanOrEqual(3);
    }
  });

  it('refuses k > available rows with KMeansError and keeps hashing deterministically', () => {
    const refused = Array.from(P.srKMeansSummary(42, 20) as string[]);
    expect(refused[0]).toBe('error');
    expect(refused[1]).toContain('k is 20');
    expect(refused[1]).toContain('18 rows');

    const emptyAssign = Array.from(P.srKMeansAssignments(42, 20) as Int32Array);
    expect(emptyAssign).toHaveLength(0);

    const h1 = P.srFingerprint(42, 20, 200, 0.05) as string;
    const h2 = P.srFingerprint(42, 20, 200, 0.05) as string;
    expect(h1).toMatch(/^[0-9a-f]{64}$/);
    expect(h2).toBe(h1);
  });
});

describe('Seeded Reproducibility Lab – Bootstrap CI, SplitMix64 Rng, and Distributions', () => {
  it('computes ordered bootstrap percentile intervals that widen as alpha decreases', () => {
    const b90 = Array.from(P.srBootstrapSummary(42, 200, 0.1) as Float64Array);
    const b95 = Array.from(P.srBootstrapSummary(42, 200, 0.05) as Float64Array);
    const b99 = Array.from(P.srBootstrapSummary(42, 200, 0.01) as Float64Array);

    expect(b95).toHaveLength(12); // 3 aggregates * (estimate, stdError, lower, upper)
    for (let i = 0; i < 3; i += 1) {
      const base = i * 4;
      const est = b95[base]!;
      const se = b95[base + 1]!;
      const lo95 = b95[base + 2]!;
      const hi95 = b95[base + 3]!;
      expect(se).toBeGreaterThan(0);
      expect(lo95).toBeLessThan(est);
      expect(est).toBeLessThan(hi95);

      const width90 = b90[base + 3]! - b90[base + 2]!;
      const width99 = b99[base + 3]! - b99[base + 2]!;
      expect(width99).toBeGreaterThanOrEqual(width90);
    }
  });

  it('draws replay-identical SplitMix64 streams that change when the seed changes', () => {
    const w42a = Array.from(P.srRngWords(42) as string[]);
    const w42b = Array.from(P.srRngWords(42) as string[]);
    const w43 = Array.from(P.srRngWords(43) as string[]);
    expect(w42a).toHaveLength(6);
    expect(w42b).toEqual(w42a);
    expect(w43).not.toEqual(w42a);
    for (const hex of w42a) {
      expect(hex).toMatch(/^[0-9a-f]{16}$/);
    }

    const unis = Array.from(P.srRngUniforms(42) as Float64Array);
    expect(unis).toHaveLength(6);
    for (const u of unis) {
      expect(u).toBeGreaterThanOrEqual(0);
      expect(u).toBeLessThan(1);
    }

    const idxs = Array.from(P.srRngBelow(42) as Int32Array);
    expect(idxs).toHaveLength(6);
    for (const idx of idxs) {
      expect(idx).toBeGreaterThanOrEqual(0);
      expect(idx).toBeLessThan(18);
    }
  });

  it('evaluates Normal, ChiSquare, and FisherF quantiles with tight CDF residuals', () => {
    const [normRes, normCrit, normMed] = Array.from(
      P.srDistRoundTrip('Normal', 6, 12) as Float64Array,
    );
    expect(normRes).toBeLessThan(1e-10);
    expect(normCrit).toBeCloseTo(1.959963984540054, 10);
    expect(normMed).toBeCloseTo(0, 12);

    const [chiRes, chiCrit, chiMed] = Array.from(
      P.srDistRoundTrip('ChiSquare', 6, 12) as Float64Array,
    );
    expect(chiRes).toBeLessThan(1e-10);
    expect(chiCrit).toBeGreaterThan(chiMed ?? 0);
    expect(chiMed).toBeGreaterThan(0);

    const [fRes, fCrit, fMed] = Array.from(P.srDistRoundTrip('FisherF', 6, 12) as Float64Array);
    expect(fRes).toBeLessThan(1e-10);
    expect(fCrit).toBeGreaterThan(fMed ?? 0);
    expect(fMed).toBeGreaterThan(0);
  });
});

describe('Seeded Reproducibility Lab – pure Fuaran-UI, wire, zero egress, boundary', () => {
  it('renders controls, verdicts, and tables as Fuaran.UI nodes with zero raw Html', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/SeededReproducibility.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toMatch(/Phase\s+\d+/i);
    expect(pageSrc).toContain('DataFrame.evalPipeline');
    expect(pageSrc).toContain('Fuaran.drawingSpec');
  });

  it('encodes the SVG scatter and bootstrap CI figure as a canonical Drawing node', () => {
    const wire = P.srFigureWire(42, 3) as string;
    const parsed = JSON.parse(wire) as {
      id: string;
      kind: {
        $type: string;
        viewBox: { width: number; height: number };
        shapes: unknown[];
      };
    };
    expect(parsed.id).toBe('seeded-reproducibility-figure');
    expect(parsed.kind.$type).toBe('Drawing');
    expect(parsed.kind.viewBox.width).toBe(100);
    expect(parsed.kind.viewBox.height).toBe(58);
    expect(parsed.kind.shapes.length).toBeGreaterThan(30);
    expect(wire).toContain('Circle');
    expect(wire).toContain('Line');
    expect(wire).toContain('Rectangle');
    expect(wire).toContain('Polygon');
    expect(wire).toContain('Label');

    const refusedWire = P.srFigureWire(42, 20) as string;
    expect(refusedWire).toContain('KMeansError: typed refusal');
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/SeededReproducibility.fs',
      'app/showcase/testing/SeededReproducibilityProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/seededReproducibility.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
