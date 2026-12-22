// Phase 1940 — playground session-lifecycle hardening probes:
//   - Run-follows-tree (`withSession` across every session-replacing handler)
//   - `ClearConversation` resets `RefineBaseline`, `Site`, `ParityFixture`, `Run`
//   - `AgentDone` error path clears `RefineBaseline`
//   - Single tick chain (`Tick` epoch + `beginRun`)
//   - Pure `update` (`SetKey`, `Share` defer side effects to Cmd; `StopAgent` is the model's alone)
//   - Permalink decoder refusal message, byte cap, no deprecated escape/unescape
//   - Showcase CSP `script-src` pinned to Pyodide distribution path
//
// Requires `pnpm run fable:app` to have produced `app/output/`.

import { readFileSync } from 'node:fs';
import { join } from 'node:path';
import { describe, expect, it } from 'vitest';

// @ts-expect-error untyped Fable output
import * as App from '../app/output/App.js';
// @ts-expect-error untyped Fable output
import * as Permalink from '../app/output/Permalink.js';
import { PYODIDE_BASE } from '../app/showcase/pyodide';

const repoRoot = join(__dirname, '..');

const runTreeWire = JSON.stringify({
  id: 'root',
  kind: {
    $type: 'Box',
    children: [
      {
        id: 'bump',
        kind: {
          $type: 'Button',
          label: 'Click me',
          onClick: { $type: 'SetState', key: 'clicks', value: 'clicked!' },
          variant: 'Primary',
        },
      },
      {
        id: 'readout',
        kind: {
          $type: 'Markdown',
          text: {
            $type: 'Bound',
            binding: { $type: 'State', defaultValue: 'not clicked yet', key: 'clicks' },
          },
        },
      },
    ],
    layout: { $type: 'Flex', direction: 'Vertical', wrap: false },
    role: 'Dashboard',
  },
});

const otherTreeWire = JSON.stringify({
  id: 'other',
  kind: {
    $type: 'Metric',
    format: { $type: 'Currency', code: 'GBP' },
    label: 'Revenue',
    tone: 'Brand',
    value: { $type: 'Static', value: 1234.5 },
  },
});

const validOpWire = JSON.stringify({
  $type: 'UpdateStyle',
  style: { emphasis: 'Loud', tone: 'Success', weight: 'Spacious' },
  target: 'bump',
});

function startedRunModel() {
  const m0 = App.probeStepLoadTree(runTreeWire, App.probeEmptyModel());
  const m1 = App.probeStepToggleRun(m0);
  const m2 = App.probeStepRunInteract('bump', m1);
  const s = App.probeSummary(m2);
  expect(s.RunActive).toBe(true);
  expect(s.RunStateCount).toBe(1);
  return m2;
}

describe('Phase 1940 — Run follows session tree across every replacing handler', () => {
  it('LoadTree clears active Run', () => {
    const running = startedRunModel();
    const next = App.probeStepLoadTree(otherTreeWire, running);
    const s = App.probeSummary(next);
    expect(s.RunActive).toBe(false);
    expect(s.TreeJson).toContain('"id":"other"');
  });

  it('AgentSession clears active Run', () => {
    const running = startedRunModel();
    const next = App.probeStepAgentSession(otherTreeWire, running);
    expect(App.probeSummary(next).RunActive).toBe(false);
  });

  it('NavigatorEdit clears active Run', () => {
    const running = startedRunModel();
    const next = App.probeStepNavigatorEdit(validOpWire, running);
    expect(App.probeSummary(next).RunActive).toBe(false);
  });

  it('SiteAction (page bundle load) clears active Run', () => {
    const running = startedRunModel();
    const bundle = JSON.stringify({
      $pages: 'fuaran-page-set',
      version: 1,
      pages: [{ name: 'Home', tree: JSON.parse(otherTreeWire) }],
    });
    const next = App.probeStepSiteLoad(bundle, running);
    const s = App.probeSummary(next);
    expect(s.RunActive).toBe(false);
    expect(s.HasSite).toBe(true);
  });

  it('ConsoleRun keeps Run on read-only query, clears Run and emits delta on apply', () => {
    const running = App.probeWithPresenting(true, startedRunModel());

    const queryOut = App.probeStepConsoleRun('inspectTree()', running);
    expect(App.probeSummary(queryOut.Model).RunActive).toBe(true);
    expect(queryOut.CmdCount).toBe(0);

    const applyOut = App.probeStepConsoleRun(`apply(${validOpWire})`, running);
    expect(App.probeSummary(applyOut.Model).RunActive).toBe(false);
    // mathEnhanceCmd + presentDeltaCmd (non-empty because presenting=true)
    expect(applyOut.CmdCount).toBe(2);
  });

  it('LiveReceive clears Run and does not re-broadcast', () => {
    const running = App.probeWithPresenting(true, startedRunModel());
    const out = App.probeStepLiveReceive(otherTreeWire, running);
    const s = App.probeSummary(out.Model);
    expect(s.RunActive).toBe(false);
    expect(s.TreeJson).toContain('"id":"other"');
    // Only mathEnhanceCmd — presentDeltaCmd [] folds to Cmd.none
    expect(out.CmdCount).toBe(1);
  });

  it('ClearConversation clears Session, Run, RefineBaseline, Site, and ParityFixture', () => {
    let m = startedRunModel();
    m = App.probeWithRefineBaseline('make it bold', m);
    m = App.probeWithParityFixture(m);
    const bundle = JSON.stringify({
      $pages: 'fuaran-page-set',
      version: 1,
      pages: [{ name: 'Home', tree: JSON.parse(otherTreeWire) }],
    });
    m = App.probeStepSiteLoad(bundle, m);
    m = App.probeStepToggleRun(m);

    const before = App.probeSummary(m);
    expect(before.HasTree).toBe(true);
    expect(before.RunActive).toBe(true);
    expect(before.HasRefineBaseline).toBe(true);
    expect(before.HasSite).toBe(true);
    expect(before.HasParityFixture).toBe(true);

    const cleared = App.probeStepClear(m);
    const after = App.probeSummary(cleared);
    expect(after.HasTree).toBe(false);
    expect(after.RunActive).toBe(false);
    expect(after.HasRefineBaseline).toBe(false);
    expect(after.HasSite).toBe(false);
    expect(after.HasParityFixture).toBe(false);
  });

  it('AgentDone error path clears RefineBaseline, while success preserves it', () => {
    const base = App.probeWithRefineBaseline(
      'keep my edits',
      App.probeStepLoadTree(runTreeWire, App.probeEmptyModel()),
    );
    expect(App.probeSummary(base).HasRefineBaseline).toBe(true);

    // Since Phase 3208 a run's end names its run, and only the run in flight
    // takes it, so the run is begun first.
    const running = App.probeStepBeginRun(base).Model;
    expect(App.probeSummary(running).HasRefineBaseline).toBe(true);

    const okDone = App.probeStepAgentDone('', running);
    expect(App.probeSummary(okDone).HasRefineBaseline).toBe(true);

    const errDone = App.probeStepAgentDone('network timeout', running);
    expect(App.probeSummary(errDone).HasRefineBaseline).toBe(false);
  });
});

