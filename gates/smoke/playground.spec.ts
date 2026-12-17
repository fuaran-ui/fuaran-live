// Phase 2078 — the playground, driven by a reader.
//
// Every test here drives the BUILT playground the way a visitor does — clicks,
// typing, the keyboard — with no key and no network call, and asserts what a
// reader sees: roles, accessible names and text. Nothing here names a class.
// That is deliberate: the playground's panes are being rewritten from one
// rendering idiom to another, and this gate is the evidence that the rewrite
// changed nothing a visitor meets. It must pass unchanged on both sides of it.
//
// EVERY TEST, HARD: no uncaught exception (`pageerror`), and the page is no
// wider than the window — each test runs once at 1024 px and once at 390 px
// (the two projects in `playground.config.ts`).
//
// TEXT CONTRAST is read in the page, in both themes, over the panes the
// rewrite owns. The floor is 4.5 (WCAG AA for body text). Where today's page
// reads lower, the floor below says so in a comment marked FINDING, set at
// what the page reads today: a floor is raised to 4.5 in the change that fixes
// it, never lowered. Every pane's lowest reading, and every text below 4.5
// anywhere on the page, is printed for a reader.
//
// SCREENSHOTS: with PLAYGROUND_SHOTS set to a directory, the 1024 px run saves
// every state in both themes there, for a reader comparing two builds.
//
// Console errors are printed, not failed on, for the reason the gallery's gate
// gives: an allowlist of excused messages is how a real error gets through.

import { test, expect, type Page, type TestInfo, type Locator } from '@playwright/test';

import { lowContrastTexts, worstContrast } from './contrast';

const shotsDir = process.env.PLAYGROUND_SHOTS;

/** Watch a page for uncaught exceptions; console errors are printed. */
function watch(page: Page): string[] {
  const errors: string[] = [];
  page.on('pageerror', (e) => errors.push(e.message.split('\n')[0]));
  page.on('console', (m) => {
    if (m.type() === 'error') console.log(`  [console error] ${m.text().split('\n')[0]}`);
  });
  return errors;
}

async function noOverflow(page: Page, where: string): Promise<void> {
  const { scroll, inner } = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    inner: window.innerWidth,
  }));
  expect(scroll, `the page is no wider than the window (${where})`).toBeLessThanOrEqual(inner);
}

/** The theme toggle, whichever way it currently points. */
const themeToggle = (page: Page): Locator =>
  page.getByRole('button', { name: /^Switch to (dark|light) theme$/ });

async function isDark(page: Page): Promise<boolean> {
  return (await themeToggle(page).getAttribute('aria-label')) === 'Switch to light theme';
}

async function setTheme(page: Page, dark: boolean): Promise<void> {
  if ((await isDark(page)) !== dark) await themeToggle(page).click();
  await expect(
    page.getByRole('button', { name: dark ? 'Switch to light theme' : 'Switch to dark theme' }),
  ).toBeVisible();
}

/** Save the current state in both themes (1024 px run, PLAYGROUND_SHOTS set). */
async function shoot(page: Page, info: TestInfo, name: string): Promise<void> {
  if (!shotsDir || info.project.name !== '1024') return;
  if ((await themeToggle(page).count()) === 0) {
    // A window with no theme toggle (the audience view) follows the stored
    // preference, so each theme is a reload under it.
    for (const dark of [false, true]) {
      await page.evaluate((d) => localStorage.setItem('fuaran-theme', d ? 'dark' : 'light'), dark);
      await page.reload();
      await page.waitForTimeout(1_000);
      await page.screenshot({
        path: `${shotsDir}/${name}-${dark ? 'dark' : 'light'}.png`,
        fullPage: true,
      });
    }
    await page.evaluate(() => localStorage.removeItem('fuaran-theme'));
    return;
  }
  const wasDark = await isDark(page);
  for (const dark of [false, true]) {
    await setTheme(page, dark);
    await page.waitForTimeout(300);
    await page.screenshot({
      path: `${shotsDir}/${name}-${dark ? 'dark' : 'light'}.png`,
      fullPage: true,
    });
  }
  await setTheme(page, wasDark);
}

/** The pane a level-2 heading titles: the section the heading heads. */
const paneOf = (page: Page, heading: string): Locator =>
  page.getByRole('heading', { name: heading, exact: true }).locator('xpath=ancestor::section[1]');

/** A "More tools" disclosure, by its summary text. */
const tool = (page: Page, summary: RegExp): Locator =>
  page.getByRole('group').filter({ hasText: summary });

async function openTool(page: Page, summary: RegExp): Promise<Locator> {
  const group = tool(page, summary).last();
  if ((await group.getAttribute('open')) === null) {
    await group.getByText(summary).first().click();
  }
  await expect(group).toHaveAttribute('open', /.*/);
  return group;
}

async function loadExample(page: Page, name: string): Promise<void> {
  await openTool(page, /Examples & pattern bank/);
  await page.getByRole('button', { name, exact: true }).click();
}

const preview = (page: Page): Locator => paneOf(page, 'Live preview');

/** The width of an element's left border: the bar a log entry carries. */
const barWidth = (entry: Locator): Promise<number> =>
  entry.evaluate((e) => parseFloat(getComputedStyle(e).borderLeftWidth));

/** How many lines an inline text runs to: one box per line. */
const lines = (text: Locator): Promise<number> => text.evaluate((e) => e.getClientRects().length);

/** Where an element ends on the right. */
const rightEdge = async (element: Locator): Promise<number> => {
  const box = (await element.boundingBox())!;
  return box.x + box.width;
};

/** Two controls sit on one line: a row of pills that wraps, rather than one control per line. */
async function onOneLine(a: Locator, b: Locator, what: string): Promise<void> {
  const [ba, bb] = [(await a.boundingBox())!, (await b.boundingBox())!];
  expect(
    Math.abs(ba.y + ba.height / 2 - (bb.y + bb.height / 2)),
    `${what} share a line`,
  ).toBeLessThan(Math.min(ba.height, bb.height) / 2);
}

