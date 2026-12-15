// Phase 2078 — a model's tree inside the page's tree (app/ModelTree.fs).
//
// The page names a slot in its own tree with `ModelTree.slot`, a `Custom` node
// of the page's own component; the page draws its tree under `ModelTree.page`,
// the one runtime that serves that component. These tests hold the seam's one
// promise: only the page can name a slot. A tree drawn under any other runtime
// — a live panel's, an ask's, Run mode's — or in any state scope, that names
// the same module, component and slot id gets the renderer's placeholder, never
// the slot's content.
//
// Requires `pnpm run fable:app` (the app build) to have produced app/output/.

import { readdirSync } from 'node:fs';
import { resolve } from 'node:path';
import { describe, expect, it } from 'vitest';

const out = resolve(__dirname, '../app/output');
const fableModules = resolve(out, 'fable_modules');

/** The versioned package folder Fable emitted for `id` (e.g. `<id>.0.93.0`). */
const pkg = (id: string): string => {
  const hit = readdirSync(fableModules).find(
    (d) => d.startsWith(id + '.') && /\d/.test(d.charAt(id.length + 1)),
  );
  if (!hit) {
    throw new Error(`no Fable output folder for ${id} under ${fableModules}`);
  }
  return resolve(fableModules, hit);
};

const SECRET = 'slot-body-only-the-page-draws';
/** The renderer's placeholder for a component its runtime does not serve. */
const PLACEHOLDER = '[fuaran:custom fuaran-live.model-tree]';

async function harness() {
  const { createElement } = await import('react');
  const { renderToString } = await import('react-dom/server');
  // @ts-expect-error untyped Fable output
  const MT: any = await import('../app/output/ModelTree.js');
  // @ts-expect-error untyped Fable output
  const Ask: any = await import('../app/output/Ask.js');
  const Render: any = await import(resolve(pkg('Fuaran.UI.Renderer'), 'Render.fs.js'));
  const Runtime: any = await import(resolve(pkg('Fuaran.UI.Renderer'), 'Runtime.fs.js'));
  const Sources: any = await import(
    resolve(pkg('Fuaran.UI.Renderer.Core'), 'BindingResolver.fs.js')
  );
  const Egress: any = await import(resolve(pkg('Fuaran.UI.Renderer.Core'), 'Sanitize.fs.js'));

  // The page places the slot: from here on the page's runtime can draw it.
  const node = MT.slot('fl-test-slot', () => createElement('p', null, SECRET));

  const ignore = () => {};
  const asPage = () => renderToString(MT.draw(Egress.denyNonLocalEgress, ignore, node));
  const inScope = (scope: string, runtime: unknown) =>
    renderToString(Render.renderWithSourcesInScope(scope, Sources.empty, runtime, ignore, node));

  // The preview's and the audience window's draw: no scope, the default runtime.
  const asPreview = () => renderToString(Render.renderWithSources(Sources.empty, ignore, node));

  return { asPage, inScope, asPreview, MT, Ask, Runtime };
}

/** Drawn without the slot: the renderer's placeholder, never the slot's body. */
const refused = (html: string) => {
  expect(html).not.toContain(SECRET);
  expect(html).toContain(PLACEHOLDER);
};

describe('a model tree sits in the page only where the page names its slot', () => {
  it('the page draws its slot', async () => {
    const h = await harness();
    expect(h.asPage()).toContain(SECRET);
  }, 120_000);

  it('a tree drawn under a model runtime that names the slot gets nothing', async () => {
    const h = await harness();
    // An ask's deny-all runtime, in the ask's scope.
    refused(h.inScope('fl-ask-x', h.Ask.runtime.Value));
    // The renderer's default runtime (a panel's or Run mode's), in a panel's scope.
    refused(h.inScope('fl-panel-x', h.Runtime.diagnostic));
    // The preview's draw.
    refused(h.asPreview());
  }, 120_000);

  it("a tree drawn in any state scope gets nothing, even under the page's runtime", async () => {
    const h = await harness();
    refused(h.inScope('fl-panel-x', h.MT.page));
  }, 120_000);
});