describe('Phase 1940 — Single tick chain via run epoch', () => {
  it('drops a stale Tick from an earlier run after AgentDone -> new run', () => {
    const m0 = App.probeEmptyModel();
    const run1 = App.probeStepBeginRun(m0);
    expect(run1.Epoch).toBe(1);
    expect(App.probeSummary(run1.Model).AgentRunning).toBe(true);

    const tick1 = App.probeStepTick(1, run1.Model);
    expect(tick1.Reissued).toBe(true);
    expect(App.probeSummary(tick1.Model).Elapsed).toBe(1);

    const done1 = App.probeStepAgentDone('', tick1.Model);
    expect(App.probeSummary(done1).AgentRunning).toBe(false);

    const run2 = App.probeStepBeginRun(done1);
    expect(run2.Epoch).toBe(2);
    expect(App.probeSummary(run2.Model).Elapsed).toBe(0);

    // Pending Tick(1) arrives while run 2 is active — must be dropped!
    const staleTick = App.probeStepTick(1, run2.Model);
    expect(staleTick.Reissued).toBe(false);
    expect(App.probeSummary(staleTick.Model).Elapsed).toBe(0);

    // Current Tick(2) advances run 2 and re-issues
    const liveTick = App.probeStepTick(2, staleTick.Model);
    expect(liveTick.Reissued).toBe(true);
    expect(App.probeSummary(liveTick.Model).Elapsed).toBe(1);
  });
});

describe('Phase 1940 — Pure update for SetKey, Share, StopAgent', () => {
  it('SetKey and Share defer side effects to Cmd, and StopAgent changes only the model', () => {
    const m0 = App.probeStepLoadTree(runTreeWire, App.probeEmptyModel());

    const setKeyRes = App.probeStepSetKey('sk-pure-test-key', m0);
    expect(setKeyRes.HasCmd).toBe(true);
    expect(App.probeSummary(setKeyRes.Model).KeyPresent).toBe(true);
    expect(App.probeKeyStoreHas('anthropic')).toBe(false);

    const shareRes = App.probeStepShare(setKeyRes.Model);
    expect(shareRes.HasCmd).toBe(true);

    // Since Phase 3208 a Stop is the model's alone: the run leaves the listing
    // and the runtime stops its resource, so there is no effect to defer.
    const running = App.probeStepBeginRun(setKeyRes.Model).Model;
    const stopRes = App.probeStepStopAgent(running);
    expect(stopRes.HasCmd).toBe(false);
    expect(App.probeSummary(stopRes.Model).AgentRunning).toBe(false);
  });
});

