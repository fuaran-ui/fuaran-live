// Draggable Chart Handles showcase exhibit (Phase 3262), exercised headlessly.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/ChartHandlesProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Draggable Chart Handles exhibit (ChartSpec.Handles)', () => {
  it('passes PreEmitValidate.validate across the full exhibit tree with zero defects', () => {
    const defects = Array.from(P.chdValidateExhibit() as string[]);
    expect(defects).toEqual([]);
  });

  it('encodes ReferenceLine, Point, and EventMarker handles on canonical wire JSON', () => {
    const [planWire = '', latencyWire = '', rolloutWire = ''] = Array.from(
      P.chdChartWires() as string[],
    );

    const plan = JSON.parse(planWire);
    expect(plan.id).toBe('chd-plan-chart');
    expect(plan.kind.handles).toHaveLength(3);
    expect(plan.kind.handles[0].moves.$type).toBe('ReferenceLine');
    expect(plan.kind.handles[1].moves.$type).toBe('Point');
    expect(plan.kind.handles[1].moves.series).toBe('plan');
    expect(plan.kind.handles[1].moves.x).toBe('Q3');
    expect(plan.kind.handles[2].moves.x).toBe('Q4');

    const latency = JSON.parse(latencyWire);
    expect(latency.id).toBe('chd-latency-chart');
    expect(latency.kind.yScale).toEqual({ $type: 'Log10' });
    expect(latency.kind.handles).toHaveLength(2);
    expect(latency.kind.handles[0].stateKey).toBe('ch.latency.sla');
    expect(latency.kind.handles[1].stateKey).toBe('ch.latency.p99');

    const rollout = JSON.parse(rolloutWire);
    expect(rollout.id).toBe('chd-rollout-chart');
    expect(rollout.kind.xScale).toBe('Temporal');
    expect(rollout.kind.handles).toHaveLength(1);
    expect(rollout.kind.handles[0].moves.$type).toBe('EventMarker');
    expect(rollout.kind.handles[0].stateKey).toBe('ch.rollout.cutover');
  });

  it('lowers all three handle-bearing charts cleanly to inline SVG', () => {
    const summaries = Array.from(P.chdLowerSummary() as string[]);
    expect(summaries).toHaveLength(3);
    for (const row of summaries) {
      expect(row).not.toContain('ERROR:');
      expect(row.endsWith('|true')).toBe(true);
    }
  });

  it('maintains pure Fuaran.UI surface and zero network egress', () => {
    const files = ['app/showcase/ChartHandles.fs', 'app/showcase/testing/ChartHandlesProbes.fs'];
    const text = files.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(text).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(text).not.toMatch(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon/);
  });
});
