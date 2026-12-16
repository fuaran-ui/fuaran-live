// Phase 3184 — every showcase route mounts without throwing.
//
// THE ROUTE LIST IS DERIVED, NEVER HAND-KEPT. It is read, at collection time,
// from the two lists the showcase itself routes on: the page registry
// (`app/showcase/Registry.fs`, one `page "<id>"` entry per exhibit, each served
// at `#/demo/<id>`) and the pillars (`app/showcase/Pillars.fs`, `pillarSlug`,
// each served at `#/pillar/<slug>`). A page added to the registry is covered
// here without anyone editing this file. The shell's own routes — home,
// evaluation, contact — are the three the router names outright.
//
// The derivation is then CROSS-CHECKED against the running gallery: the first
// test opens the home page and every pillar page, collects every in-site link
// they render, and fails if the gallery links a route the derived list does
// not have, or the derived list has an exhibit the gallery does not link. A
// source layout the parse no longer reads therefore reds the gate rather than
// silently shrinking it.
//
// PER ROUTE, HARD: each route is its own test on a fresh page (one crash cannot
// blank the routes after it); no uncaught exception (`pageerror`); `<main>` has
// a heading and real text; and it is not the "Nothing here" page.
//
// CONSOLE ERRORS ARE PRINTED, NOT FAILED ON. Some pages reach the network (the
// evaluation feed, the Pyodide CDN, the relay hosts) and log a console error
// when it is unreachable, as on an offline or locked-down CI runner. Failing on
// those would need an allowlist of excused messages, and an allowlist of
// excuses is exactly the thing that lets a real error through unread. An
// uncaught exception is the signal that a page broke, and it fails hard;
// console errors are printed per route for a reader.
//
// A route that is red for a reason outside the change in hand would be marked
// `test.fail()` with a comment naming the page — never skipped — so the gate
// reds again the moment it starts passing and the marker goes stale. None is.
//
// THE SEALED FRAMES ARE CHECKED FROM OUTSIDE (Phase 3186). Two pages draw a
// document in the renderer's inline-document `Embed`, which is always
// `sandbox=""`: the page itself cannot read the frame back, so what the page
// states about it is checked here, from the browser's side of the seal.

import { readFileSync } from 'node:fs';
import { fileURLToPath } from 'node:url';

import { test, expect, type Page } from '@playwright/test';

import { worstContrast } from './contrast';

const showcaseDir = fileURLToPath(new URL('../../app/showcase/', import.meta.url));
const read = (file: string): string => readFileSync(showcaseDir + file, 'utf8');

const demoIds = [...read('Registry.fs').matchAll(/^\s+(?:\[\s*)?page\s*\r?\n\s+"([^"]+)"/gm)].map(
  (m) => m[1],
);
const pillarsSource = read('Pillars.fs');
const slugFunction = pillarsSource.slice(pillarsSource.indexOf('let pillarSlug'));
const slugBody = slugFunction.slice(0, slugFunction.indexOf('\nlet ', 1));
const pillarSlugs = [...slugBody.matchAll(/^\s+\| Pillar\.\w+ -> "([^"]+)"/gm)].map((m) => m[1]);

const shellRoutes = ['#/', '#/evaluation', '#/contact'];
const pillarRoutes = pillarSlugs.map((s) => `#/pillar/${s}`);
const demoRoutes = demoIds.map((id) => `#/demo/${id}`);
const routes = [...shellRoutes, ...pillarRoutes, ...demoRoutes];

