// The Solver & Units Bench showcase page, exercised headlessly over the Fable output.

import { readFileSync } from 'node:fs';
import { dirname, join } from 'node:path';
import { fileURLToPath } from 'node:url';

import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as P from '../app/showcase/output/testing/SolverAndUnitsBenchProbes.js';

const repoRoot = join(dirname(fileURLToPath(import.meta.url)), '..');

describe('The Solver & Units Bench – Fuaran.Compute.Solvers convergence & refusals', () => {
  it('converges with Root.bisect and records monotonically narrowing brackets', () => {
    const [status, stateStr, valStr, iterStr, arm, stepCountStr, firstWStr, lastWStr] = Array.from(
      P.sbBisectConverges() as string[],
    );
    expect(status).toBe('ok');
    // Unique real root of x^3 - x - 2 = 0 is ~1.5213797068045676
    expect(Number(stateStr)).toBeCloseTo(1.5213797, 5);
    expect(Math.abs(Number(valStr))).toBeLessThan(1e-5);
    expect(Number(iterStr)).toBeGreaterThanOrEqual(18);
    expect(arm).toBe('AbsoluteStep');
    expect(Number(stepCountStr)).toBe(Number(iterStr));
    expect(Number(firstWStr)).toBeCloseTo(0.5, 10);
    expect(Number(lastWStr)).toBeLessThan(1e-5);
  });

  it('converges quadratically with Root.bracketedNewton in a handful of iterations', () => {
    const [status, stateStr, valStr, iterStr, arm, stepCountStr] = Array.from(
      P.sbNewtonConverges() as string[],
    );
    expect(status).toBe('ok');
    expect(Number(stateStr)).toBeCloseTo(1.5213797068045676, 10);
    expect(Math.abs(Number(valStr))).toBeLessThan(1e-10);
    expect(Number(iterStr)).toBeLessThanOrEqual(6);
    // Quadratic convergence lands on an IEEE-754 exact zero (f(x) === 0), which Root.close reports first.
    expect(arm).toBe('ExactZero');
    expect(Number(stepCountStr)).toBe(Number(iterStr));
  });

  it('finds the exact minimum x* = 1.35 via Minimise.goldenSection', () => {
    const [status, stateStr, valStr, iterStr, arm, stepCountStr] = Array.from(
      P.sbGoldenConverges() as string[],
    );
    expect(status).toBe('ok');
    expect(Number(stateStr)).toBeCloseTo(1.35, 5);
    expect(Number(valStr)).toBeCloseTo(0.35, 8);
    expect(Number(iterStr)).toBeGreaterThan(20);
    expect(arm).toBe('AbsoluteStep');
    expect(Number(stepCountStr)).toBeGreaterThan(20);
  });

  it('attributes BracketUlps termination to StoppingArm.Bracket', () => {
    const [status, stateStr, iterStr, arm] = Array.from(P.sbUlpBracketConverges() as string[]);
    expect(status).toBe('ok');
    expect(Number(stateStr)).toBeCloseTo(1.5213797068045676, 12);
    expect(Number(iterStr)).toBeGreaterThanOrEqual(45);
    expect(arm).toBe('Bracket');
  });

  it('returns typed NotConverged with StoppingArm.Cap when the cap is exhausted', () => {
    const [errorKind, lastStateStr, lastIterStr, lastArm, stepCountStr] = Array.from(
      P.sbNotConvergedRefusal() as string[],
    );
    expect(errorKind).toBe('NotConverged');
    expect(Number(lastStateStr)).toBeGreaterThan(1.0);
    expect(Number(lastStateStr)).toBeLessThan(2.0);
    expect(Number(lastIterStr)).toBe(4);
    expect(lastArm).toBe('Cap');
    expect(Number(stepCountStr)).toBe(4);
  });

  it('returns typed BracketInvalid before iteration 1 for same-sign or reversed bounds', () => {
    const [bisectErr, bisectSteps, goldenRevErr, goldenSteps] = Array.from(
      P.sbBracketInvalidRefusal() as string[],
    );
    expect(bisectErr).toBe('BracketInvalid');
    expect(Number(bisectSteps)).toBe(0);
    expect(goldenRevErr).toBe('BracketInvalid');
    expect(Number(goldenSteps)).toBe(0);
  });
});