/** An op the edit gate refuses on the Mode toggle example, laid over several lines. */
const pastedApply = 'apply({\n  "$type": "RemoveNode",\n  "target": "ex-toggle"\n})';

test.beforeEach(async ({ context }) => {
  await context.grantPermissions(['clipboard-read', 'clipboard-write']);
});

test('first paint: the chrome, the workspace and the tools', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await expect(page.getByRole('banner')).toContainText('fuaran');
  await expect(themeToggle(page)).toBeVisible();
  await expect(page.getByRole('heading', { name: 'See what UI-as-data can do.' })).toBeVisible();
  await expect(page.getByRole('textbox', { name: /key · in-tab only/ })).toBeVisible();
  await expect(page.getByRole('tab', { name: 'Conversation' })).toHaveAttribute(
    'aria-selected',
    'true',
  );
  await expect(page.getByRole('textbox', { name: /Describe a UI to build/ })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Send' })).toBeDisabled();
  await expect(preview(page)).toContainText('Your generated UI renders here.');
  await expect(page.getByRole('heading', { name: 'More tools' })).toBeVisible();
  // Examples opens while there is no tree; the other tools start closed.
  await expect(tool(page, /Examples & pattern bank/)).toHaveAttribute('open', /.*/);
  for (const closed of [/Console: query/, /Compare: Fuaran/, /Host fidelity/]) {
    await expect(tool(page, closed)).not.toHaveAttribute('open', /.*/);
  }
  await shoot(page, info, '01-first-paint');
  await noOverflow(page, 'first paint');
  expect(errors).toEqual([]);
});

test('the page links where it says, and a link a model emits is still refused', async ({
  page,
}, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  // The page's own links reach their destinations: no anchor on the page is
  // refused at boot (the docs link was, under the renderer's default-deny).
  await expect(page.getByRole('link', { name: 'Read the docs →' })).toHaveAttribute(
    'href',
    'https://fuaran-ui.io',
  );
  const hrefs = await page
    .locator('a[href]')
    .evaluateAll((as) => as.map((a) => a.getAttribute('href')));
  expect(hrefs.length).toBeGreaterThan(0);
  expect(hrefs.filter((h) => (h ?? '').includes('egress-refused'))).toEqual([]);
  // A model's tree gains nothing: an emitted link to the same host is still
  // refused in the preview. The tree arrives as a permalink, in a fresh tab.
  const wire = JSON.stringify({
    id: 'egress-probe',
    kind: {
      $type: 'Link',
      href: { $type: 'Static', value: 'https://fuaran-ui.io/guide' },
      label: 'A link a model emitted',
    },
  });
  const link = await page.context().newPage();
  const linkErrors = watch(link);
  await link.goto(
    '/index.html#t=' + encodeURIComponent(Buffer.from(wire, 'utf8').toString('base64')),
  );
  await expect(preview(link).getByText('A link a model emitted')).toBeVisible();
  expect(
    await preview(link)
      .locator('a')
      .evaluateAll((as) => as.map((a) => a.getAttribute('href') ?? '')),
  ).toEqual([expect.stringContaining('egress-refused')]);
  await expect(link.getByRole('link', { name: 'Read the docs →' })).toHaveAttribute(
    'href',
    'https://fuaran-ui.io',
  );
  await link.close();
  expect(errors).toEqual([]);
  expect(linkErrors).toEqual([]);
  void info;
});

test('the theme toggle flips the page and says which way it will go next', async ({
  page,
}, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await setTheme(page, false);
  const pageBackground = () =>
    page.getByRole('banner').evaluate((el) => {
      for (let e: Element | null = el; e; e = e.parentElement) {
        const c = getComputedStyle(e).backgroundColor;
        const parts = (c.match(/[\d.]+/g) ?? []).map(Number);
        if (parts.length === 3 || parts[3] === 1) return parts.slice(0, 3).reduce((a, b) => a + b);
      }
      return 765;
    });
  const light = await pageBackground();
  await themeToggle(page).click();
  await expect(page.getByRole('button', { name: 'Switch to light theme' })).toBeVisible();
  const dark = await pageBackground();
  expect(dark, 'the dark page is darker than the light one').toBeLessThan(light);
  await shoot(page, info, '02-theme');
  await themeToggle(page).click();
  await expect(page.getByRole('button', { name: 'Switch to dark theme' })).toBeVisible();
  await noOverflow(page, 'theme');
  expect(errors).toEqual([]);
});

test('the keyless demo runs to its end: transcript, the ask answered, the panels live', async ({
  page,
}, info) => {
  test.setTimeout(120_000);
  const errors = watch(page);
  await page.goto('/index.html');
  await page.getByRole('button', { name: /Watch a scripted agent/ }).click();
  const ask = page.getByRole('listitem').filter({ hasText: 'The agent asks – typed answer' });
  await expect(ask.getByRole('button', { name: 'Send typed answer' })).toBeVisible({
    timeout: 60_000,
  });
  await expect(ask).toContainText('awaiting your answer');
  await expect(ask.getByRole('combobox', { name: 'Deep-dive section' })).toBeVisible();
  await expect(
    page.getByRole('listitem').filter({ hasText: 'Audit the sample dashboard design' }),
  ).toHaveCount(1);
  await expect(
    page.getByRole('region').filter({ hasText: 'Audit progress' }).first(),
  ).toBeVisible();
  await shoot(page, info, '03-demo-ask');
  await ask.getByRole('button', { name: 'Send typed answer' }).click();
  await expect(ask).toContainText('resolved · Answered');
  await expect(page.getByText('Loop complete – the model is satisfied.')).toBeVisible({
    timeout: 60_000,
  });
  await expect(page.getByRole('listitem').filter({ hasText: /askUser/ })).toContainText(
    'Answered – section=data-bindings',
  );
  // The two live panels the run streamed stay in the conversation, filled in.
  await expect(page.getByText('Audit complete – 3 of 3 sections checked.').first()).toBeVisible();
  await expect(
    page.getByText('2. The orders table has no empty state', { exact: false }).first(),
  ).toBeVisible();
  // FINDING (2078 round A): the scripted demo streams PANELS into the
  // conversation and never emits a session tree, so the preview stays empty
  // after it. Asserted as today's behaviour.
  await expect(preview(page)).toContainText('Your generated UI renders here.');
  await expect(page.getByRole('button', { name: 'Clear' })).toBeEnabled();
  await shoot(page, info, '04-demo-done');
  await noOverflow(page, 'demo');
  expect(errors).toEqual([]);
});

