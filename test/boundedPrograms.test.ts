// Bounded Programs as Data showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/BoundedProgramsProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('Bounded Programs as Data – wire decoding, static contract, and closure share', () => {
  it('round-trips the declarative program through WireTree and projects closed demands', () => {
    const [
      decodeStatus,
      wireJson,
      demandedJson,
      closureBps,
      closureExits,
      treeCost,
      stepCost,
      effectCost,
      overCascadeCost,
      stepReversible,
      effectReversible,
      denyAllFindings,
      registeredStatus,
    ] = Array.from(P.bpWireAndStaticContract() as string[]);

    expect(decodeStatus).toBe('ok');

    const wire = JSON.parse(wireJson ?? '') as { id: string; kind: { $type: string } };
    expect(wire.id).toBe('bp-prog-root');
    expect(wire.kind.$type).toBe('Box');
    expect(wireJson).toContain('Choose');
    expect(wireJson).toContain('Require');
    expect(wireJson).toContain('SetState');
    expect(wireJson).toContain('WriteToClipboard');
    expect(wireJson).toContain('Progress');
    expect(wireJson).toContain('Metric');
    expect(wireJson).toContain('Badge');

    const demanded = JSON.parse(demandedJson ?? '') as {
      kind: string;
      effects: string[];
      opaqueHandlers: string[];
      opaqueLeaves: unknown[];
      closure: { inside: number; exits: number; shareBasisPoints: number };
    };
    expect(demanded.kind).toBe('demanded');
    expect(demanded.effects).toEqual(['WriteToClipboard']);
    expect(demanded.opaqueHandlers).toEqual([]);
    expect(demanded.opaqueLeaves).toEqual([]);
    expect(Number(closureBps)).toBe(10000);
    expect(Number(closureExits)).toBe(0);
    expect(demanded.closure.shareBasisPoints).toBe(10000);

    expect(Number(treeCost)).toBe(14);
    expect(Number(stepCost)).toBe(6);
    expect(Number(effectCost)).toBe(6);
    expect(Number(overCascadeCost)).toBe(9);
    expect(stepReversible).toBe('true');
    expect(effectReversible).toBe('false');
    expect(Number(denyAllFindings)).toBe(1);
    expect(registeredStatus).toBe('ok');
  });
});

describe('Bounded Programs as Data – forward stepping and Bennett reverse parity', () => {
  it('advances across the Janus reversible fragment and restores exact genesis state', () => {
    const [s0, s1, s2, r1, r0, treeParity, invShape, traceCount] = Array.from(
      P.bpForwardAndReverseParity() as string[],
    );

    expect(s0).toBe('0|Draft|Nominal|false');
    expect(s1).toBe('1|Staged|Escalated|true');
    expect(s2).toBe('2|Verified|Nominal|false');
    expect(r1).toBe('1|Staged|Escalated|true');
    expect(r0).toBe('0|Draft|Nominal|false');
    expect(treeParity).toBe('ok');
    expect(invShape).toContain('Restore');
    expect(invShape).toContain('Choose');
    expect(Number(traceCount)).toBe(4);
  });
});

describe('Bounded Programs – budget exhaustion, halting refusals, and default-deny', () => {
  it('exhausts the 3-effect budget, halts on Require, and refuses one-way reverse', () => {
    const [
      spent,
      remaining,
      performedCount,
      lastHalted,
      lastRefusal,
      lastTraceEffects,
      oneWayReverseRefusal,
      spentAfterOneWayRev,
    ] = Array.from(P.bpBudgetExhaustionAndHalt() as string[]);

    expect(Number(spent)).toBe(3);
    expect(Number(remaining)).toBe(0);
    expect(Number(performedCount)).toBe(3);
    expect(lastHalted).toBe('true');
    expect(lastRefusal).toContain('the guard did not hold');
    expect(Number(lastTraceEffects)).toBe(0);
    expect(oneWayReverseRefusal).toContain('WriteToClipboard');
    expect(oneWayReverseRefusal).toContain('one-way');
    expect(Number(spentAfterOneWayRev)).toBe(1);
  });

  it('refuses a 9-step cascade with BudgetExceeded and halts stepping past stage 4', () => {
    const [overRefusal, stageAfterOver, step4Stage, step5Halted, step5Number] = Array.from(
      P.bpOverCascadeAndStepGuard() as string[],
    );

    expect(overRefusal).toContain('BudgetExceeded');
    expect(overRefusal).toContain('9');
    expect(overRefusal).toContain('8');
    expect(stageAfterOver).toBe('Draft');
    expect(step4Stage).toBe('Sealed');
    expect(step5Halted).toBe('true');
    expect(Number(step5Number)).toBe(4);
  });

  it('declines unregistered effects at runtime under EffectRegistry.denyAll', () => {
    const [denialCount, denialWire, denialDesc] = Array.from(
      P.bpDenyAllRuntimeEffectRefusal() as string[],
    );

    expect(Number(denialCount)).toBe(1);
    expect(JSON.parse(denialWire ?? '')).toEqual({
      $type: 'Unregistered',
      capability: 'WriteToClipboard',
    });
    expect(denialDesc).toContain('WriteToClipboard');
  });
});

describe('Bounded Programs as Data – pure Fuaran-UI, zero egress, publication boundary', () => {
  it('renders controls, gauges, verdicts, and tables as pure Fuaran.UI nodes with no Html', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/BoundedPrograms.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).toContain('open Fuaran.UI.Program');
    expect(pageSrc).toContain('open Fuaran.Program.Runtime');
    expect(pageSrc).toContain('open Fuaran.Program.Bounded');
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/BoundedPrograms.fs',
      'app/showcase/testing/BoundedProgramsProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/boundedPrograms.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