describe('The Solver & Units Bench – DataFrame dimensional units & exact Decimal', () => {
  it('converts m -> km and km/h -> m/s with exact rationals and derives m/s from division', () => {
    const [status, distKm0, speedMs0, cruiseMs0, delta0, unitDistKm, unitSpeedMs, kmhToMsRatio] =
      Array.from(P.sbUnitValidConversion() as string[]);
    expect(status).toBe('ok');
    expect(Number(distKm0)).toBeCloseTo(1.25, 10);
    expect(Number(speedMs0)).toBeCloseTo(50, 10);
    expect(Number(cruiseMs0)).toBeCloseTo(50, 10);
    expect(Number(delta0)).toBeCloseTo(0, 10);
    expect(unitDistKm).toBe('km');
    expect(unitSpeedMs).toBe('m/s');
    expect(kmhToMsRatio).toBe('5/18');
  });

  it('refuses unconverted sums, incompatible additions/conversions, and affine Cel units', () => {
    const [
      unconvKind,
      unconvMsg,
      incompatAddKind,
      incompatAddMsg,
      incompatConvKind,
      incompatConvMsg,
      celErr,
    ] = Array.from(P.sbUnitRefusals() as string[]);
    expect(unconvKind).toBe('UnitMismatch');
    expect(unconvMsg).toContain('km');
    expect(incompatAddKind).toBe('UnitMismatch');
    expect(incompatAddMsg).toContain('m');
    expect(incompatAddMsg).toContain('s');
    expect(incompatConvKind).toBe('UnitMismatch');
    expect(incompatConvMsg).toContain('kg');
    expect(celErr).toBe('NonRatioUnit(Cel)');
  });

  it('computes exact Decimal 0.1 + 0.2 = 0.3, Quotient/Rounded modes, and typed refusals', () => {
    const [
      exactSum,
      floatSum,
      exactTen,
      exactQuotHalfEven,
      tie25HalfEven,
      tie35HalfEven,
      tie25HalfUp,
      tie35HalfUp,
      rawDivRefusal,
      mixedTypeRefusal,
    ] = Array.from(P.sbDecimalBench() as string[]);
    expect(exactSum).toBe('0.3');
    expect(floatSum).not.toBe('0.3');
    expect(floatSum).toContain('0.30000000000000004');
    expect(exactTen).toBe('3');
    expect(exactQuotHalfEven).toBe('3.33');
    // HalfEven rounds 2.5 -> 2 and 3.5 -> 4; HalfUp rounds 2.5 -> 3 and 3.5 -> 4
    expect(tie25HalfEven).toBe('2');
    expect(tie35HalfEven).toBe('4');
    expect(tie25HalfUp).toBe('3');
    expect(tie35HalfUp).toBe('4');
    expect(rawDivRefusal).toContain('TypeError');
    expect(rawDivRefusal).toContain('Quotient');
    expect(mixedTypeRefusal).toContain('TypeError');
  });
});

describe('The Solver & Units Bench – pure Fuaran-UI, wire, zero egress, boundary', () => {
  it('renders controls, tables, drawings and verdicts as pure Fuaran.UI nodes', () => {
    const pageSrc = readFileSync(join(repoRoot, 'app/showcase/SolverAndUnitsBench.fs'), 'utf8');
    expect(pageSrc).not.toMatch(/\bHtml\.(button|table|ul|ol|p|span|div)\b/);
    expect(pageSrc).toContain('open Fuaran.Compute.Solvers');
    expect(pageSrc).toContain('Fuaran.drawingSpec');
  });

  it('encodes the solver plot as a canonical Drawing and pipelines as wire JSON', () => {
    const wire = P.sbFigureWire() as string;
    const parsed = JSON.parse(wire) as { kind: { $type: string } };
    expect(typeof parsed).toBe('object');
    expect(parsed.kind.$type).toBe('Drawing');
    expect(wire).toContain('Polyline');
    expect(wire).toContain('Rectangle');
    expect(wire).toContain('Circle');
    expect(wire).toContain('Line');
    expect(wire).toContain('Label');

    const [unitWire, decWire] = Array.from(P.sbPipelineWires() as string[]);
    expect(JSON.parse(unitWire ?? '')).toBeTruthy();
    expect(unitWire).toContain('convert');
    expect(JSON.parse(decWire ?? '')).toBeTruthy();
    expect(decWire).toContain('quotient');
    expect(decWire).toContain('rounded');
  });

  it('opens no network connection and stays within the publication boundary', () => {
    const fsFiles = [
      'app/showcase/SolverAndUnitsBench.fs',
      'app/showcase/testing/SolverAndUnitsBenchProbes.fs',
    ];
    const fsText = fsFiles.map((f) => readFileSync(join(repoRoot, f), 'utf8')).join('\n');
    expect(fsText).not.toMatch(/\bfetch\s*\(/);
    expect(fsText).not.toMatch(/XMLHttpRequest|WebSocket|EventSource|sendBeacon/);

    const allText = [...fsFiles, 'test/solverAndUnitsBench.test.ts']
      .map((f) => readFileSync(join(repoRoot, f), 'utf8'))
      .join('\n');
    expect(allText.match(/[A-Za-z]:[\\/][A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/\/(?:home|Users|root|mnt)\/[A-Za-z0-9_.-]{2,}/g) ?? []).toEqual([]);
    expect(allText.match(/https?:\/\/[^"'\s\\]+/g) ?? []).toEqual([]);
  });
});
