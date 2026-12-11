// The Chart Atlas showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/ChartAtlasProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type ChartWireKind = {
  $type: string;
  kind: string;
  stacked?: boolean;
  xField: string;
  yFields: string[];
  xScale?: string;
  legendPosition?: string;
  dataLabels?: string;
  sizeField?: string;
  withheldField?: string;
  sortBy?: { field: string; direction: string };
  scale?: { $type: string; midpoint?: number };
};

type ChartWireNode = {
  id: string;
  kind: ChartWireKind;
};

describe('The Chart Atlas – all six pure-SVG ChartKinds on canonical wire', () => {
  it('encodes Bar, Line, Area, Scatter, Pie, and Heatmap as canonical Chart nodes', () => {
    const slugs = Array.from(P.caKindSlugs() as string[]);
    expect(slugs).toEqual(['bar', 'line', 'area', 'scatter', 'pie', 'heatmap']);

    const expectedKinds: Record<string, string> = {
      bar: 'Bar',
      line: 'Line',
      area: 'Area',
      scatter: 'Scatter',
      pie: 'Pie',
      heatmap: 'Heatmap',
    };

    for (const slug of slugs) {
      const wire = P.caChartWire(
        slug,
        true,
        'source',
        false,
        'right',
        'diverging',
        'off',
      ) as string;
      const parsed = JSON.parse(wire) as ChartWireNode;
      expect(parsed.id).toBe(`ca-chart-${slug}`);
      expect(parsed.kind.$type).toBe('Chart');
      expect(parsed.kind.kind).toBe(expectedKinds[slug]);
      expect(parsed.kind.legendPosition).toBe('Right');
    }

    const atlasWire = P.caAtlasWire() as string;
    for (const kindTag of Object.values(expectedKinds)) {
      expect(atlasWire).toContain(`"kind":"${kindTag}"`);
    }
  });

  it('updates canonical ChartSpec fields declaratively across stacking, sort, scale, legend, labels, and ramp toggles', () => {
    const barStacked = JSON.parse(
      P.caChartWire('bar', true, 'desc', false, 'top', 'diverging', 'ends') as string,
    ) as ChartWireNode;
    expect(barStacked.kind.stacked).toBe(true);
    expect(barStacked.kind.sortBy).toEqual({ field: 'total', direction: 'desc' });
    expect(barStacked.kind.legendPosition).toBe('Top');
    expect(barStacked.kind.dataLabels).toBe('Ends');

    const barUnstacked = JSON.parse(
      P.caChartWire('bar', false, 'asc', false, 'bottom', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(barUnstacked.kind.stacked).toBeUndefined();
    expect(barUnstacked.kind.sortBy).toEqual({ field: 'total', direction: 'asc' });
    expect(barUnstacked.kind.legendPosition).toBe('Bottom');
    expect(barUnstacked.kind.dataLabels).toBeUndefined();

    const lineTemporal = JSON.parse(
      P.caChartWire('line', false, 'desc', true, 'none', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(lineTemporal.kind.xField).toBe('date');
    expect(lineTemporal.kind.xScale).toBe('Temporal');
    expect(lineTemporal.kind.sortBy).toBeUndefined();
    expect(lineTemporal.kind.legendPosition).toBe('None');

    const scatterNumeric = JSON.parse(
      P.caChartWire('scatter', false, 'source', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(scatterNumeric.kind.xField).toBe('demand');
    expect(scatterNumeric.kind.xScale).toBeUndefined();
    expect(scatterNumeric.kind.sizeField).toBe('capacity');

    const scatterTemporal = JSON.parse(
      P.caChartWire('scatter', false, 'source', true, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(scatterTemporal.kind.xField).toBe('date');
    expect(scatterTemporal.kind.xScale).toBe('Temporal');

    const heatmapDiv = JSON.parse(
      P.caChartWire('heatmap', false, 'source', false, 'right', 'diverging', 'ends') as string,
    ) as ChartWireNode;
    expect(heatmapDiv.kind.yFields).toEqual(['region', 'surplus']);
    expect(heatmapDiv.kind.withheldField).toBe('withheld');
    expect(heatmapDiv.kind.scale).toEqual({ $type: 'Diverging', midpoint: 0 });

    const heatmapSeq = JSON.parse(
      P.caChartWire('heatmap', false, 'source', false, 'right', 'sequential', 'off') as string,
    ) as ChartWireNode;
    expect(heatmapSeq.kind.scale).toEqual({ $type: 'Sequential' });
  });
});

describe('The Chart Atlas – pre-emit validation, SVG lowering, heatmap cells, and palette harmony', () => {
  it('passes PreEmitValidate.validate with zero defects across all control combinations', () => {
    const defects = Array.from(P.caValidateAllCombinations() as string[]);
    expect(defects).toEqual([]);
  });

  it('lowers and renders inline SVG cleanly for all six ChartKinds', () => {
    const slugs = Array.from(P.caKindSlugs() as string[]);
    for (const slug of slugs) {
      const svg = P.caLowerAndRenderSvg(
        slug,
        true,
        'source',
        false,
        'right',
        'diverging',
        'ends',
      ) as string;
      expect(svg.startsWith('ERROR:'), `${slug} lowering failed: ${svg}`).toBe(false);
      expect(svg).toContain('<svg');
      expect(svg).toContain('</svg>');
    }

    const lineTemporalSvg = P.caLowerAndRenderSvg(
      'line',
      false,
      'source',
      true,
      'top',
      'diverging',
      'off',
    ) as string;
    expect(lineTemporalSvg).toContain('<svg');

    const scatterTemporalSvg = P.caLowerAndRenderSvg(
      'scatter',
      false,
      'source',
      true,
      'bottom',
      'diverging',
      'off',
    ) as string;
    expect(scatterTemporalSvg).toContain('<svg');
  });

  it('handles Heatmap absent and disclosure-withheld cells without leaking values or fabricating zeros', () => {
    const [absentIsNull, withheldStripped, svgHasWithheldTip, svgLeaksRawValue, svgHasAbsentTip] =
      Array.from(P.caHeatmapSpecialCells() as string[]);
    expect(absentIsNull).toBe('true');
    expect(withheldStripped).toBe('true');
    expect(svgHasWithheldTip).toBe('true');
    expect(svgLeaksRawValue).toBe('false');
    expect(svgHasAbsentTip).toBe('false');
  });

  it('passes ChartPalette and heatmap ramp harmony gates with zero findings', () => {
    const findings = Array.from(P.caPaletteHarmonyFindings() as string[]);
    expect(findings).toEqual([]);
  });
});

describe('The Chart Atlas – pure Fuaran-UI, zero egress, publication boundary', () => {
  it('renders controls, tables, verdicts, and charts as pure Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/ChartAtlas.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).toContain('Fuaran.chart');
    expect(pageSrc).toContain('ChartKind.Heatmap');
    expect(pageSrc).toContain('Exhibit.wireDrawer');
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = ['app/showcase/ChartAtlas.fs', 'app/showcase/testing/ChartAtlasProbes.fs'];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/chartAtlas.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
