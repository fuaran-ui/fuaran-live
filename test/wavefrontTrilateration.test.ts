// Wavefront Trilateration 3D showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/WavefrontTrilaterationProbes.js';

import { insideViewBox, labelNamed, readDrawn } from './drawnLabels.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Wavefront Trilateration – 3D Sphere.meet -> Circle -> Blade.meet -> PointPair', () => {
  it('classifies Real (R = 1.85), Tangent (R = 1.23), Imaginary (R = 1.21) and early (R = 0.95)', () => {
    const [fixReal, cReal, r2Real] = Array.from(P.wtClassifyAt(1.85) as string[]);
    expect(fixReal).toBe('Real');
    expect(cReal).toBe('Round (Real)');
    expect(Number(r2Real)).toBeGreaterThan(1.0);

    const [fixTan, cTan, r2Tan] = Array.from(P.wtClassifyAt(1.23) as string[]);
    expect(fixTan).toBe('Tangent');
    expect(cTan).toBe('Round (Real)');
    expect(Math.abs(Number(r2Tan))).toBeLessThan(1e-5);

    const [fixImag, cImag, r2Imag] = Array.from(P.wtClassifyAt(1.21) as string[]);
    expect(fixImag).toBe('Imaginary');
    expect(cImag).toBe('Round (Real)');
    expect(Number(r2Imag)).toBeLessThan(0);

    const [fixEarly, cEarly] = Array.from(P.wtClassifyAt(0.95) as string[]);
    expect(fixEarly).toBe('Imaginary');
    expect(cEarly).toBe('Round (Imaginary)');
  });
});

describe('Wavefront Trilateration – GeometricAlgebraOps Scale, invert, compact & refusal', () => {
  it('compacts consecutive Translates, rewinds Scale via invert, and refuses Scale ×0 cleanly', () => {
    const [rawLen, compLen, refusal, chainStatus] = Array.from(P.wtStreamLifecycle() as string[]);
    expect(Number(rawLen)).toBe(7); // 4 seed Adds + 3 Translates on e3
    expect(Number(compLen)).toBe(5); // 4 seed Adds + 1 merged Translate
    expect(refusal).toContain('NonPositiveFactor');
    expect(chainStatus).toBe('ok');
  });
});

describe('Wavefront Trilateration – the labels a reader sees at the opening state', () => {
  // Boxes: anchor, font size and the language tier's TextMetrics advance estimate (test/drawnLabels.ts).
  it('draws the `e₃` caption inside the drawing, and every label inside it', () => {
    const drawn = readDrawn(P.wtOpeningLabels() as string[]);
    const e3 = labelNamed(drawn, 'e₃');
    expect(e3.y).toBeCloseTo(3.36, 3);
    expect(insideViewBox(e3, drawn.viewBox)).toBe(true);

    for (const label of drawn.labels) {
      expect(insideViewBox(label, drawn.viewBox), `"${label.text}" crosses the edge`).toBe(true);
    }
  });
});

describe('Wavefront Trilateration – pure Fuaran-UI, canonical wire, zero egress, publication boundary', () => {
  it('renders controls, verdicts and tables as Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/WavefrontTrilateration.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toContain('OrbitStage');
    expect(pageSrc).toContain('open Fuaran.UI.Drawing3D');
  });
  it('encodes the 3D scene as a canonical Drawing node with declarative Manipulation', () => {
    const wire = P.wtFigureWire() as string;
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
    expect(parsed.kind.manipulation?.x?.stateKey).toBe('wt-cam.yaw');
    expect(parsed.kind.manipulation?.y?.stateKey).toBe('wt-cam.pitch');
    expect(parsed.kind.manipulation?.panX?.stateKey).toBe('wt-cam.panX');
    expect(parsed.kind.manipulation?.panY?.stateKey).toBe('wt-cam.panY');
    expect(parsed.kind.manipulation?.zoom?.stateKey).toBe('wt-cam.zoom');
    expect(parsed.kind.manipulation?.reset).toBe(true);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/WavefrontTrilateration.fs',
      'app/showcase/testing/WavefrontTrilaterationProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/wavefrontTrilateration.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
