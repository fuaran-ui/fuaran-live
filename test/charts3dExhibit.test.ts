// Three-Axis Charts showcase exhibit (Fuaran.UI.Charts3D, Phase 3264), exercised headlessly.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/Charts3DPageProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Three-Axis Charts exhibit (Fuaran.UI.Charts3D)', () => {
  it('lowers Data3D.Surface (ByValue, Shaded, and Missing/Withheld gaps) cleanly to validated Drawing nodes', () => {
    const [ok, summary = '', keys, rows, shapes, valid] = Array.from(
      P.c3dInspectMode('surface') as string[],
    );
    expect(ok).toBe('true');
    expect(valid).toBe('true');
    expect(keys).toBe('c3d.turn.yaw,c3d.turn.pitch');
    expect(Number(rows)).toBe(81);
    expect(Number(shapes)).toBeGreaterThan(40);
    expect(summary.toLowerCase()).toContain('missing');
    expect(summary.toLowerCase()).toContain('withheld');

    const [shadedOk, , , , shadedShapes, shadedValid] = Array.from(
      P.c3dInspectMode('surface-shaded') as string[],
    );
    expect(shadedOk).toBe('true');
    expect(shadedValid).toBe('true');
    expect(Number(shadedShapes)).toBeGreaterThan(40);
  });

  it('lowers Data3D.Points (4D coloured cloud with withheld batches) with stems and summary disclosure', () => {
    const [ok, summary = '', keys, rows, shapes, valid] = Array.from(
      P.c3dInspectMode('points') as string[],
    );
    expect(ok).toBe('true');
    expect(valid).toBe('true');
    expect(keys).toBe('c3d.turn.yaw,c3d.turn.pitch');
    expect(Number(rows)).toBe(32);
    expect(Number(shapes)).toBeGreaterThan(30);
    expect(summary.toLowerCase()).toContain('withheld');
  });

  it('lowers Data3D.Slice across X, Y, and Z axes with marched d = 0 contour lines and inside counts', () => {
    for (const mode of ['slice-x', 'slice-y', 'slice-z']) {
      const [ok, summary = '', , rows, shapes, valid] = Array.from(
        P.c3dInspectMode(mode) as string[],
      );
      expect(ok, mode).toBe('true');
      expect(valid, mode).toBe('true');
      expect(Number(rows), mode).toBe(289);
      expect(Number(shapes), mode).toBeGreaterThan(100);
      expect(summary.toLowerCase(), mode).toContain('inside');
    }
  });

  it('re-projects Chart3D.NodeFrom deterministically when turning yaw and pitch change', () => {
    expect(P.c3dTurningChangesWire()).toBe(true);
  });

  it('maintains pure Fuaran.UI surface and zero network egress', () => {
    const files = ['app/showcase/Charts3DPage.fs', 'app/showcase/testing/Charts3DPageProbes.fs'];
    const text = files.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(text).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(text).not.toMatch(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon/);
  });
});