test('the derived route list matches the running gallery', async ({ page }) => {
  expect(demoIds.length, 'registry pages parsed from Registry.fs').toBeGreaterThan(40);
  expect(pillarSlugs.length, 'pillar slugs parsed from Pillars.fs').toBeGreaterThan(3);
  expect(
    pillarSlugs.every((s) => /^[a-z-]+$/.test(s)),
    `pillar slugs look like slugs: ${pillarSlugs}`,
  ).toBe(true);

  const links = async (): Promise<string[]> =>
    (await page.$$eval('a[href^="#/"]', (as) => as.map((a) => a.getAttribute('href') ?? ''))).map(
      (h) => h.split('?')[0],
    );

  const seen = new Set<string>();
  await page.goto('/index.html#/');
  await page.waitForSelector('a[href^="#/pillar/"]');
  for (const h of await links()) seen.add(h);
  for (const p of pillarRoutes) {
    await page.goto('/index.html' + p);
    await page.waitForSelector('main a[href^="#/demo/"]');
    for (const h of await links()) seen.add(h);
  }

  const known = new Set(routes);
  const notDerived = [...seen].filter((h) => !known.has(h) && !known.has(h.replace(/\/$/, '')));
  const notLinked = demoRoutes.filter((r) => !seen.has(r));
  expect(notDerived, 'gallery links missing from the derived route list').toEqual([]);
  expect(notLinked, 'registered exhibits the gallery does not link').toEqual([]);
});

async function mount(page: Page, route: string): Promise<string[]> {
  const pageErrors: string[] = [];
  const consoleErrors: string[] = [];
  page.on('pageerror', (e) => pageErrors.push(e.message.split('\n')[0]));
  page.on('console', (m) => {
    if (m.type() === 'error') consoleErrors.push(m.text().split('\n')[0]);
  });

  const problems: string[] = [];
  try {
    await page.goto('/index.html' + route);
    const main = page.locator('main');
    await expect(main.locator('h1, h2, [role="heading"]').first()).toBeVisible({ timeout: 20_000 });
    // Let a lazily loaded page finish mounting before reading it.
    await page.waitForTimeout(1_500);
    // Bounded, so a page that hangs after a crash fails here rather than
    // timing the whole test out (a timeout is not a failure `test.fail()` accepts).
    const text = (await main.innerText({ timeout: 10_000 })).trim();
    if (text.length < 80) problems.push(`<main> has only ${text.length} characters of text`);
    if ((await page.locator('#ds-notfound').count()) > 0)
      problems.push('rendered the "Nothing here" page');
  } catch (e) {
    problems.push(`did not mount: ${(e as Error).message.split('\n')[0]}`);
  }
  for (const err of pageErrors) problems.push(`uncaught exception: ${err}`);
  for (const c of consoleErrors) console.log(`  [console error] ${route}: ${c}`);
  return problems;
}

for (const route of routes) {
  test(`mounts ${route}`, async ({ page }) => {
    const problems = await mount(page, route);
    console.log(
      `${problems.length === 0 ? 'ok  ' : 'FAIL'} ${route}${problems.length ? ' — ' + problems.join('; ') : ''}`,
    );
    expect(problems, `${route} failed to mount`).toEqual([]);
  });
}

test('every-screen: each frame lays out the column count its caption states', async ({ page }) => {
  await page.goto('/index.html#/demo/every-screen');
  for (const width of [375, 768, 1280]) {
    const caption = page.locator(`[data-fuaran-node-id='rw-cols-${width}']`);
    await expect(caption).toContainText(/\d+ columns?/, { timeout: 20_000 });
    const stated = Number(/(\d+) columns?/.exec(await caption.innerText())?.[1]);
    const screen = page.locator(`[data-fuaran-node-id='rw-screen-${width}']`);
    await screen.scrollIntoViewIfNeeded();
    const grid = page
      .frameLocator(`[data-fuaran-node-id='rw-screen-${width}'] iframe`)
      .locator('.fuaran-layout-grid');
    await expect(grid).toHaveCount(1, { timeout: 20_000 });
    const laidOut = await grid.evaluate(
      (g) => getComputedStyle(g).gridTemplateColumns.trim().split(/\s+/).length,
    );
    expect(
      laidOut,
      `the ${width}px frame's grid against its caption "${await caption.innerText()}"`,
    ).toBe(stated);
  }
});