/** How far a list's scrolling ancestor sits from its end, and from its top. */
const scrollOf = (list: Locator): Promise<{ fromEnd: number; fromTop: number; overflow: number }> =>
  list.evaluate((e) => {
    let a: HTMLElement | null = e as HTMLElement;
    while (a && !/auto|scroll/.test(getComputedStyle(a).overflowY)) a = a.parentElement;
    if (!a) return { fromEnd: 0, fromTop: 0, overflow: 0 };
    return {
      fromEnd: a.scrollHeight - a.scrollTop - a.clientHeight,
      fromTop: a.scrollTop,
      overflow: a.scrollHeight - a.clientHeight,
    };
  });

/** Where an element's middle sits, top to bottom. */
const middle = async (element: Locator): Promise<number> => {
  const box = (await element.boundingBox())!;
  return box.y + box.height / 2;
};

test('the transcript follows its newest row, and leaves a reader who scrolled up where they are', async ({
  page,
}, info) => {
  test.setTimeout(120_000);
  const errors = watch(page);
  await page.goto('/index.html');
  await page.getByRole('button', { name: /Watch a scripted agent/ }).click();
  const transcript = page.getByRole('list').filter({
    has: page.getByRole('listitem').filter({ hasText: 'Audit the sample dashboard design' }),
  });
  const ask = page.getByRole('listitem').filter({ hasText: 'The agent asks – typed answer' });
  const send = ask.getByRole('button', { name: 'Send typed answer' });
  await expect(send).toBeVisible({ timeout: 60_000 });
  // The rows streamed in untouched: the newest, the question, is in view.
  expect((await scrollOf(transcript)).overflow).toBeGreaterThan(100);
  await expect.poll(async () => (await scrollOf(transcript)).fromEnd).toBeLessThanOrEqual(24);

  // The reader scrolls up to read, and answers from the keyboard.
  // The pointer goes to the middle of the scroll area itself: `hover()` on the
  // list scrolls the list by a few pixels first, and a wheel that lands before
  // that settles stops short of the top by as much.
  const area = page.locator('#fl-transcript .fuaran-scrollarea');
  await area.scrollIntoViewIfNeeded();
  const box = (await area.boundingBox())!;
  await page.mouse.move(box.x + box.width / 2, box.y + box.height / 2);
  await page.mouse.wheel(0, -100_000);
  await expect.poll(async () => (await scrollOf(transcript)).fromTop).toBe(0);
  await send.evaluate((b) => (b as HTMLElement).focus({ preventScroll: true }));
  await page.keyboard.press('Enter');
  await expect(page.getByText('Loop complete – the model is satisfied.')).toBeAttached({
    timeout: 60_000,
  });
  // The rows the answer brought did not move the reader.
  expect((await scrollOf(transcript)).fromTop).toBe(0);
  await shoot(page, info, '04a-transcript-left-alone');

  // Back at the end, the transcript is the reader's to follow again.
  await page.mouse.wheel(0, 100_000);
  await expect.poll(async () => (await scrollOf(transcript)).fromEnd).toBeLessThanOrEqual(24);
  expect(errors).toEqual([]);
});

test('the prompt fits its card, and the send row is one line', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  const prompt = page.getByRole('textbox', { name: /Describe a UI to build/ });
  const card = page.getByRole('heading', { name: 'Conversation', exact: true });
  expect(await rightEdge(prompt)).toBeLessThanOrEqual((await rightEdge(card)) + 0.5);
  const send = page.getByRole('button', { name: 'Send', exact: true });
  const clear = page.getByRole('button', { name: 'Clear', exact: true });
  expect(Math.abs((await middle(send)) - (await middle(clear)))).toBeLessThanOrEqual(1.5);
  // The mic shows only where the browser can listen.
  const speak = page.getByRole('button', { name: /Speak/ });
  if ((await speak.count()) > 0) {
    expect(Math.abs((await middle(speak)) - (await middle(send)))).toBeLessThanOrEqual(1.5);
  }
  await shoot(page, info, '04b-prompt');
  expect(errors).toEqual([]);
});

test('loading an example renders it, and every Source tab shows it as text', async ({
  page,
}, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  await expect(preview(page).getByRole('region')).toContainText('Pick a mode');
  await expect(preview(page).getByRole('button', { name: 'Calm' })).toBeVisible();
  // A tree closes the examples, which stood open while there was none.
  await expect(tool(page, /Examples & pattern bank/)).not.toHaveAttribute('open', /.*/);
  await shoot(page, info, '05-example');
  const tabs = [
    'Wire JSON',
    'TypeScript',
    'Python',
    'F#',
    'C#',
    'VB',
    'Go',
    'Kotlin',
    'Rust',
    'Swift',
  ];
  for (const name of tabs) {
    await page.getByRole('tab', { name, exact: true }).click();
    await expect(page.getByRole('tab', { name, exact: true })).toHaveAttribute(
      'aria-selected',
      'true',
    );
    const panel = page.getByRole('tabpanel', { name, exact: true });
    await expect(panel).toContainText('ex-toggle');
    // Before a walk the card says how to start one, rather than naming the
    // whole text's line range.
    await expect(panel).toContainText(
      'walk the tree in the Editor to highlight the matching construct here',
    );
    await expect(panel).not.toContainText(/lines? \d+/);
  }
  await shoot(page, info, '06-source-swift');
  await noOverflow(page, 'source tabs');
  expect(errors).toEqual([]);
});

