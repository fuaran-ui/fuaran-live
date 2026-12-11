// Git for Pipelines showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';
import { decodeNode, encodeNode } from '@fuaran-ui/ops';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/GitForPipelinesProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

// The twelve inline orders, restated independently of the page.
const orders: [string, string, string, number, number, number][] = [
  ['S-101', 'North', 'Tea', 24, 3.5, 0.0],
  ['S-102', 'North', 'Coffee', 12, 4.25, 0.1],
  ['S-103', 'North', 'Cocoa', 6, 5.0, 0.0],
  ['S-104', 'South', 'Tea', 18, 3.5, 0.05],
  ['S-105', 'South', 'Coffee', 30, 4.25, 0.1],
  ['S-106', 'South', 'Cocoa', 8, 5.0, 0.0],
  ['S-107', 'East', 'Tea', 40, 3.5, 0.15],
  ['S-108', 'East', 'Coffee', 22, 4.25, 0.05],
  ['S-109', 'East', 'Cocoa', 15, 5.0, 0.1],
  ['S-110', 'West', 'Tea', 9, 3.5, 0.0],
  ['S-111', 'West', 'Coffee', 16, 4.25, 0.0],
  ['S-112', 'West', 'Cocoa', 20, 5.0, 0.1],
];

function expectedRegions(minUnits: number): Array<[string, number, number]> {
  const byRegion = new Map<string, { total: number; count: number }>();
  for (const [, region, , units, price, discount] of orders) {
    if (units < minUnits) continue;
    const net = units * price * (1 - discount);
    const cur = byRegion.get(region) ?? { total: 0, count: 0 };
    byRegion.set(region, { total: cur.total + net, count: cur.count + 1 });
  }
  return Array.from(byRegion.entries())
    .map(([region, stats]): [string, number, number] => [region, stats.total, stats.count])
    .sort((a, b) => b[1] - a[1]);
}

describe('Git for Pipelines – PipelineTree lift/lower and live DataFrame evaluation', () => {
  it('lifts the 4-step pipeline losslessly, verifies replay, and matches exact totals', () => {
    const [stepCount, pipeHash, contentAddr, liftLowerOk, rowCount, chainOk, replayOk] = Array.from(
      P.gfpInitialSummary() as string[],
    );
    expect(Number(stepCount)).toBe(4);
    expect(pipeHash).toMatch(/^[0-9a-f]{64}$/);
    expect(contentAddr).toMatch(/^[0-9a-f]{64}$/);
    expect(liftLowerOk).toBe('ok');
    expect(Number(rowCount)).toBe(4);
    expect(chainOk).toBe('ok');
    expect(replayOk).toBe('ok');

    const rows = Array.from(P.gfpEvaluatedRows() as string[]);
    const expected = expectedRegions(10);
    expect(rows).toHaveLength(expected.length);
    for (let i = 0; i < expected.length; i++) {
      const [region, totalStr, countStr] = rows[i]!.split('|');
      const [expRegion, expTotal, expCount] = expected[i]!;
      expect(region).toBe(expRegion);
      expect(Number(totalStr)).toBeCloseTo(expTotal, 9);
      expect(Number(countStr)).toBe(expCount);
    }
  });
});

describe('Git for Pipelines – structural TreeOps, sabotage refusal, derive & footprint', () => {
  it('applies UpdateNode, insertAfter, ReorderChildren, RemoveNode, and applyScript', () => {
    const [
      tightenedEast,
      insertedCount,
      swappedSame,
      atomicCapRows,
      backMatchesBase,
      chainOk,
      replayOk,
    ] = Array.from(P.gfpEditLifecycle() as string[]);

    const [expRegion, expTotal, expCount] = expectedRegions(20)[0]!;
    const [gotRegion, gotTotal, gotCount] = tightenedEast!.split('|');
    expect(gotRegion).toBe(expRegion);
    expect(Number(gotTotal)).toBeCloseTo(expTotal, 9);
    expect(Number(gotCount)).toBe(expCount);

    expect(Number(insertedCount)).toBe(5);
    expect(swappedSame).toBe('same');
    expect(Number(atomicCapRows)).toBe(2);
    expect(backMatchesBase).toBe('ok');
    expect(chainOk).toBe('ok');
    expect(replayOk).toBe('ok');
  });

  it('refuses sabotage, Derive removal, and broken applyScript batches with UnknownColumn', () => {
    const [sabRefusal, offendingStep, missingCol, unchanged, removeRefusal, batchRollback] =
      Array.from(P.gfpSabotageRefusal() as string[]);

    expect(sabRefusal).toContain('UnknownColumn');
    expect(sabRefusal).toContain('net_revenue');
    expect(offendingStep).toMatch(/^s2-[0-9a-f]{12}$/);
    expect(missingCol).toBe('net_revenue');
    expect(unchanged).toBe('unchanged');
    expect(removeRefusal).toContain('UnknownColumn');
    expect(removeRefusal).toContain('net_revenue');
    expect(batchRollback).toContain('UnknownColumn');
    expect(batchRollback).toContain('net_revenue');
  });

  it('derives diffs, checks footprint independence, and splits pipelineHash from contentAddress', () => {
    const [derivedCount, roundTripOk, disjointIndep, structuralIndep, hashVsAddr] = Array.from(
      P.gfpDeriveAndFootprint() as string[],
    );

    expect(Number(derivedCount)).toBeGreaterThanOrEqual(2);
    expect(roundTripOk).toBe('ok');
    expect(disjointIndep).toBe('true');
    expect(structuralIndep).toBe('false');
    expect(hashVsAddr).toBe('ok');
  });
});

describe('Git for Pipelines – pure Fuaran-UI, canonical wire, zero egress', () => {
  it('renders controls, verdicts, and tables as Fuaran.UI nodes with zero raw Html', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/GitForPipelines.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).toContain('open Fuaran.Compute');
    expect(pageSrc).toContain('PipelineTree.streamWitness');
  });

  it('round-trips PipelineTree wire, op scripts, and the canonical Fuaran.UI readout node', () => {
    const treeWire = P.gfpTreeWire() as string;
    const parsedTree = JSON.parse(treeWire) as {
      $type: string;
      id: string;
      children: Array<{ $type: string; id: string }>;
    };
    expect(parsedTree.$type).toBe('pipeline');
    expect(parsedTree.id).toBe('pipeline');
    expect(parsedTree.children).toHaveLength(4);
    for (const child of parsedTree.children) {
      expect(child.$type).toBe('step');
    }

    expect(P.gfpTreeWireRoundTrip()).toBe('ok');
    expect(P.gfpScriptWireRoundTrip()).toBe('ok');

    const nodeWire = P.gfpReadoutNodeWire() as string;
    const decoded = decodeNode(nodeWire);
    if (!decoded.ok) {
      throw new Error(
        `readoutNode did not decode: ${decoded.error.code} - ${decoded.error.message ?? ''}`,
      );
    }
    expect(encodeNode(decoded.value)).toBe(nodeWire);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/GitForPipelines.fs',
      'app/showcase/testing/GitForPipelinesProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/gitForPipelines.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