test("degradation: rung 2's sealed frame draws the equation, the code and the open dialog", async ({
  page,
}) => {
  await page.goto('/index.html#/demo/degradation');
  const host = page.locator("[data-fuaran-node-id='dl-rung-2'] iframe");
  await expect(host).toHaveAttribute('sandbox', '', { timeout: 20_000 });
  const frame = page.frameLocator("[data-fuaran-node-id='dl-rung-2'] iframe");
  await expect(frame.locator('msup').first()).toBeVisible({ timeout: 20_000 });
  await expect(frame.locator('.fuaran-codeblock')).toHaveCount(3);
  await expect(frame.locator('.fuaran-modal-dialog')).toBeVisible();
  await expect(frame.locator('script')).toHaveCount(0);
  // The renderer's own no-JS tier, not the page's client math layer: native
  // MathML with the formal statement's operators as real <mo> elements.
  await expect(frame.locator('.katex')).toHaveCount(0);
  for (const op of ['∀', '⇒', '≤']) {
    await expect(frame.locator('mo', { hasText: op })).toHaveCount(1);
  }
  await expect(frame.locator('.dl-kw')).toHaveCount(0);
});

// A sealed document has its own root element, and the stylesheets choose the
// light or the dark values by the theme marker on it. Without the marker the
// frame mixes the two, and its text can land on a background of its own colour.
for (const [route, frameSelector, textSelector] of [
  ['#/demo/every-screen', "[data-fuaran-node-id='rw-screen-375'] iframe", '.fuaran-metric-value'],
  ['#/demo/degradation', "[data-fuaran-node-id='dl-rung-2'] iframe", '.fuaran-modal-dialog *'],
]) {
  test(`${route}: the sealed frame is readable in the dark theme`, async ({ page }) => {
    await page.goto('/index.html#/');
    await page.getByRole('button', { name: /dark theme/i }).click();
    await page.evaluate((hash) => (location.hash = hash), route);
    const frame = page.frameLocator(frameSelector);
    await expect(frame.locator('html')).toHaveAttribute('data-theme', 'dark', { timeout: 20_000 });
    const worst = await worstContrast(frame.locator(textSelector));
    expect(worst, 'the lowest text contrast in the frame').toBeGreaterThanOrEqual(4.5);
  });
}

test('the top bar: the current item is readable in both themes and the page keeps its width', async ({
  page,
}) => {
  await page.setViewportSize({ width: 1024, height: 768 });
  await page.goto('/index.html#/pillar/visual');
  const current = page.locator("[data-fuaran-node-id='ds-nav'] a[aria-current='page']");
  for (const next of ['dark', 'light']) {
    await expect(current).toHaveText('Visualisation');
    expect(await worstContrast(current), `before ${next}`).toBeGreaterThanOrEqual(4.5);
    await page.getByRole('button', { name: `Switch to ${next} theme` }).click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', next);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      1024,
    );
  }
  expect(await worstContrast(current), 'light').toBeGreaterThanOrEqual(4.5);
});

// The site's own look, where the renderer's defaults are a different design: a
// "chrome" surface paints a band behind the title, a caption is italic, a link
// is underlined, a section draws a frame. None of those is a crash, so nothing
// above sees one arrive.
test('the page frame keeps the site’s own type and ground', async ({ page }) => {
  const look = (id: string, inner = '') =>
    page
      .locator(`[data-fuaran-node-id='${id}']${inner}`)
      .first()
      .evaluate((e) => {
        const c = getComputedStyle(e);
        return {
          background: c.backgroundColor,
          border: c.borderTopWidth,
          style: c.fontStyle,
          line: c.textDecorationLine,
          size: c.fontSize,
        };
      });
  const clear = 'rgba(0, 0, 0, 0)';
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto('/index.html#/');
    for (const id of ['ds-topbar', 'ds-nav', 'ds-header', 'ds-footer'])
      expect((await look(id)).background, `${id} has no band behind it`).toBe(clear);
    const header = await look('ds-header', ' > *');
    expect([header.background, header.border], 'the title is not boxed').toEqual([clear, '0px']);
    expect((await look('ds-brand-tagline', ' p')).style).toBe('normal');
    expect((await look('ds-footer-credit', ' p')).style).toBe('normal');
    expect((await look('ds-brand-word', ' a')).line).toBe('none');
    expect((await look('ds-nav-value', ' a')).line).toBe('none');
    // The wordmark, the badge and the theme toggle share one line at any width.
    const middle = async (id: string) => {
      const box = (await page.locator(`[data-fuaran-node-id='${id}']`).boundingBox())!;
      return box.y + box.height / 2;
    };
    expect(Math.abs((await middle('ds-brand')) - (await middle('ds-theme-toggle')))).toBeLessThan(
      12,
    );
    // A card is one target: a click anywhere on it follows its link.
    // Pressed with the pointer already over it, because the hover style is what
    // could shrink the link that covers the card.
    const text = page.locator("[data-fuaran-node-id='ds-pcb-wire']");
    await text.scrollIntoViewIfNeeded();
    const at = (await text.boundingBox())!;
    await page.mouse.move(at.x + at.width / 2, at.y + at.height / 2);
    await page.waitForTimeout(300);
    await page.mouse.down();
    await page.mouse.up();
    await expect(page).toHaveURL(/#\/pillar\/wire$/);
  }
  await page.goto('/index.html#/demo/embedded');
  const honesty = await look('px-honesty-embedded');
  expect(honesty.background, 'the honesty section is not a box').toBe(clear);
  expect((await look('eb-frames-panel-note', ' p')).style).toBe('normal');
});