test('the Editor walks the tree, applies one edit and undoes it', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  await page.getByRole('tab', { name: 'Editor' }).click();
  await expect(page.getByRole('tab', { name: 'Editor' })).toHaveAttribute('aria-selected', 'true');
  await expect(page.getByText(/node 1 of \d+/)).toBeVisible();
  await page.getByRole('button', { name: '▾ Next' }).click();
  await expect(page.getByText(/node 2 of \d+/)).toBeVisible();
  // A walk below the root names where the construct sits in the Source card.
  await expect(page.getByRole('tabpanel', { name: 'Wire JSON' })).toContainText(/lines? \d+/);
  await page.getByRole('button', { name: '▴ Previous' }).click();
  await expect(page.getByText(/node 1 of \d+/)).toBeVisible();
  const heading = page.getByRole('textbox', { name: 'Heading', exact: true });
  await expect(heading).toHaveValue('Pick a mode');
  await heading.fill('Pick a mood');
  await heading.locator('xpath=ancestor::form[1]').getByRole('button', { name: 'Apply' }).click();
  await expect(preview(page).getByRole('region')).toContainText('Pick a mood');
  await shoot(page, info, '07-editor-edited');
  await page.getByRole('button', { name: '↶ Undo' }).click();
  await expect(preview(page).getByRole('region')).toContainText('Pick a mode');
  await expect(page.getByRole('button', { name: '↷ Redo' })).toBeEnabled();
  await noOverflow(page, 'editor');
  expect(errors).toEqual([]);
});

test('Run mode runs the emission: one interaction steps it, Inspect returns', async ({
  page,
}, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  const pane = preview(page);
  await expect(pane.getByRole('button', { name: 'Inspect' })).toBeDisabled();
  await pane.getByRole('button', { name: 'Run', exact: true }).click();
  await expect(pane.getByRole('button', { name: 'Inspect' })).toBeEnabled();
  await expect(pane.getByRole('button', { name: 'Run', exact: true })).toBeDisabled();
  await expect(pane).toContainText('performs: WriteToClipboard, Focus');
  await expect(pane).toContainText('refuses: Navigate, PushState, Download, ReadFileBody');
  await expect(pane).toContainText('Empty — no bounded action has written a key yet.');
  await expect(pane).toContainText('Click something in the running app');
  await pane.getByRole('button', { name: 'Bold' }).click();
  await expect(pane).toContainText(/1 · click on ex-toggle-bold/);
  // A step names its node by id, which is data: it reads in its own case.
  expect(await pane.innerText()).toContain('1 · click on ex-toggle-bold');
  await expect(pane.getByRole('term')).toHaveText('gallery.mode');
  await expect(pane.getByRole('definition')).toHaveText('"bold"');
  // FINDING (2078 round A, a package's): the step writes `gallery.mode` = "bold"
  // into the bounded store, but the running app's Switch still shows "Calm". The
  // program's re-resolution does not lower a Switch's `On` binding, and the
  // renderer's Switch reads only its state store, never the State source the page
  // furnishes. Today's behaviour is asserted, so the fix reddens this line.
  await expect(pane.getByRole('alert')).toContainText('Calm');
  await shoot(page, info, '08-run-mode');
  await pane.getByRole('button', { name: 'Inspect' }).click();
  await expect(pane.getByRole('button', { name: 'Run', exact: true })).toBeEnabled();
  await expect(pane).not.toContainText('performs: WriteToClipboard, Focus');
  await noOverflow(page, 'run mode');
  expect(errors).toEqual([]);
});

test('Run mode: the Sales explorer Region select does not yet take a pick', async ({ page }) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Sales explorer');
  const pane = preview(page);
  await pane.getByRole('button', { name: 'Run', exact: true }).click();
  await expect(pane.getByRole('button', { name: 'Inspect' })).toBeEnabled();
  const region = pane.getByRole('combobox', { name: 'Region' });
  await expect(region).toHaveValue('All');
  await region.selectOption('North');
  // FINDING (a package's): picking a region does nothing in Run mode. The program
  // re-resolves the tree against its store before it is drawn, and that pass
  // replaces the Select's `Value` State binding with its literal
  // (`UiWitness.resolveOwnFields`, the `NodeKind.Select` arm, in Fuaran.UI.Program).
  // The renderer's write-back then finds no State binding to write to
  // (`writeBackTo`, in Fuaran.UI.Renderer), so nothing is stored and nothing
  // redraws, and the control returns to the value it was drawn with. Today's
  // behaviour is asserted, so the fix reddens these lines: then the value is
  // 'North', and "Revenue in view" no longer reads the all-regions total.
  await expect(region).toHaveValue('All');
  await expect(pane).toContainText('176800.00');
  expect(errors).toEqual([]);
});

// A model's emission, run: a button whose id copies the page's own run-mode
// ids, and a fact whose text is bound to the state the button writes.
const runProbe = {
  id: 'probe',
  kind: {
    $type: 'Box',
    children: [
      {
        id: 'fl-run-surface',
        kind: {
          $type: 'Button',
          label: 'Make it bold',
          onClick: { $type: 'SetState', key: 'probe.word', value: 'bold' },
        },
      },
      {
        id: 'probe-fact',
        kind: {
          $type: 'Fact',
          label: 'The word',
          value: { $type: 'Bound', binding: { $type: 'State', key: 'probe.word' } },
        },
      },
    ],
    layout: { $type: 'Flex', direction: 'Vertical' },
  },
};

