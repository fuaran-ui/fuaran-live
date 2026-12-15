// Phase 3110 – 3D Viewport & Handles (domain-neutral Fuaran.UI.Drawing3D CAD preview),
// exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/Viewport3DProbes.js';

import { insideViewBox, labelNamed, overlappingPairs, readDrawn } from './drawnLabels.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('3D Viewport & Handles – parametric structural portal frame & 2D handle reshaping', () => {
  it('computes exact structural dimensions and member count for the default 2-bay frame', () => {
    const [
      span,
      eaveHeight,
      ridgeHeight,
      bayDepth,
      roofPitchDeg,
      rafterLength,
      footprintArea,
      roofSurfaceArea,
      totalMemberLength,
      memberCount,
    ] = Array.from(P.vp3dInitialMetrics() as Float64Array);

    const expectedRafter = Math.hypot(3.6, 1.5);
    const expectedPitch = (Math.atan2(1.5, 3.6) * 180) / Math.PI;
    const expectedTotalLen = 2 * 2.8;

    expect(span).toBeCloseTo(7.2, 10);
    expect(eaveHeight).toBeCloseTo(2.6, 10);
    expect(ridgeHeight).toBeCloseTo(4.1, 10);
    expect(bayDepth).toBeCloseTo(2.8, 10);
    expect(roofPitchDeg).toBeCloseTo(expectedPitch, 10);
    expect(rafterLength).toBeCloseTo(expectedRafter, 10);
    expect(footprintArea).toBeCloseTo(7.2 * expectedTotalLen, 10);
    expect(roofSurfaceArea).toBeCloseTo(2 * expectedRafter * expectedTotalLen, 10);
    expect(memberCount).toBe(46);
    expect(totalMemberLength).toBeGreaterThan(100);
  });

  it('round-trips default frame parameters through 2D handle coordinates without drift', () => {
    const [span, eaveHeight, ridgeRise, bayDepth, bays] = Array.from(
      P.vp3dHandleRoundTrip() as Float64Array,
    );
    expect(span).toBeCloseTo(7.2, 10);
    expect(eaveHeight).toBeCloseTo(2.6, 10);
    expect(ridgeRise).toBeCloseTo(1.5, 10);
    expect(bayDepth).toBeCloseTo(2.8, 10);
    expect(bays).toBe(2);
  });

  it('reshapes span, eave, ridge, pitch, bay depth, and member count from 2D handle coordinates', () => {
    const baseline = Array.from(P.vp3dInitialMetrics() as Float64Array);
    // eaveX = 83.0 -> halfSpan = 4.4 (span 8.8m); eaveY = 33.5 -> eave 3.0m;
    // ridgeY = 18.5 -> ridge 5.0m (rise 2.0m); bayX = 66.0 -> bayDepth 3.8m; bays = 3.
    const [span, eaveHeight, ridgeHeight, bayDepth, roofPitchDeg, totalMemberLength, memberCount] =
      Array.from(P.vp3dReshapeFromHandles(83.0, 33.5, 18.5, 66.0, 3) as Float64Array);

    expect(span).toBeCloseTo(8.8, 10);
    expect(eaveHeight).toBeCloseTo(3.0, 10);
    expect(ridgeHeight).toBeCloseTo(5.0, 10);
    expect(bayDepth).toBeCloseTo(3.8, 10);
    expect(roofPitchDeg).toBeCloseTo((Math.atan2(2.0, 4.4) * 180) / Math.PI, 10);
    expect(memberCount).toBe(59);
    expect(totalMemberLength).toBeGreaterThan(baseline[8] ?? 0);
  });
});

