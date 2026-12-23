// The Chart Atlas showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/ChartAtlasProbes.js';

import { insideViewBox, readDrawn } from './drawnLabels.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type ChartWireKind = {
  $type: string;
  kind: string;
  stacked?: boolean;
  xField: string;
  yFields: string[];
  xScale?: string;
  yScale?: { $type: string };
  legendPosition?: string;
  dataLabels?: string;
  sizeField?: string;
  withheldField?: string;
  binEndField?: string;
  innerRadius?: number;
  centreLabel?: string;
  outlierField?: string;
  groupField?: string;
  regions?: Array<{ key: string; outline: number[][] }>;
  sortBy?: { field: string; direction: string };
  scale?: { $type: string; midpoint?: number };
};

type ChartWireNode = {
  id: string;
  kind: ChartWireKind;
};

describe('The Chart Atlas – all thirteen pure-SVG ChartKinds on canonical wire', () => {
  it('encodes all thirteen ChartKinds as canonical Chart nodes', () => {
    const slugs = Array.from(P.caKindSlugs() as string[]);
    expect(slugs).toEqual([
      'bar',
      'line',
      'area',
      'scatter',
      'pie',
      'donut',
      'histogram',
      'boxplot',
      'rangebar',
      'treemap',
      'sankey',
      'choropleth',
      'heatmap',
    ]);

    const expectedKinds: Record<string, string> = {
      bar: 'Bar',
      line: 'Line',
      area: 'Area',
      scatter: 'Scatter',
      pie: 'Pie',
      donut: 'Donut',
      histogram: 'Histogram',
      boxplot: 'BoxPlot',
      rangebar: 'RangeBar',
      treemap: 'Treemap',
      sankey: 'Sankey',
      choropleth: 'Choropleth',
      heatmap: 'Heatmap',
    };

    const marksWithoutLegend = new Set(['boxplot', 'rangebar', 'treemap', 'sankey', 'choropleth']);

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
      if (marksWithoutLegend.has(slug)) {
        expect(parsed.kind.legendPosition).toBeUndefined();
      } else {
        expect(parsed.kind.legendPosition).toBe('Right');
      }
    }

    const atlasWire = P.caAtlasWire() as string;
    for (const kindTag of Object.values(expectedKinds)) {
      expect(atlasWire).toContain(`"kind":"${kindTag}"`);
    }
  });

  it('updates canonical ChartSpec fields declaratively across 0.125.0 channels and toggles', () => {
    const barStacked = JSON.parse(
      P.caChartWire('bar', true, 'desc', false, 'top', 'diverging', 'ends') as string,
    ) as ChartWireNode;
    expect(barStacked.kind.stacked).toBe(true);
    expect(barStacked.kind.sortBy).toEqual({ field: 'total', direction: 'desc' });
    expect(barStacked.kind.legendPosition).toBe('Top');
    expect(barStacked.kind.dataLabels).toBe('Ends');

    const lineEndsWithSeries = JSON.parse(
      P.caChartWire('line', false, 'desc', true, 'endswithseries', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(lineEndsWithSeries.kind.xField).toBe('date');
    expect(lineEndsWithSeries.kind.xScale).toBe('Temporal');
    expect(lineEndsWithSeries.kind.sortBy).toBeUndefined();
    expect(lineEndsWithSeries.kind.legendPosition).toBe('EndsWithSeries');

    const donut = JSON.parse(
      P.caChartWire('donut', false, 'desc', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(donut.kind.innerRadius).toBe(0.65);
    expect(donut.kind.centreLabel).toBe('H1 GWh');

    const histogram = JSON.parse(
      P.caChartWire('histogram', false, 'source', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(histogram.kind.binEndField).toBe('to');

    const boxPlot = JSON.parse(
      P.caChartWire('boxplot', false, 'source', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(boxPlot.kind.outlierField).toBe('outlier');
    expect(boxPlot.kind.yFields).toEqual(['low', 'q1', 'median', 'q3', 'high']);

    const rangeBar = JSON.parse(
      P.caChartWire('rangebar', false, 'source', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(rangeBar.kind.yScale).toEqual({ $type: 'Temporal' });

    const treemap = JSON.parse(
      P.caChartWire('treemap', false, 'source', false, 'right', 'diverging', 'ends') as string,
    ) as ChartWireNode;
    expect(treemap.kind.groupField).toBe('sector');
    expect(treemap.kind.dataLabels).toBe('Ends');

    const choropleth = JSON.parse(
      P.caChartWire('choropleth', false, 'source', false, 'right', 'diverging', 'off') as string,
    ) as ChartWireNode;
    expect(choropleth.kind.regions?.length).toBe(6);
    expect(choropleth.kind.withheldField).toBe('withheld');
    expect(choropleth.kind.scale).toEqual({ $type: 'Diverging', midpoint: 0 });

    const heatmapSeq = JSON.parse(
      P.caChartWire('heatmap', false, 'source', false, 'right', 'sequential', 'off') as string,
    ) as ChartWireNode;
    expect(heatmapSeq.kind.scale).toEqual({ $type: 'Sequential' });
  });
});

describe('The Chart Atlas – pre-emit validation, SVG lowering, diagnostics, withholding, and palette harmony', () => {
  it('passes PreEmitValidate.validate with zero defects across all control combinations', () => {
    const defects = Array.from(P.caValidateAllCombinations() as string[]);
    expect(defects).toEqual([]);
  });

  it('lowers and renders inline SVG cleanly for all thirteen ChartKinds', () => {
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
  });

  it('computes ChartLayoutDiagnostics across all thirteen ChartKinds with positive plot-area fractions', () => {
    const rows = Array.from(P.caDiagnosticsSnapshot() as string[]);
    expect(rows.length).toBe(13);
    for (const row of rows) {
      expect(row).not.toContain('ERROR:');
      const [slug, fracText] = row.split('|');
      const frac = Number(fracText);
      expect(frac, `${slug} plotAreaFraction`).toBeGreaterThan(0.2);
      expect(frac, `${slug} plotAreaFraction`).toBeLessThanOrEqual(1.0);
    }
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

  it('handles Choropleth absent and disclosure-withheld wards without leaking raw sentinel values', () => {
    const [valleysAbsent, midlandsStripped, svgLeaksRawValue, svgMentionsWithheld] = Array.from(
      P.caChoroplethSpecialWards() as string[],
    );
    expect(valleysAbsent).toBe('true');
    expect(midlandsStripped).toBe('true');
    expect(svgLeaksRawValue).toBe('false');
    expect(svgMentionsWithheld).toBe('true');
  });

  it('passes ChartPalette and heatmap ramp harmony gates with zero findings', () => {
    const findings = Array.from(P.caPaletteHarmonyFindings() as string[]);
    expect(findings).toEqual([]);
  });
});

describe('The Chart Atlas – the data labels a reader sees', () => {
  const dataLabels = (
    kind: string,
    stacked: boolean,
    temporal: boolean,
    labels: 'ends' | 'off',
  ) => {
    const drawn = readDrawn(P.caDrawnLabels(kind, stacked, temporal, labels) as string[]);
    const size = P.caDataLabelFontSize() as number;
    const values = drawn.labels.filter(
      (l) => l.fontSize === size && l.text.trim() !== '' && Number.isFinite(Number(l.text)),
    );
    for (const l of values) {
      expect(insideViewBox(l, drawn.viewBox), `${kind} label ${l.text} crosses the edge`).toBe(
        true,
      );
    }
    return values.map((l) => l.text);
  };

  it('writes the stacked bar six totals, the tallest (389) among them', () => {
    for (const temporal of [false, true]) {
      expect(dataLabels('bar', true, temporal, 'ends')).toEqual([
        '285',
        '275',
        '346',
        '340',
        '354',
        '389',
      ]);
    }
  });

  it('writes three end labels on the line and the area chart, on the category and the temporal axis', () => {
    for (const temporal of [false, true]) {
      expect(dataLabels('line', false, temporal, 'ends')).toEqual(['126', '192', '71']);
      expect(dataLabels('area', false, temporal, 'ends')).toEqual(['126', '192', '71']);
      expect(dataLabels('area', true, temporal, 'ends')).toEqual(['126', '318', '389']);
    }
  });

  it('writes every one of the grouped bar 18 cap labels or none of them, never a part', () => {
    for (const temporal of [false, true]) {
      expect([0, 18]).toContain(dataLabels('bar', false, temporal, 'ends').length);
    }
  });

  it('draws no numeric data label with labels off across the cartesian and polar kinds', () => {
    for (const kind of ['bar', 'line', 'area', 'scatter', 'pie', 'donut', 'histogram', 'heatmap']) {
      for (const stacked of [true, false]) {
        for (const temporal of [false, true]) {
          expect(dataLabels(kind, stacked, temporal, 'off'), `${kind}`).toEqual([]);
        }
      }
    }
  });
});

describe('The Chart Atlas – pure Fuaran-UI, zero egress, publication boundary', () => {
  it('renders controls, tables, verdicts, and charts as pure Fuaran.UI nodes with zero raw Html elements', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/ChartAtlas.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).toContain('Fuaran.chart');
    expect(pageSrc).toContain('ChartKind.Choropleth');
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
