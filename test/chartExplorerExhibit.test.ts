// Zoom, Brush & High-Density Canvas showcase exhibit (Phase 3263), exercised headlessly.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/ChartExplorerProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Zoom, Brush & High-Density Canvas exhibit', () => {
  it('passes PreEmitValidate.validate across Raw, Lttb, and EnvelopeBin density modes', () => {
    const defects = Array.from(P.ceValidateAllModes() as string[]);
    expect(defects).toEqual([]);
  });

  it('encodes ViewportStateKey, BrushStateKey, ShowNavigator, and ChartXScale.Instant on wire JSON', () => {
    const daily = JSON.parse(P.ceExplorationChartWire() as string);
    expect(daily.id).toBe('ce-daily-chart');
    expect(daily.kind.xScale).toBe('Temporal');
    expect(daily.kind.viewportStateKey).toBe('ce.days');
    expect(daily.kind.brushStateKey).toBe('ce.brush');
    expect(daily.kind.showNavigator).toBe(true);

    const rawBurst = JSON.parse(P.ceBurstChartWire('raw') as string);
    expect(rawBurst.id).toBe('ce-burst-chart');
    expect(rawBurst.kind.xScale).toBe('Instant');
    expect(rawBurst.kind.viewportStateKey).toBe('ce.instant.window');
    expect(rawBurst.kind.showNavigator).toBe(true);

    const lttbBurst = JSON.parse(P.ceBurstChartWire('lttb') as string);
    expect(JSON.stringify(lttbBurst.kind.source.pipeline)).toContain('"lttb"');

    const envBurst = JSON.parse(P.ceBurstChartWire('envelope') as string);
    expect(JSON.stringify(envBurst.kind.source.pipeline)).toContain('"envelopeBin"');
  });

  it('crosses MarkSurfacePolicy.CanvasAbove 5000 in Raw 5,400-point mode and drops below 5,000 under Lttb and EnvelopeBin', () => {
    const raw = P.ceMeasureDensity('raw') as string;
    expect(raw).toBe('5400|true');

    const [lttbRowsText, lttbCanvas] = (P.ceMeasureDensity('lttb') as string).split('|');
    expect(Number(lttbRowsText)).toBe(180);
    expect(lttbCanvas).toBe('false');

    const [envRowsText, envCanvas] = (P.ceMeasureDensity('envelope') as string).split('|');
    expect(Number(envRowsText)).toBeGreaterThan(0);
    expect(Number(envRowsText)).toBeLessThanOrEqual(360);
    expect(envCanvas).toBe('false');
  });

  it('filters brushed rows declaratively via TransformParam.Field ("from" and "to") and prunes when unset', () => {
    const [fullCount, brushedCount] = Array.from(P.ceBrushParamFieldCounts() as number[]);
    expect(fullCount).toBe(45);
    expect(brushedCount).toBe(6);
  });

  it('maintains pure Fuaran.UI surface and zero network egress', () => {
    const files = ['app/showcase/ChartExplorer.fs', 'app/showcase/testing/ChartExplorerProbes.fs'];
    const text = files.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(text).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(text).not.toMatch(/\bfetch\s*\(|XMLHttpRequest|WebSocket|EventSource|sendBeacon/);
  });
});