describe('3D Viewport & Handles – Perspective, Orthographic, Target pan, and orbit drag polarity', () => {
  it('shows perspective foreshortening vs exact parallel orthographic projection', () => {
    const [
      perspFrontX = Number.NaN,
      perspRearX = Number.NaN,
      orthoFrontX = Number.NaN,
      orthoRearX = Number.NaN,
    ] = Array.from(P.vp3dProjectionForeshortening() as Float64Array);
    expect(perspFrontX).toBeGreaterThan(perspRearX + 1.0);
    expect(Math.abs(orthoFrontX - orthoRearX)).toBeLessThan(1e-9);
  });

  it('rotates the front of the 3D frame in the drag direction on both axes (Perspective and Orthographic)', () => {
    const [perspDsxRight, perspDsyDown, orthoDsxRight, orthoDsyDown, sensX, sensY] = Array.from(
      P.vp3dOrbitDragResponse() as Float64Array,
    );
    expect(sensX).toBeLessThan(0);
    expect(sensY).toBeGreaterThan(0);
    expect(perspDsxRight).toBeGreaterThan(0.5);
    expect(perspDsyDown).toBeGreaterThan(0.5);
    expect(orthoDsxRight).toBeGreaterThan(0.5);
    expect(orthoDsyDown).toBeGreaterThan(0.5);
  });

  it('shifts Camera3D.Target in camera space when panning and moves projected screen points', () => {
    const [targetShiftDist, dsx = Number.NaN, dsy = Number.NaN] = Array.from(
      P.vp3dTargetPanShift() as Float64Array,
    );
    expect(targetShiftDist).toBeCloseTo(Math.hypot(1.5, 0.75), 10);
    expect(Math.hypot(dsx, dsy)).toBeGreaterThan(1.0);
  });
});

describe('3D Viewport & Handles – canonical wire for 3D Manipulation and 2D Handles', () => {
  it('encodes Perspective and Orthographic 3D scenes as canonical Drawing nodes with 5-channel Manipulation', () => {
    const perspWire = P.vp3dPerspectiveWire() as string;
    const orthoWire = P.vp3dOrthographicWire() as string;
    const wireModeWire = P.vp3dWireframeWire() as string;

    expect(perspWire).not.toBe(orthoWire);
    expect(perspWire).toContain('Polygon');
    expect(orthoWire).toContain('Polygon');
    expect(wireModeWire).not.toBe(perspWire);

    for (const wire of [perspWire, orthoWire]) {
      const parsed = JSON.parse(wire) as {
        kind: {
          $type: string;
          manipulation?: {
            x?: { stateKey: string; sensitivity?: number };
            y?: { stateKey: string; sensitivity?: number };
            panX?: { stateKey: string };
            panY?: { stateKey: string };
            zoom?: { stateKey: string };
            reset?: boolean;
          };
        };
      };
      expect(parsed.kind.$type).toBe('Drawing');
      expect(parsed.kind.manipulation?.x?.stateKey).toBe('vp3d-cam.yaw');
      expect(parsed.kind.manipulation?.y?.stateKey).toBe('vp3d-cam.pitch');
      expect(parsed.kind.manipulation?.x?.sensitivity).toBeLessThan(0);
      expect(parsed.kind.manipulation?.y?.sensitivity).toBeGreaterThan(0);
      expect(parsed.kind.manipulation?.panX?.stateKey).toBe('vp3d-cam.panX');
      expect(parsed.kind.manipulation?.panY?.stateKey).toBe('vp3d-cam.panY');
      expect(parsed.kind.manipulation?.zoom?.stateKey).toBe('vp3d-cam.zoom');
      expect(parsed.kind.manipulation?.reset).toBe(true);
    }
  });

  it('encodes the linked 2D elevation Drawing with three declarative Handles bound to StateStore keys', () => {
    const wire = P.vp3dElevationWire() as string;
    const parsed = JSON.parse(wire) as {
      kind: {
        $type: string;
        handles?: Array<{
          id: string;
          xStateKey?: string;
          yStateKey?: string;
          xBounds?: { min: number; max: number };
          yBounds?: { min: number; max: number };
        }>;
      };
    };

    expect(parsed.kind.$type).toBe('Drawing');
    expect(parsed.kind.handles).toHaveLength(3);
    const byId = new Map((parsed.kind.handles ?? []).map((h) => [h.id, h]));

    const ridge = byId.get('ridge-handle');
    expect(ridge?.xStateKey).toBeUndefined();
    expect(ridge?.yStateKey).toBe('vp3d.profile.ridgeY');
    expect(ridge?.yBounds).toEqual({ min: 9.5, max: 38 });

    const eave = byId.get('eave-handle');
    expect(eave?.xStateKey).toBe('vp3d.profile.eaveX');
    expect(eave?.yStateKey).toBe('vp3d.profile.eaveY');
    expect(eave?.xBounds).toEqual({ min: 65, max: 87.5 });
    expect(eave?.yBounds).toEqual({ min: 26, max: 44 });

    const bay = byId.get('bay-handle');
    expect(bay?.xStateKey).toBe('vp3d.profile.bayX');
    expect(bay?.yStateKey).toBeUndefined();
    expect(bay?.xBounds).toEqual({ min: 26, max: 74 });
  });
});