// The exhibit pages' own look, where a renderer default is a different design.
// Each check holds one shared cause, on one page that shows it.
test('the exhibit pages keep their own arrangement', async ({ page }) => {
  const style = (selector: string, property: string) =>
    page
      .locator(selector)
      .first()
      .evaluate((e, p) => getComputedStyle(e).getPropertyValue(p), property);
  const widths = (selector: string) =>
    page
      .locator(selector)
      .evaluateAll((es) => es.map((e) => Math.round(e.getBoundingClientRect().width)));

  // Tiles share a row in equal columns, and stand one to a row on a phone.
  const tiles = "[data-fuaran-node-id='bz-stall-wall'] > .fuaran-layout-grid > *";
  for (const width of [1280, 390]) {
    await page.setViewportSize({ width, height: 900 });
    await page.goto('/index.html#/demo/bazaar');
    await expect(page.locator(tiles).first()).toBeVisible({ timeout: 20_000 });
    const sizes = await widths(tiles);
    expect(Math.max(...sizes) - Math.min(...sizes), `tiles at ${width}px are equal`).toBeLessThan(
      2,
    );
    const grid = await widths("[data-fuaran-node-id='bz-stall-wall'] > .fuaran-layout-grid");
    const perRow = Math.floor(grid[0] / sizes[0]);
    if (width === 390) expect(perRow, 'one tile to a row on a phone').toBe(1);
    else expect(perRow, 'tiles share a row').toBeGreaterThanOrEqual(2);
  }

  // A page of thumbnails keeps to the phone's width.
  await page.goto('/index.html#/demo/grep-apps');
  await expect(page.locator("[data-fuaran-node-id='gy-wall']")).toBeVisible({ timeout: 20_000 });
  expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(390);

  // A row of buttons stays a row on a phone, wrapping where it must.
  await page.goto('/index.html#/demo/unit-test');
  const breaks = "[data-fuaran-node-id='ut-breaks'] > .fuaran-layout-stack";
  await expect(page.locator(breaks)).toBeVisible({ timeout: 20_000 });
  expect(await style(breaks, 'flex-direction')).toBe('row');

  // A secondary button draws one outline, its own, not a second one around it.
  await page.setViewportSize({ width: 1280, height: 900 });
  await page.goto('/index.html#/demo/teleport');
  const hop = "[data-fuaran-node-id='tp-hop']";
  await expect(page.locator(hop)).toBeVisible({ timeout: 20_000 });
  expect(await style(hop, 'border-top-width')).toBe('0px');
  expect(await style(`${hop} button`, 'border-top-width')).not.toBe('0px');
  // The boarding pass's QR code is drawn at its size, not squeezed to nothing.
  expect((await widths("[data-fuaran-node-id='tp-qr']"))[0]).toBeGreaterThan(100);

  // A wire drawer is a quiet line, not a framed bar.
  await page.goto('/index.html#/demo/infinite-skins');
  const drawer = "[data-fuaran-node-id='sk-wire'] > .fuaran-layout-disclosure";
  await expect(page.locator(drawer)).toBeVisible({ timeout: 20_000 });
  expect(await style(drawer, 'border-top-width')).toBe('0px');

  // A raised, titled group keeps its text off its edge.
  await page.goto('/index.html#/demo/time-machine');
  const inspect = "[data-fuaran-node-id='tm-inspect'] > .fuaran-box-group";
  await expect(page.locator(inspect)).toBeVisible({ timeout: 20_000 });
  expect(parseFloat(await style(inspect, 'padding-left'))).toBeGreaterThanOrEqual(12);
});

