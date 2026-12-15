// Method of Images 3D showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/MethodOfImagesProbes.js';

import { insideViewBox, labelNamed, overlappingPairs, readDrawn } from './drawnLabels.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Method of Images – Kelvin spherical inversion s X̂ s⁻¹ in Cl(4,1)', () => {
  it('computes the exact Kelvin image charge and makes grounded-shell potential vanish', () => {
    const [ix, iy, iz, qp, surfRes, invCircleR, invSphereR] = Array.from(
      P.miInitialAnalysis() as Float64Array,
    );
    // Charge at (2.55, 0.35, 0.25), sphere radius R = 1.35: d² = 6.6875, factor = R²/d² = 1.8225/6.6875
    const d2 = 2.55 * 2.55 + 0.35 * 0.35 + 0.25 * 0.25;
    const r = 1.35;
    const factor = (r * r) / d2;
    expect(ix).toBeCloseTo(2.55 * factor, 10);
    expect(iy).toBeCloseTo(0.35 * factor, 10);
    expect(iz).toBeCloseTo(0.25 * factor, 10);
    expect(qp).toBeCloseTo(-r / Math.sqrt(d2), 10);
    expect(surfRes).toBeLessThan(1e-12);
    // Inverted line is a round circle through the origin; inverted plane is a round sphere through the origin.
    expect(invCircleR).toBeGreaterThan(0.2);
    expect(invSphereR).toBeCloseTo((r * r) / (2 * 2.55), 8);
  });

  it('flips Sphere.side and sends the image outside when the charge moves inside the sphere', () => {
    const [before, after, imgWhere] = Array.from(P.miCrossBoundary() as string[]);
    expect(before).toBe('Outside');
    expect(after).toBe('Inside');
    expect(imgWhere).toBe('outside');
  });
});

describe('Method of Images – GeometricAlgebraOps compaction and NotInvertible(Remove)', () => {
  it('merges consecutive Translates via compact and refuses invert on Remove cleanly', () => {
    const [rawLen, compLen, refusal, chainStatus] = Array.from(P.miOpsAndRefusal() as string[]);
    expect(Number(rawLen)).toBe(7); // 4 seed Adds + 3 Translates
    expect(Number(compLen)).toBe(5); // 4 seed Adds + 1 merged Translate
    expect(refusal).toContain('NotInvertible(Remove)');
    expect(chainStatus).toBe('ok');
  });
});

describe('Method of Images – the labels a reader sees at the opening state', () => {
  // Boxes: anchor, font size and the language tier's TextMetrics advance estimate (test/drawnLabels.ts).
  it('draws the `e₃` caption inside the drawing, and every label inside it, none over another', () => {
    const drawn = readDrawn(P.miOpeningLabels() as string[]);
    const e3 = labelNamed(drawn, 'e₃');
    expect(e3.y).toBeCloseTo(3.36, 3);
    expect(insideViewBox(e3, drawn.viewBox)).toBe(true);

    for (const label of drawn.labels) {
      expect(insideViewBox(label, drawn.viewBox), `"${label.text}" crosses the edge`).toBe(true);
    }
    expect(overlappingPairs(drawn.labels)).toEqual([]);
  });
});

describe('Method of Images – pure Fuaran-UI, canonical wire, zero egress, publication boundary', () => {
  it('renders controls, verdicts and tables as Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/MethodOfImages.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toContain('OrbitStage');
    expect(pageSrc).toContain('open Fuaran.UI.Drawing3D');
  });
  it('encodes the 3D scene as a canonical Drawing node with declarative Manipulation', () => {
    const wire = P.miFigureWire() as string;
    const parsed = JSON.parse(wire) as {
      kind: {
        $type: string;
        manipulation?: {
          x?: { stateKey: string };
          y?: { stateKey: string };
          panX?: { stateKey: string };
          panY?: { stateKey: string };
          zoom?: { stateKey: string };
          reset?: boolean;
        };
      };
    };
    expect(typeof parsed).toBe('object');
    expect(parsed.kind.$type).toBe('Drawing');
    expect(wire).toContain('Circle');
    expect(wire).toContain('Line');
    expect(parsed.kind.manipulation?.x?.stateKey).toBe('mi-cam.yaw');
    expect(parsed.kind.manipulation?.y?.stateKey).toBe('mi-cam.pitch');
    expect(parsed.kind.manipulation?.panX?.stateKey).toBe('mi-cam.panX');
    expect(parsed.kind.manipulation?.panY?.stateKey).toBe('mi-cam.panY');
    expect(parsed.kind.manipulation?.zoom?.stateKey).toBe('mi-cam.zoom');
    expect(parsed.kind.manipulation?.reset).toBe(true);
  });

  it('rotates the front of the 3D scene in the same direction as both horizontal and vertical drag', () => {
    const [dsxRight, dsyDown, sensX, sensY] = Array.from(P.miOrbitDragResponse() as Float64Array);
    expect(sensX).toBeGreaterThan(0);
    expect(sensY).toBeGreaterThan(0);
    expect(dsxRight).toBeGreaterThan(0.5);
    expect(dsyDown).toBeGreaterThan(0.5);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/MethodOfImages.fs',
      'app/showcase/testing/MethodOfImagesProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/methodOfImages.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