describe('Phase 1940 — Permalink gate, CSP restriction, lazy staticRender, and .gitignore', () => {
  it('refuses an invalid-tree permalink with the decoder message and enforces byte cap', () => {
    const badTreePayload = btoa(JSON.stringify({ id: 'x', kind: { $type: 'NotARealKind' } }));
    const badRes = Permalink.decodeFlat(badTreePayload);
    expect(badRes.Ok).toBe(false);
    expect(badRes.Error).not.toBe('');

    const badB64 = Permalink.decodeFlat('%%%not-base64%%%');
    expect(badB64.Ok).toBe(false);
    expect(badB64.Error).not.toBe('');

    const oversized = 'A'.repeat(Permalink.maxPayloadBytes + 1);
    const overRes = Permalink.decodeFlat(oversized);
    expect(overRes.Ok).toBe(false);
    expect(overRes.Error).toContain(String(Permalink.maxPayloadBytes));
  });

  it('round-trips non-ASCII UTF-8 through shareUrl (encodeURIComponent) and fromHash', () => {
    const utf8Tree = JSON.stringify({
      id: 'utf8-metric',
      kind: {
        $type: 'Metric',
        format: { $type: 'Currency', code: 'GBP' },
        label: 'Revenue — £1k 🚀',
        tone: 'Brand',
        value: { $type: 'Static', value: 42 },
      },
    });
    expect(Permalink.roundTrips(utf8Tree)).toBe(true);

    const prevWindow = (globalThis as Record<string, unknown>).window;
    try {
      const mockLocation = { origin: 'https://fuaran-ui.io', pathname: '/', hash: '' };
      (globalThis as Record<string, unknown>).window = { location: mockLocation };

      const url: string = Permalink.shareUrlWire(utf8Tree);
      expect(url.startsWith('https://fuaran-ui.io/#t=')).toBe(true);
      mockLocation.hash = url.slice('https://fuaran-ui.io/'.length);
      const restored = Permalink.fromHashFlat();
      expect(restored).toEqual({ Present: true, Ok: true, Error: '' });

      // An invalid-tree `#t=` fragment is refused with the decoder's error message.
      mockLocation.hash =
        '#t=' + encodeURIComponent(btoa(JSON.stringify({ id: 'x', kind: { $type: 'BadKind' } })));
      const refused = Permalink.fromHashFlat();
      expect(refused.Present).toBe(true);
      expect(refused.Ok).toBe(false);
      expect(refused.Error).not.toBe('');
    } finally {
      if (prevWindow === undefined) {
        delete (globalThis as Record<string, unknown>).window;
      } else {
        (globalThis as Record<string, unknown>).window = prevWindow;
      }
    }
  });

  it('Permalink.fs uses no deprecated escape/unescape and uses encodeURIComponent', () => {
    const src = readFileSync(join(repoRoot, 'app/Permalink.fs'), 'utf8');
    expect(src).not.toMatch(/\bunescape\s*\(/);
    expect(src).not.toMatch(/\bescape\s*\(/);
    expect(src).toContain('encodeURIComponent');
  });

  it('App.fs computes staticRender lazily only when Run is None', () => {
    const src = readFileSync(join(repoRoot, 'app/App.fs'), 'utf8');
    expect(src).not.toContain('let staticRender =');
    expect(src).toContain('let renderStatic () =');
  });

  it('vite.config.ts restricts script-src to the pinned Pyodide path, not the whole CDN origin', () => {
    const src = readFileSync(join(repoRoot, 'vite.config.ts'), 'utf8');
    expect(src).toContain('PYODIDE_BASE');
    expect(PYODIDE_BASE).toContain('https://cdn.jsdelivr.net/pyodide/v');
    expect(src).not.toMatch(/script-src[^`]*\$\{pyodideCdn\}/);
    expect(src).toMatch(/script-src[^`]*\$\{pyodideScriptPath\}/);
  });

  it('vite.config.ts includes trustedTypesDirectives in showcaseCsp', () => {
    const src = readFileSync(join(repoRoot, 'vite.config.ts'), 'utf8');
    expect(src).toContain(`require-trusted-types-for 'script'`);
    expect(src).toContain(`trusted-types fuaran-renderer`);
    const showcaseBlock = src.slice(src.indexOf('const showcaseCsp'), src.indexOf('const devCsp'));
    expect(showcaseBlock).toContain('...trustedTypesDirectives');
  });

  it('.gitignore ignores .claude/launch.json and drops stale lockfile/vendor lines', () => {
    const gi = readFileSync(join(repoRoot, '.gitignore'), 'utf8');
    expect(gi).toContain('.claude/launch.json');
    expect(gi).not.toContain('intentionally not committed');
    expect(gi).not.toContain('app/showcase/vendor/');
  });

  it('Phase 3036 — vite.config.ts server.fs.allow does not expose parent ".." directory', () => {
    const src = readFileSync(join(repoRoot, 'vite.config.ts'), 'utf8');
    const serverBlock = src.slice(src.indexOf('server:'), src.indexOf('preview:'));
    expect(serverBlock).toContain('allow:');
    expect(serverBlock).not.toMatch(/['"]\.\.['"]/);
  });
});