// ─── the Design Studio (Phase 3188) ───────────────────────────────────────────
// The drawer opens from the masthead, restyles the page through the custom
// properties alone (a child exhibit keeps what a visitor typed), makes no
// request to another origin, and its emergency reset is reachable at phone
// width in both themes. A `?studio=` link previews for the session only.

const pageVar = (page: Page, name: string): Promise<string> =>
  page.evaluate((n) => getComputedStyle(document.documentElement).getPropertyValue(n).trim(), name);

function offOrigin(page: Page): string[] {
  const own = new URL(test.info().project.use.baseURL ?? 'http://localhost').host;
  const seen: string[] = [];
  page.on('request', (q) => {
    const url = q.url();
    if (!/^(data|blob):/.test(url) && new URL(url).host !== own) seen.push(url);
  });
  return seen;
}

const drawer = (page: Page) => page.locator("[data-fuaran-node-id='ds-studio-drawer']");
const openStudio = async (page: Page) => {
  await page.locator("[data-fuaran-node-id='ds-studio-trigger'] button").click();
  await expect(drawer(page)).toBeVisible();
};

test('the Design Studio restyles the page and a child keeps what was typed', async ({ page }) => {
  const off = offOrigin(page);
  await page.goto('/index.html#/demo/intake');
  const field = page.locator('main input[type="text"], main textarea').first();
  await expect(field).toBeVisible({ timeout: 20_000 });
  await field.fill('kept across a restyle');
  const before = await pageVar(page, '--fuaran-surface-bg');
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toBeNull();

  await openStudio(page);
  expect(await worstContrast(drawer(page).locator('*')), 'drawer text').toBeGreaterThanOrEqual(4.5);
  await page.locator('#ds-studio-preset').selectOption('carbon-and-citron');
  await expect.poll(() => pageVar(page, '--fuaran-surface-bg')).not.toBe(before);
  await page.locator('#ds-studio-display-family').selectOption('eb-garamond');
  await expect.poll(() => pageVar(page, '--fuaran-font-display')).toMatch(/EB Garamond/);
  for (const policy of ['Rules', 'Elevation', 'Whitespace'])
    await page.locator('#ds-studio-separation').selectOption(policy);

  // A drag: the fast path writes the changed properties within a frame.
  await page.locator('#ds-studio-base-size').fill('17');
  await expect
    .poll(() => page.evaluate(() => document.documentElement.dataset.fuaranRestyle ?? ''))
    .toMatch(/^\d/);
  const [ms] = (await page.evaluate(() => document.documentElement.dataset.fuaranRestyle!)).split(
    ':',
  );
  expect(Number(ms), 'fast-path flush, ms').toBeLessThan(8);

  await expect(field).toHaveValue('kept across a restyle');
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toBeNull();

  await page.locator("[data-fuaran-node-id='ds-studio-reset'] button").click();
  await expect.poll(() => pageVar(page, '--fuaran-surface-bg')).toBe(before);
  await expect(field).toHaveValue('kept across a restyle');
  expect(off, 'requests to another origin').toEqual([]);
});

test('a hostile import is refused, the theme is kept, and nothing leaves the page', async ({
  page,
}) => {
  const off = offOrigin(page);
  await page.goto('/index.html#/demo/chart-atlas');
  await openStudio(page);
  await page.locator('#ds-studio-preset').selectOption('oxide-and-slate');
  const styled = await pageVar(page, '--fuaran-surface-bg');
  await page.getByRole('tab', { name: 'Expert' }).click();
  await page
    .locator('#ds-studio-import-text')
    .fill('{"schemaVersion":1,"overrides":{"color.accent.fg":"url(https://evil.example/x)"}}');
  await page
    .locator(
      "[data-fuaran-node-id='ds-studio-import'] button[type='submit'], [data-fuaran-node-id='ds-studio-import'] button",
    )
    .last()
    .click();
  await expect(page.locator("[data-fuaran-node-id='ds-studio-refusal']")).toBeVisible();
  expect(await pageVar(page, '--fuaran-surface-bg')).toBe(styled);
  expect(off, 'requests to another origin').toEqual([]);
});