test('Run mode draws the app from its own state, and names the node a model named', async ({
  page,
}) => {
  const errors = watch(page);
  const wire = Buffer.from(JSON.stringify(runProbe), 'utf8').toString('base64');
  await page.goto(`/index.html#t=${encodeURIComponent(wire)}`);
  const pane = preview(page);
  await expect(pane.getByRole('button', { name: 'Make it bold' })).toBeVisible();
  await pane.getByRole('button', { name: 'Run', exact: true }).click();
  await expect(pane).toContainText('Click something in the running app');
  await pane.getByRole('button', { name: 'Make it bold' }).click();
  // The step names the button the model emitted, though its id is the page's.
  await expect(pane).toContainText('1 · click on fl-run-surface');
  await expect(pane.getByRole('definition')).toHaveText('"bold"');
  // The app is drawn from the program's store: the bound text reads it.
  await expect(pane).toContainText(/The word\s*bold/);
  expect(errors).toEqual([]);
});

test('the Console answers a query and records a refusal', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  const consoleTool = await openTool(page, /Console: query and poke the live tree/);
  await expect(consoleTool).toContainText('Nothing yet — run a call');
  const input = consoleTool.getByRole('textbox', { name: 'Console call' });
  const run = consoleTool.getByRole('button', { name: 'Run', exact: true });
  // An empty call runs nothing: the form refuses it at the field, which takes
  // the focus and says why, and the log stays empty.
  await run.click();
  await expect(input).toBeFocused();
  expect(await input.evaluate((e) => (e as HTMLInputElement).validationMessage)).not.toBe('');
  await expect(consoleTool).toContainText('Nothing yet — run a call');
  await expect(consoleTool.getByRole('listitem')).toHaveCount(0);
  // The example calls are a row that wraps, at a phone's width too.
  await onOneLine(
    consoleTool.getByRole('button', { name: 'inspectTree()' }),
    consoleTool.getByRole('button', { name: 'findNodes("Button")' }),
    'two example calls',
  );
  await consoleTool.getByRole('button', { name: 'inspectTree()' }).click();
  await expect(input).toHaveValue('inspectTree()');
  await run.click();
  const log = consoleTool.getByRole('list');
  await expect(log.getByRole('listitem').first()).toContainText('inspectTree()');
  await expect(log.getByRole('listitem').first()).toContainText('ex-toggle');
  // A call the console does not take is refused by name, and nothing applies.
  await input.fill('window.alert(1)');
  await input.press('Enter');
  const failed = log.getByRole('listitem').first();
  const message = failed.getByText(/is not one of this console's calls/);
  await expect(message).toBeVisible();
  // A failure says so in words, beside a heavier bar than a result's: not by
  // colour alone. Its message is prose: it wraps inside the entry, in no code block.
  await expect(failed.getByText('failed', { exact: true })).toBeVisible();
  expect(await barWidth(failed)).toBeGreaterThan(await barWidth(log.getByRole('listitem').nth(1)));
  expect(await message.evaluate((e) => e.closest('pre') === null)).toBe(true);
  expect(await lines(message)).toBeGreaterThan(1);
  expect(await rightEdge(message)).toBeLessThanOrEqual((await rightEdge(failed)) + 1);
  // An op the edit gate refuses is a logged refusal, and the tree is unchanged.
  // The call is pasted over several lines, as a JSON op usually is, and still runs.
  await input.fill('');
  await input.focus();
  await page.evaluate((call) => navigator.clipboard.writeText(call), pastedApply);
  await page.keyboard.press('ControlOrMeta+V');
  await run.click();
  const refused = log.getByRole('listitem').first();
  await expect(refused).toContainText('apply({');
  await expect(refused).toContainText(/"status": "(rejected|denied)"/);
  await expect(refused.getByText('refused', { exact: true })).toBeVisible();
  await expect(preview(page).getByRole('region')).toContainText('Pick a mode');
  // The JSON result is a code block whose lines wrap inside it, and its copy
  // control sits above the text rather than over it.
  const copy = refused.getByRole('button', { name: 'Copy' });
  const code = refused.getByText(/"status": "(rejected|denied)"/);
  expect((await code.boundingBox())!.y).toBeGreaterThanOrEqual(
    (await copy.boundingBox())!.y + (await copy.boundingBox())!.height,
  );
  expect(await code.evaluate((e) => e.scrollWidth <= e.clientWidth + 1)).toBe(true);
  await shoot(page, info, '09-console');
  await noOverflow(page, 'console');
  expect(errors).toEqual([]);
});

