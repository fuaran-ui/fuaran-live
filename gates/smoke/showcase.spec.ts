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

/** The lowest text contrast ratio among `elements`; runs in the page. */
function worstContrast(elements: Element[]): number {
  const rgba = (c: string) => (c.match(/[\d.]+/g) ?? []).map(Number);
  const luminance = ([r, g, b]: number[]) => {
    const f = (v: number) =>
      v / 255 <= 0.03928 ? v / 255 / 12.92 : ((v / 255 + 0.055) / 1.055) ** 2.4;
    return 0.2126 * f(r) + 0.7152 * f(g) + 0.0722 * f(b);
  };
  const background = (el: Element | null): number[] => {
    for (let e = el; e; e = e.parentElement) {
      const c = rgba(getComputedStyle(e).backgroundColor);
      if (c.length === 3 || c[3] === 1) return c;
    }
    return [255, 255, 255];
  };
  const ratios = elements
    .filter((e) => (e.textContent ?? '').trim() !== '' && e.children.length === 0)
    .map((e) => {
      const [a, b] = [luminance(rgba(getComputedStyle(e).color)), luminance(background(e))];
      return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    });
  return ratios.length === 0 ? 0 : Math.min(...ratios);
}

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
    const worst = await frame.locator(textSelector).evaluateAll(worstContrast);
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
    expect(await current.evaluateAll(worstContrast), `before ${next}`).toBeGreaterThanOrEqual(4.5);
    await page.getByRole('button', { name: `Switch to ${next} theme` }).click();
    await expect(page.locator('html')).toHaveAttribute('data-theme', next);
    expect(await page.evaluate(() => document.documentElement.scrollWidth)).toBeLessThanOrEqual(
      1024,
    );
  }
  expect(await current.evaluateAll(worstContrast), 'light').toBeGreaterThanOrEqual(4.5);
});
