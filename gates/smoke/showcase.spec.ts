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
// A route that is red for a reason outside the change in hand is marked
// `test.fail()` with a comment naming the page — never skipped — so the gate
// reds again the moment it starts passing and the marker goes stale.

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

/** Routes red today for a reason outside Phase 3184, each naming its page. */
const knownFailures: Record<string, string> = {
  // The Degradation exhibit (legacy bridge page): throws "This document
  // requires 'TrustedHTML' assignment" from an Element.setAttribute call under
  // the showcase's Trusted Types policy, and never mounts.
  '#/demo/degradation': 'degradation',
  // The Every Screen exhibit (legacy bridge page): the same Trusted Types
  // setAttribute exception.
  '#/demo/every-screen': 'every-screen',
  // The Intake exhibit (legacy bridge page): throws "s.toLowerCase is not a
  // function" on mount and never renders.
  '#/demo/intake': 'intake',
};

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
    if (knownFailures[route]) test.fail();
    const problems = await mount(page, route);
    console.log(
      `${problems.length === 0 ? 'ok  ' : 'FAIL'} ${route}${problems.length ? ' — ' + problems.join('; ') : ''}`,
    );
    expect(problems, `${route} failed to mount`).toEqual([]);
  });
}
