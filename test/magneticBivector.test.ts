// The Magnetic Bivector 3D showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/MagneticBivectorProbes.js';

import { insideViewBox, labelNamed, overlappingPairs, readDrawn } from './drawnLabels.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Magnetic Bivector – Lorentz contraction and mirror parity invariants', () => {
  it('keeps F perpendicular to v, in the plane of B, and covariant across wall mirror', () => {
    const [parity, ortho, planar, bDot] = Array.from(
      P.mbInvariants(0.0, 1.0, 'wall') as Float64Array,
    );
    expect(parity).toBeLessThan(1e-12);
    expect(ortho).toBeLessThan(1e-12);
    expect(planar).toBeLessThan(1e-12);
    // Wall mirror (x = 0, perpendicular to xy plane B) flips B's circulation: B' = -B.
    expect(bDot).toBeCloseTo(-1.0, 10);
  });

  it('preserves B circulation across floor mirror parallel to B (where an arrow would flip)', () => {
    const [parity, ortho, planar, bDot] = Array.from(
      P.mbInvariants(0.0, 1.0, 'floor') as Float64Array,
    );
    expect(parity).toBeLessThan(1e-12);
    expect(ortho).toBeLessThan(1e-12);
    expect(planar).toBeLessThan(1e-12);
    expect(bDot).toBeCloseTo(1.0, 10);
  });

  it('holds all invariants under tilted field and negative charge', () => {
    const [parity, ortho, planar] = Array.from(P.mbInvariants(0.65, -1.0, 'wall') as Float64Array);
    expect(parity).toBeLessThan(1e-12);
    expect(ortho).toBeLessThan(1e-12);
    expect(planar).toBeLessThan(1e-12);
  });
});

describe('Magnetic Bivector – GeometricAlgebraOps helical Screw compaction and inversion', () => {
  it('collapses 12 consecutive same-axis Screw ops to 1 and replays to the same point', () => {
    const [rawCount, compCount, chainOk, replayDiff] = Array.from(
      P.mbHelixCompaction(12) as Float64Array,
    );
    expect(rawCount).toBe(16); // 4 seed Adds + 12 Screws
    expect(compCount).toBe(5); // 4 seed Adds + 1 merged Screw
    expect(chainOk).toBe(1.0);
    expect(replayDiff).toBeLessThan(1e-11);
  });

  it('undoes a Screw op via GeometricOps.invert onto the SHA-256 chain', () => {
    const [dist, chainOk, len] = Array.from(P.mbInvertRoundtrip() as Float64Array);
    expect(dist).toBeLessThan(1e-12);
    expect(chainOk).toBe(1.0);
    expect(len).toBe(6); // 4 seed Adds + 1 Screw + 1 inverse Screw
  });

  it('walks backwards and forwards along the op stream via OpStream.replay', () => {
    const [tipCursor, midCursor, seedDist, tipDist] = Array.from(P.mbWalkStream() as Float64Array);
    expect(tipCursor).toBe(9); // 4 seed Adds + 5 Screws
    expect(midCursor).toBe(7); // stepped back 2
    expect(seedDist).toBeLessThan(1e-12);
    expect(tipDist).toBeLessThan(1e-12);
  });
});

describe('Magnetic Bivector – the labels a reader sees', () => {
  // Boxes: anchor, font size and the language tier's TextMetrics advance estimate (test/drawnLabels.ts).
  const labelsAfter = (steps: number) => readDrawn(P.mbLabelsAfterSteps(steps) as string[]);

  it('at the opening state, where the images lie on the originals, draws no label over another', () => {
    const drawn = labelsAfter(0);
    expect(overlappingPairs(drawn.labels)).toEqual([]);
    for (const label of drawn.labels) {
      expect(insideViewBox(label, drawn.viewBox), `"${label.text}" crosses the edge`).toBe(true);
    }
    // `q′` would sit on `q`: it moves one line down. `F′` would sit on `F = q(v⌋B)` and has no free line
    // beside it: it is withheld. `v′` points away from `v` and stays at its own place.
    const q = labelNamed(drawn, 'q');
    const qImage = labelNamed(drawn, 'q′');
    expect(qImage.top).toBeGreaterThanOrEqual(q.bottom);
    expect(drawn.labels.map((l) => l.text)).not.toContain('F′');
    labelNamed(drawn, 'F = q(v⌋B)');
    labelNamed(drawn, 'v′');
  });

  it('once the images separate, draws every primed label again, none over another', () => {
    // Four steps of the helix (120°) carry the particle well out of the wall mirror.
    const drawn = labelsAfter(4);
    expect(overlappingPairs(drawn.labels)).toEqual([]);
    for (const text of ['q', 'v', 'F = q(v⌋B)', 'q′', 'v′', 'F′']) {
      labelNamed(drawn, text);
    }
    for (const label of drawn.labels) {
      expect(insideViewBox(label, drawn.viewBox), `"${label.text}" crosses the edge`).toBe(true);
    }
  });
});

describe('Magnetic Bivector – pure Fuaran-UI, canonical wire, zero egress, publication boundary', () => {
  it('renders controls, verdicts and tables as Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/MagneticBivector.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toContain('OrbitStage');
    expect(pageSrc).toContain('open Fuaran.UI.Drawing3D');
  });

  it('delegates 3D projection and manipulation in Geo3D.fs to Fuaran.UI.Drawing3D with zero host drag handlers', () => {
    const geo3dSrc = readFileSync(join(repoRoot, 'app/showcase/Geo3D.fs'), 'utf8');
    expect(geo3dSrc).toContain('open Fuaran.UI.Drawing3D');
    expect(geo3dSrc).toContain('Project.toInteractiveDrawing');
    expect(geo3dSrc).toContain('Camera3D.manipulation');
    expect(geo3dSrc).not.toMatch(
      /OrbitStage|DepthShape|sortShapes|onPointerDown|onPointerMove|setPointerCapture|\[<Emit\b/,
    );
  });

  it('encodes the 3D scene as a canonical Drawing node with declarative Manipulation', () => {
    const wire = P.mbFigureWire() as string;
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
    expect(wire).toContain('Polygon');
    expect(wire).toContain('Line');
    expect(parsed.kind.manipulation?.x?.stateKey).toBe('mb-cam.yaw');
    expect(parsed.kind.manipulation?.y?.stateKey).toBe('mb-cam.pitch');
    expect(parsed.kind.manipulation?.panX?.stateKey).toBe('mb-cam.panX');
    expect(parsed.kind.manipulation?.panY?.stateKey).toBe('mb-cam.panY');
    expect(parsed.kind.manipulation?.zoom?.stateKey).toBe('mb-cam.zoom');
    expect(parsed.kind.manipulation?.reset).toBe(true);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/Geo3D.fs',
      'app/showcase/MagneticBivector.fs',
      'app/showcase/testing/MagneticBivectorProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/magneticBivector.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