test('the pattern bank filters by kind and holes, and loads a pattern', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  const bank = await openTool(page, /Examples & pattern bank/);
  const count = bank.getByText(/^\d+ match · deterministic · 0 ms$/);
  await expect(count).toHaveText('10 match · deterministic · 0 ms');
  await bank.getByRole('button', { name: 'Metric', exact: true }).click();
  await expect(count).not.toHaveText('10 match · deterministic · 0 ms');
  await bank.getByRole('button', { name: 'Any', exact: true }).click();
  await expect(count).toHaveText('10 match · deterministic · 0 ms');
  await bank.getByRole('button', { name: 'data', exact: true }).click();
  await expect(bank.getByRole('button', { name: '✓ data', exact: true })).toBeVisible();
  await bank.getByRole('button', { name: '✓ numbers', exact: true }).click();
  await expect(bank.getByRole('button', { name: 'numbers', exact: true })).toBeVisible();
  await bank.getByRole('button', { name: 'numbers', exact: true }).click();
  // The kind and context choices are pills that wrap, at a phone's width too.
  await onOneLine(
    bank.getByRole('button', { name: 'Any', exact: true }),
    bank.getByRole('button', { name: 'Layout', exact: true }),
    'the first two kinds',
  );
  await onOneLine(
    bank.getByRole('button', { name: '✓ text', exact: true }),
    bank.getByRole('button', { name: '✓ numbers', exact: true }),
    'two context groups',
  );
  await shoot(page, info, '10-pattern-bank');
  // Each match is a card: its title over its summary, two texts, and the list
  // keeps a bounded height and scrolls.
  const title = bank.getByText('KPI card', { exact: true });
  const summary = bank.getByText('A single big value inside a titled card.', { exact: true });
  await expect(title).toBeVisible();
  await expect(summary).toBeVisible();
  expect((await summary.boundingBox())!.y).toBeGreaterThanOrEqual(
    (await title.boundingBox())!.y + (await title.boundingBox())!.height - 1,
  );
  const list = bank
    .getByRole('region')
    .filter({ has: page.getByRole('button', { name: /^KPI card / }) });
  expect((await list.boundingBox())!.height).toBeLessThanOrEqual(260);
  // The whole card is the control: a click on its summary loads the pattern.
  await summary.scrollIntoViewIfNeeded();
  const at = (await summary.boundingBox())!;
  await page.mouse.click(at.x + at.width / 2, at.y + at.height / 2);
  await expect(preview(page)).not.toContainText('Your generated UI renders here.');
  await expect(page.getByRole('tabpanel', { name: 'Wire JSON' })).toContainText('"$type"');
  // And the keyboard reaches it as one control.
  await page.goto('/index.html');
  const again = await openTool(page, /Examples & pattern bank/);
  await again.getByRole('button', { name: 'Metric', exact: true }).focus();
  let reached = false;
  for (let i = 0; i < 30 && !reached; i++) {
    await page.keyboard.press('Tab');
    reached = await again
      .getByRole('button', { name: /^KPI card / })
      .evaluate((e) => e === document.activeElement);
  }
  expect(reached, 'Tab reaches the KPI card').toBe(true);
  await page.keyboard.press('Enter');
  await expect(preview(page)).not.toContainText('Your generated UI renders here.');
  await expect(page.getByRole('tabpanel', { name: 'Wire JSON' })).toContainText('"$type"');
  await noOverflow(page, 'pattern bank');
  expect(errors).toEqual([]);
});

test('host fidelity previews the tree on two hosts', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  const hosts = await openTool(page, /Host fidelity/);
  const picker = hosts.getByRole('radiogroup', { name: 'Preview host' });
  await expect(picker.getByRole('radio', { name: 'fallback' })).toBeChecked();
  const fallbackSummary = await hosts
    .getByText(/nodes render at full fidelity on this host/)
    .innerText();
  await picker.getByRole('radio', { name: 'rich' }).click();
  await expect(picker.getByRole('radio', { name: 'rich' })).toBeChecked();
  await expect(hosts.getByText(/nodes render at full fidelity on this host/)).not.toHaveText(
    fallbackSummary,
  );
  await shoot(page, info, '11-host-rich');
  await picker.getByRole('radio', { name: 'speech' }).click();
  await expect(picker.getByRole('radio', { name: 'speech' })).toBeChecked();
  await expect(hosts).toContainText(/\d+ nodes on the speech view/);
  await noOverflow(page, 'host preview');
  expect(errors).toEqual([]);
});

test('Share makes a permalink, and the permalink reopens the tree', async ({
  page,
  context,
}, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  const examples = await openTool(page, /Examples & pattern bank/);
  await examples.getByRole('button', { name: 'Copy share link' }).click();
  await expect.poll(() => new URL(page.url()).hash).not.toBe('');
  const link = page.url();
  await shoot(page, info, '12-share');
  const reopened = await context.newPage();
  const reopenedErrors = watch(reopened);
  await reopened.goto(link);
  await expect(preview(reopened).getByRole('region')).toContainText('Pick a mode');
  await expect(reopened.getByRole('tabpanel', { name: 'Wire JSON' })).toContainText('ex-toggle');
  await noOverflow(reopened, 'permalink');
  expect(errors).toEqual([]);
  expect(reopenedErrors).toEqual([]);
});

test('?live=audience shows only the preview, driven from elsewhere', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html?live=audience');
  await expect(page.getByText(/Live audience – this screen is being driven/)).toBeVisible();
  await expect(page.getByRole('heading', { name: 'Live preview' })).toBeVisible();
  await expect(page.getByText('Your generated UI renders here.')).toBeVisible();
  await expect(page.getByRole('textbox', { name: /Describe a UI to build/ })).toHaveCount(0);
  await expect(page.getByRole('textbox', { name: /key · in-tab only/ })).toHaveCount(0);
  await shoot(page, info, '13-audience');
  await noOverflow(page, 'audience');
  expect(errors).toEqual([]);
});

test('?live=pair lands in the joiner panel', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html?live=pair');
  await expect(page.getByRole('heading', { name: 'Join a paired session' })).toBeVisible();
  await shoot(page, info, '14-pair');
  await noOverflow(page, 'pair');
  expect(errors).toEqual([]);
});

test('?studio= previews a Design Studio look for the session, and Revert undoes it', async ({
  page,
}, info) => {
  const errors = watch(page);
  const surface = () =>
    page.evaluate(() =>
      getComputedStyle(document.documentElement).getPropertyValue('--fuaran-surface-bg').trim(),
    );
  await page.goto('/index.html');
  await expect(page.getByRole('heading', { name: 'Live preview' })).toBeVisible();
  const published = await surface();
  // No masthead chrome: the drawer is the gallery's.
  await expect(page.locator("[data-fuaran-node-id='ds-studio-trigger']")).toHaveCount(0);
  await expect(page.locator("[data-fuaran-node-id='pg-studio-banner']")).toHaveCount(0);

  await page.goto('/index.html?studio=v1.ultramarine.e30');
  const banner = page.locator("[data-fuaran-node-id='pg-studio-banner']");
  await expect(banner).toBeVisible({ timeout: 20_000 });
  await expect.poll(surface).not.toBe(published);
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toBeNull();
  await shoot(page, info, '15-studio-preview');
  await noOverflow(page, 'studio preview');

  await banner.getByRole('button', { name: 'Revert' }).click();
  await expect(banner).toHaveCount(0);
  await expect.poll(surface).toBe(published);
  expect(await page.evaluate(() => localStorage.getItem('fuaran.studio.recipe.v1'))).toBeNull();
  expect(errors).toEqual([]);
});

