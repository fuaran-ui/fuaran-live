// The Repair Bench showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/RepairBenchProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

type EvalTuple = [
  strictStatus: string,
  strictCode: string,
  repairStatus: string,
  appliedIds: string[],
  refusalReason: string,
  canonicalWire: string,
];

describe('The Repair Bench – catalogue version, strict default, and deterministic RepairId recovery', () => {
  it('exposes the closed v2 repair catalogue in specification order', () => {
    const [version, catalogue] = P.rbCatalogueInfo() as [number, string[]];
    expect(version).toBe(2);
    expect(Array.from(catalogue)).toEqual([
      'implied-node-close',
      'over-close-unique',
      'wrong-type-close',
    ]);
  });

  it('refuses every malformed preset strictly under Recovery.Off', () => {
    const ids = Array.from(P.rbPresetIds() as string[]);
    expect(ids).toEqual([
      'implied-bracket',
      'implied-comma',
      'over-close-unique',
      'wrong-type-close',
      'composed-eof',
      'over-close-ambiguous',
      'wrong-type-ambiguous',
      'not-in-catalogue',
    ]);

    for (const id of ids) {
      const [strictStatus, strictCode] = P.rbEvaluatePreset(id) as EvalTuple;
      expect(strictStatus, `preset ${id} strict status`).toBe('refused');
      expect(strictCode, `preset ${id} strict code`).toBe('INVALID_JSON');
    }
  });

  it('recovers every repairable preset with its exact ordered RepairIds and canonical wire', () => {
    const expected: ReadonlyArray<readonly [string, string[]]> = [
      ['implied-bracket', ['implied-node-close']],
      ['implied-comma', ['implied-node-close']],
      ['over-close-unique', ['over-close-unique']],
      ['wrong-type-close', ['wrong-type-close']],
      ['composed-eof', ['wrong-type-close', 'implied-node-close']],
    ];

    for (const [id, wantIds] of expected) {
      const first = P.rbEvaluatePreset(id) as EvalTuple;
      const second = P.rbEvaluatePreset(id) as EvalTuple;
      expect(first).toEqual(second);

      const [, , repairStatus, appliedIds, refusalReason, canonicalWire] = first;
      expect(repairStatus, `preset ${id} repair status`).toBe('repaired-decoded');
      expect(Array.from(appliedIds), `preset ${id} applied ids`).toEqual(wantIds);
      expect(refusalReason).toBe('');
      expect(canonicalWire.length).toBeGreaterThan(20);

      // Canonical output must parse as a valid Fuaran Node and round-trip idempotently.
      const parsed = JSON.parse(canonicalWire) as { id: string; kind: { $type: string } };
      expect(typeof parsed.id).toBe('string');
      expect(parsed.kind.$type).toBe('Box');

      const [reStrictStatus, reStrictCode, reRepairStatus, reApplied, , reWire] = P.rbEvaluateText(
        canonicalWire,
      ) as EvalTuple;
      expect(reStrictStatus).toBe('accepted');
      expect(reStrictCode).toBe('DECODED');
      expect(reRepairStatus).toBe('repaired-decoded');
      expect(Array.from(reApplied)).toEqual([]);
      expect(reWire).toBe(canonicalWire);

      // Recovery.Lenient must agree with deliberate repair + strict decode.
      const [parityOk, lenientIds] = P.rbLenientParity(id) as [boolean, string[]];
      expect(parityOk, `preset ${id} lenient parity`).toBe(true);
      expect(Array.from(lenientIds)).toEqual(wantIds);
    }
  });

  it('refuses ambiguous and out-of-catalogue presets by exact typed Refusal name', () => {
    const expectedRefusals: ReadonlyArray<readonly [string, string]> = [
      ['over-close-ambiguous', 'over-close-ambiguous'],
      ['wrong-type-ambiguous', 'wrong-type-close-ambiguous'],
      ['not-in-catalogue', 'not-in-catalogue'],
    ];

    for (const [id, wantReason] of expectedRefusals) {
      const [, , repairStatus, appliedIds, refusalReason, canonicalWire] = P.rbEvaluatePreset(
        id,
      ) as EvalTuple;
      expect(repairStatus, `preset ${id} repair status`).toBe('not-repairable');
      expect(Array.from(appliedIds)).toEqual([]);
      expect(refusalReason, `preset ${id} refusal`).toBe(wantReason);
      expect(canonicalWire).toBe('');

      const [parityOk, lenientIds] = P.rbLenientParity(id) as [boolean, string[]];
      expect(parityOk, `preset ${id} lenient parity`).toBe(true);
      expect(Array.from(lenientIds)).toEqual([]);
    }
  });

  it('never lets bracket repair bypass strict schema validation', () => {
    const unknownKindDroppedBrace =
      '{"id":"rb-bad","kind":{"$type":"Box","role":"Group","layout":{"$type":"Auto"},"children":[{"id":"rb-x","kind":{"$type":"RawHtml","html":"<b>hi</b>"}]}}';
    const [strictStatus, strictCode, repairStatus, appliedIds, schemaCode, canonicalWire] =
      P.rbEvaluateText(unknownKindDroppedBrace) as EvalTuple;

    expect(strictStatus).toBe('refused');
    expect(strictCode).toBe('INVALID_JSON');
    expect(repairStatus).toBe('repaired-schema-refused');
    expect(Array.from(appliedIds)).toEqual(['implied-node-close']);
    expect(schemaCode).toBe('WRONG_NODE_KIND');
    expect(canonicalWire).toBe('');
  });
});

describe('The Repair Bench – pure Fuaran-UI, canonical wire, zero egress, publication boundary', () => {
  it('renders all controls, forms, verdicts, tables and code blocks as pure Fuaran.UI nodes', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/RepairBench.fs'), 'utf8');
    expect(pageSrc).not.toMatch(
      /\bHtml\.(button|table|ul|ol|p|span|div|textarea|pre|code|input|select|section|h[1-6])\b/,
    );
    expect(pageSrc).toContain('Fuaran.UI.Ops.JsonDecode');
    expect(pageSrc).toContain('Fuaran.UI.Ops.Repair');
    expect(pageSrc).toContain('Exhibit.renderStatic');
    expect(pageSrc).toContain('Exhibit.wireDrawer');
  });

  it('encodes the side-by-side comparison UI itself as canonical Fuaran wire JSON', () => {
    const wire = P.rbComparisonTreeWire('composed-eof') as string;
    const parsed = JSON.parse(wire) as {
      id: string;
      kind: { $type: string; layout: { $type: string }; children: unknown[] };
    };
    expect(parsed.id).toBe('rb-compare-grid');
    expect(parsed.kind.$type).toBe('Box');
    expect(parsed.kind.layout.$type).toBe('Grid');
    expect(parsed.kind.children.length).toBe(2);
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = ['app/showcase/RepairBench.fs', 'app/showcase/testing/RepairBenchProbes.fs'];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/repairBench.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