for (const scheme of ['light', 'dark'] as const) {
  test(`the emergency reset is reachable at 390 px in the ${scheme} theme`, async ({ page }) => {
    await page.emulateMedia({ colorScheme: scheme });
    await page.setViewportSize({ width: 390, height: 800 });
    await page.goto('/index.html#/');
    await openStudio(page);
    const reset = page.locator("[data-fuaran-node-id='ds-studio-reset'] button");
    await expect(reset).toBeInViewport();
    expect(await worstContrast(reset), 'reset label').toBeGreaterThanOrEqual(4.5);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      390,
    );
  });
}

test('a ?studio= link previews for the session and Save alone stores it', async ({ page }) => {
  await page.goto('/index.html#/demo/chart-atlas?studio=v1.ultramarine.e30');
  const banner = page.locator("[data-fuaran-node-id='ds-studio-banner']");
  await expect(banner).toBeVisible({ timeout: 20_000 });
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toBeNull();
  await banner.getByRole('button', { name: /^Save/ }).click();
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toContain(
    'ultramarine',
  );
});

test('on the colour designer’s own page the drawer repeats none of its ids', async ({ page }) => {
  await page.goto('/index.html#/demo/colour-designer');
  await expect(page.locator('main h1, main h2').first()).toBeVisible({ timeout: 20_000 });
  await openStudio(page);
  await page.getByRole('tab', { name: 'Expert' }).click();
  await expect(page.locator("[data-fuaran-node-id='ds-studio-expert-note']")).toBeVisible();
  const repeated = await page.evaluate(() => {
    const seen = new Map<string, number>();
    for (const e of document.querySelectorAll('[id]')) seen.set(e.id, (seen.get(e.id) ?? 0) + 1);
    return [...seen].filter(([, n]) => n > 1).map(([id]) => id);
  });
  expect(repeated).toEqual([]);
});

// ─── design independence, measured (Phase 3189) ───────────────────────────────
// Two restyles from the drawer: the page's tree and state hashes hold, its
// design hashes move, and its own read-back of the painted page finds no
// contrast breach and nothing fetched from another origin.

test('design independence: two restyles move the design and nothing else', async ({ page }) => {
  const off = offOrigin(page);
  const fact = (id: string) =>
    page.locator(`[data-fuaran-node-id='${id}']`).innerText({ timeout: 20_000 });
  await page.goto('/index.html#/demo/design-independence');
  await expect(page.locator("[data-fuaran-node-id='di-p4-breaches']")).toBeVisible({
    timeout: 20_000,
  });
  const tree = await fact('di-p1-geometry');
  const state = await fact('di-p2-state');
  const recipes = [await fact('di-p3-recipe')];

  await openStudio(page);
  for (const preset of ['carbon-and-citron', 'oxide-and-slate']) {
    await page.locator('#ds-studio-preset').selectOption(preset);
    await expect.poll(() => fact('di-p3-recipe')).not.toBe(recipes[recipes.length - 1]);
    recipes.push(await fact('di-p3-recipe'));
  }
  await page.locator('#ds-studio-separation').selectOption('Borders');
  await expect.poll(() => fact('di-p3-recipe')).not.toBe(recipes[recipes.length - 1]);

  expect(await fact('di-p1-geometry')).toBe(tree);
  expect(await fact('di-p2-state')).toBe(state);
  for (const verdict of ['di-p1-verdict', 'di-p2-verdict', 'di-p3-verdict', 'di-p4-verdict'])
    await expect(page.locator(`[data-fuaran-node-id='${verdict}']`)).toHaveClass(
      /\bfuaran-tone-success\b/,
    );
  await expect.poll(() => fact('di-p4-breaches')).toMatch(/\b0\s*$/);
  expect(await fact('di-p4-requests')).toMatch(/\/ 0\s*$/);
  expect(off, 'requests to another origin').toEqual([]);
});