test('a disclosure opens from the keyboard', async ({ page }, info) => {
  const errors = watch(page);
  await page.goto('/index.html');
  await loadExample(page, 'Mode toggle');
  const consoleTool = tool(page, /Console: query and poke the live tree/);
  await expect(consoleTool).not.toHaveAttribute('open', /.*/);
  // Tab to the Console's summary, as a keyboard user would.
  await page.getByRole('heading', { name: 'More tools' }).click();
  let reached = false;
  for (let i = 0; i < 40 && !reached; i++) {
    await page.keyboard.press('Tab');
    reached = await page.evaluate(() =>
      (document.activeElement?.textContent ?? '').includes('Console: query and poke the live tree'),
    );
  }
  expect(reached, 'Tab reaches the Console disclosure').toBe(true);
  await page.keyboard.press('Enter');
  await expect(consoleTool).toHaveAttribute('open', /.*/);
  await expect(consoleTool.getByRole('textbox', { name: 'Console call' })).toBeVisible();
  await page.keyboard.press('Enter');
  await expect(consoleTool).not.toHaveAttribute('open', /.*/);
  await shoot(page, info, '15-keyboard-disclosure');
  await noOverflow(page, 'keyboard disclosure');
  expect(errors).toEqual([]);
});

// The panes the rewrite owns, each with its contrast floor in each theme.
// FINDING floors are today's readings; a fix raises them to 4.5.
const floors: Record<string, { light: number; dark: number }> = {
  'the ask row': { light: 4.5, dark: 4.5 },
  'the Console': { light: 4.5, dark: 4.5 },
  'the pattern bank': { light: 4.5, dark: 4.5 },
  'Run mode': { light: 4.5, dark: 4.5 },
  'the tool summaries': { light: 4.5, dark: 4.5 },
};

for (const dark of [false, true]) {
  const theme = dark ? 'dark' : 'light';
  test(`text contrast in the ${theme} theme`, async ({ page }, info) => {
    // Colour does not change with the width; read it once, at 1024 px.
    test.skip(info.project.name !== '1024', 'contrast is read at 1024 px only');
    test.setTimeout(120_000);
    const errors = watch(page);
    await page.goto('/index.html');
    await setTheme(page, dark);

    const readings: Record<string, number> = {};
    // The ask row, mid-question.
    await page.getByRole('button', { name: /Watch a scripted agent/ }).click();
    const ask = page.getByRole('listitem').filter({ hasText: 'The agent asks – typed answer' });
    await expect(ask.getByRole('button', { name: 'Send typed answer' })).toBeVisible({
      timeout: 60_000,
    });
    readings['the ask row'] = await worstContrast(ask.locator('*'));
    await ask.getByRole('button', { name: 'Send typed answer' }).click();
    await expect(page.getByText('Loop complete – the model is satisfied.')).toBeVisible({
      timeout: 60_000,
    });

    // The pattern bank, with a kind selected.
    const bank = await openTool(page, /Examples & pattern bank/);
    await bank.getByRole('button', { name: 'Metric', exact: true }).click();
    const bankControls = bank.getByRole('button', {
      name: /^(Any|Layout|Metric|Card|Callout|Text|(✓ )?(text|numbers|data))$/,
    });
    readings['the pattern bank'] = Math.min(
      await worstContrast(bankControls),
      await worstContrast(bank.getByText(/match · deterministic/)),
    );

    await loadExample(page, 'Mode toggle');
    // The Console, with a result in its log.
    const consoleTool = await openTool(page, /Console: query and poke the live tree/);
    await consoleTool.getByRole('button', { name: 'treeRevision()' }).click();
    await consoleTool.getByRole('button', { name: 'Run', exact: true }).click();
    await expect(consoleTool.getByRole('listitem').first()).toContainText('treeRevision()');
    readings['the Console'] = await worstContrast(consoleTool.locator('*'));

    // Run mode, after one step.
    const pane = preview(page);
    await pane.getByRole('button', { name: 'Run', exact: true }).click();
    await pane.getByRole('button', { name: 'Bold' }).click();
    await expect(pane).toContainText(/1 · click on ex-toggle-bold/);
    readings['Run mode'] = await worstContrast(pane.locator('*'));

    readings['the tool summaries'] = await worstContrast(
      page.getByRole('group').locator('summary'),
    );

    for (const [pane, reading] of Object.entries(readings))
      console.log(`  ${theme} · ${pane}: lowest ${reading.toFixed(2)}`);
    for (const low of await lowContrastTexts(page.locator('body *')))
      console.log(`  ${theme} · below 4.5 on the page: ${low}`);
    for (const [pane, reading] of Object.entries(readings)) {
      expect(reading, `${pane} in the ${theme} theme`).toBeGreaterThanOrEqual(floors[pane][theme]);
    }
    expect(errors).toEqual([]);
  });
}

// Phase 3208 — the agent run through the MVU run helper, in a real browser.
// The keyless demo covers start, stop, start again and finish; a provider run
// against a routed fake of the provider's endpoint (a fake key, no network
// call leaves the page) covers a failed run, a stop, the stopped run's late
// answer, and a follow-up that resumes from the turns the stopped run had
// completed.

const stopButton = (page: Page): Locator => page.getByRole('button', { name: '◼ Stop' }).first();
const sendButton = (page: Page): Locator => page.getByRole('button', { name: 'Send', exact: true });
const promptBox = (page: Page): Locator =>
  page.getByRole('textbox', { name: 'Describe a UI to build (or an edit to make)' });

