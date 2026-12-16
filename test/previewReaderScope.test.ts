// Phase 2078 — the agent's DOM reader measures the tree the preview draws.
//
// The self-debug loop reads the rendered preview (`Agent.createBrowserDomReader`)
// to see what actually rendered: sizes, overflow, hidden nodes. It scopes the
// read to the preview with a selector, so the page's own chrome — which also
// carries `data-fuaran-node-id` — is never measured. A selector nothing on the
// page carries reads an empty report, and the loop repairs blind: it did, while
// the reader named `.fl-preview` and the preview no longer drew that class.
//
// This reads the source rather than a browser: `App.js` boots the page when it
// is imported. The page's tree is all `Node` now (round E), so the selector
// names the node ids of the slots the page draws the session tree in: each must
// be a slot `App.fs` places, by the name `Navigator.fs` gives it.

import { readFileSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const read = (path: string): string => readFileSync(resolve(__dirname, '..', path), 'utf8');

/** The selector `App.fs` hands the reader, resolved through a named value. */
function readerSelector(): string {
  const app = read('app/App.fs');
  const call = app.match(/Agent\.createBrowserDomReader\s+(\S+)/);
  expect(call, 'App.fs creates the browser DOM reader').not.toBeNull();
  const arg = call![1]!;
  if (arg.startsWith('"')) return JSON.parse(arg) as string;
  expect(arg).toBe('Navigator.previewScope');
  const named = read('app/navigator/Navigator.fs').match(/let previewScope =\s*("[^"]+")/);
  expect(named, 'Navigator.fs names the preview scope').not.toBeNull();
  return JSON.parse(named![1]!) as string;
}

describe('the agent reads the preview it draws', () => {
  it('the reader is scoped to the slots the session tree is drawn in', () => {
    const selector = readerSelector();
    const ids = selector.split(',').map((part) => {
      const m = part.trim().match(/^\[data-fuaran-node-id='([a-z][a-z0-9-]*)'\]$/);
      expect(m, `"${part.trim()}" names one node id`).not.toBeNull();
      return m![1]!;
    });
    expect(ids.length).toBeGreaterThan(0);

    const navigator = read('app/navigator/Navigator.fs');
    const app = read('app/App.fs');
    const slotNames = [...navigator.matchAll(/\[<Literal>\]\s*let (\w+) = "([^"]+)"/g)];
    for (const id of ids) {
      const named = slotNames.find((m) => m[2] === id);
      expect(named, `Navigator.fs names the slot "${id}"`).toBeDefined();
      expect(app, `App.fs draws the slot "${id}"`).toContain(
        `ModelTree.slot Navigator.${named![1]}`,
      );
    }
  });
});