describe('3D Viewport & Handles – the labels a reader sees at the opening view', () => {
  // Boxes: anchor, font size and the language tier's TextMetrics advance estimate (test/drawnLabels.ts).
  it('draws `Ridge 4.10 m` end-anchored inside the drawing, and every label inside it, none over another', () => {
    const drawn = readDrawn(P.vp3dOpeningLabels() as string[]);
    expect(drawn.viewBox).toEqual({ minX: 0, minY: 0, width: 100, height: 68 });

    const ridge = labelNamed(drawn, 'Ridge 4.10 m');
    expect(ridge.anchor).toBe('end');
    expect(ridge.x).toBeCloseTo(79.416, 3);
    expect(insideViewBox(ridge, drawn.viewBox)).toBe(true);

    for (const label of drawn.labels) {
      expect(insideViewBox(label, drawn.viewBox), `"${label.text}" crosses the edge`).toBe(true);
    }
    expect(overlappingPairs(drawn.labels)).toEqual([]);
  });
});

describe('3D Viewport & Handles – pure Fuaran-UI, domain neutrality, zero egress, publication boundary', () => {
  const fsFiles = ['app/showcase/Viewport3D.fs', 'app/showcase/testing/Viewport3DProbes.fs'];

  it('uses 100% pure Fuaran.UI nodes with zero raw Html elements or custom host drag interop', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/Viewport3D.fs'), 'utf8');
    expect(pageSrc).toContain('open Fuaran.UI.Drawing3D');
    expect(pageSrc).toContain('Camera3D.orientYawPitch');
    expect(pageSrc).toContain('ProjectionMode.Perspective');
    expect(pageSrc).toContain('ProjectionMode.Orthographic');
    expect(pageSrc).toContain('Project.toInteractiveDrawing');
    expect(pageSrc).toContain('Fuaran.withHandles');
    expect(pageSrc).toContain('Fuaran.drawingHandle');
    expect(pageSrc).toContain('Action.setState');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).not.toMatch(/\bAction\.dispatch\b/);
    expect(pageSrc).not.toMatch(
      /onPointerDown|onPointerMove|onPointerUp|onPointerCancel|onKeyDown/,
    );
    expect(pageSrc).not.toMatch(/setPointerCapture|getScreenCTM|getBoundingClientRect|DOMPoint/);
    expect(pageSrc).not.toMatch(/\[<Emit\b/);
  });

  it('contains zero conformal geometric algebra imports or vocabulary in F# sources', () => {
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    const forbidden =
      /\b(CGA|Geo3D|GeometricAlgebra|GeometricAlgebraOps|conformal|multivector|rotor|bivector|trivector|versor|pseudoscalar|blade)\b|Cl\s*\(\s*4\s*,\s*1\s*\)/gi;
    expect(fsText.match(forbidden) ?? []).toEqual([]);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allFiles = [...fsFiles, 'test/viewport3D.test.ts'];
    const allText = allFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);

    const denyPatterns = (process.env['FUARAN_DENY_LIST'] ?? '')
      .split(/[\r\n,]+/)
      .map((line) => line.trim())
      .filter((line) => line.length > 0 && !line.startsWith('#'));

    if (denyPatterns.length > 0) {
      const lower = allText.toLowerCase();
      const hits = denyPatterns
        .map((pattern, index) => ({ index, hit: new RegExp(pattern, 'i').test(lower) }))
        .filter((row) => row.hit)
        .map((row) => `deny-list entry #${row.index + 1}`);
      expect(hits).toEqual([]);
    }
  });
});