test('the demo stops while it asks, starts again and finishes', async ({ page }, info) => {
  test.setTimeout(150_000);
  const errors = watch(page);
  await page.goto('/index.html');
  const demo = page.getByRole('button', { name: /Watch a scripted agent/ });
  await demo.click();
  const ask = page.getByRole('listitem').filter({ hasText: 'The agent asks – typed answer' });
  await expect(ask.getByRole('button', { name: 'Send typed answer' })).toBeVisible({
    timeout: 60_000,
  });

  // Stop while the question is open: the run ends at once, the page says so,
  // and the question shows as declined.
  await stopButton(page).click();
  await expect(page.getByText('Stopped by you.')).toBeVisible();
  await expect(ask).toContainText('Declined');
  await expect(demo).toBeEnabled();
  await shoot(page, info, '3208-01-demo-stopped');

  // Start again: the demo asks under the same elicitation id every run, and the
  // page keys each question by its own run and row, so the stopped run's row
  // keeps its Declined outcome and exactly one question is open.
  await demo.click();
  const again = page
    .getByRole('listitem')
    .filter({ hasText: 'The agent asks – typed answer' })
    .filter({ hasText: 'awaiting your answer' });
  await expect(again).toHaveCount(1, { timeout: 60_000 });
  await expect(again.getByRole('button', { name: 'Send typed answer' })).toBeVisible();
  await expect(page.getByRole('button', { name: 'Send typed answer' })).toHaveCount(1);
  await expect(ask.filter({ hasText: 'Declined' })).toHaveCount(1);
  await again.getByRole('button', { name: 'Send typed answer' }).click();
  await expect(page.getByText('Loop complete – the model is satisfied.')).toBeVisible({
    timeout: 60_000,
  });
  await expect(page.getByText('Stopped by you.')).toHaveCount(1);
  await shoot(page, info, '3208-02-demo-again-done');
  expect(errors).toEqual([]);
});

test('a provider run fails, stops, stays stopped and resumes', async ({ page }, info) => {
  test.setTimeout(120_000);
  const errors = watch(page);
  const key = 'sk-ant-api03-PLAYWRIGHT-FAKE-KEY-3208';
  const bodies: { messages: { role: string; content: unknown }[] }[] = [];
  const held: (() => Promise<void>)[] = [];
  let script: ((n: number) => 'fail' | 'tool' | 'hold' | 'text')[] = [];

  const reply = (content: unknown[], stop: string) => ({
    status: 200,
    contentType: 'application/json',
    body: JSON.stringify({
      id: 'msg-probe',
      type: 'message',
      role: 'assistant',
      model: 'probe',
      content,
      stop_reason: stop,
      usage: { input_tokens: 3, output_tokens: 2 },
    }),
  });
  const toolTurn = (id: string) =>
    reply(
      [
        { type: 'text', text: 'Checking.' },
        { type: 'tool_use', id, name: 'getRuntimeErrors', input: {} },
      ],
      'tool_use',
    );

  // No request leaves the page: every call to the provider is answered here.
  await page.route('https://api.anthropic.com/**', async (route) => {
    const n = bodies.length;
    bodies.push(route.request().postDataJSON());
    const step = script[n]?.(n) ?? 'text';
    if (step === 'fail') {
      await route.fulfill({
        status: 500,
        contentType: 'application/json',
        body: JSON.stringify({ error: { message: `upstream rejected x-api-key ${key}` } }),
      });
    } else if (step === 'tool') {
      await route.fulfill(toolTurn(`tu-${n}`));
    } else if (step === 'hold') {
      held.push(() => route.fulfill(toolTurn(`tu-${n}`)));
    } else {
      await route.fulfill(reply([{ type: 'text', text: 'All done.' }], 'end_turn'));
    }
  });

  await page.goto('/index.html');
  await page.getByPlaceholder(/key · in-tab only/).fill(key);

  // 1. A run that fails: it ends, the failure is shown, and the key is not.
  script = [() => 'fail'];
  await promptBox(page).fill('build a metric');
  await sendButton(page).click();
  await expect(page.getByText(/agent error:/)).toBeVisible({ timeout: 30_000 });
  await expect(sendButton(page)).toBeVisible();
  expect(await page.locator('body').innerText()).not.toContain(key);
  await shoot(page, info, '3208-03-provider-failed');

  // 2. A run with one completed turn, stopped while its second call is out.
  const first = bodies.length;
  script = [...script, () => 'tool', () => 'hold'];
  await promptBox(page).fill('build a metric again');
  await sendButton(page).click();
  await expect.poll(() => held.length, { timeout: 30_000 }).toBe(1);
  await stopButton(page).click();
  await expect(page.getByText('Stopped by you.')).toBeVisible();
  await expect(sendButton(page)).toBeVisible();

  // 3. The stopped run's late answer: a tool turn, which a run still going
  // would follow with another call. None comes.
  const before = bodies.length;
  await held[0]!();
  await page.waitForTimeout(1_500);
  expect(bodies.length).toBe(before);
  await shoot(page, info, '3208-04-provider-stopped');

  // 4. A follow-up resumes from the turn the stopped run completed: its tool
  // call and that call's result, then the new prompt.
  script = [...script, () => 'text'];
  await promptBox(page).fill('now add a heading');
  await sendButton(page).click();
  await expect(page.getByText('Loop complete – the model is satisfied.')).toBeVisible({
    timeout: 30_000,
  });
  const resumed = bodies[before]!.messages;
  const completed = JSON.stringify(bodies[first + 1]!.messages);
  expect(completed).toContain(`"tu-${first}"`);
  expect(resumed.length).toBe(bodies[first + 1]!.messages.length + 1);
  expect(JSON.stringify(resumed.slice(0, -1))).toBe(completed);
  expect(JSON.stringify(resumed[resumed.length - 1])).toContain('now add a heading');
  await shoot(page, info, '3208-05-provider-resumed');
  expect(errors).toEqual([]);
});
