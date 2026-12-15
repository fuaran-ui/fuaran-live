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

async function noOverflow(page: Page, where: string, findingPx = 0): Promise<void> {
  const { scroll, inner } = await page.evaluate(() => ({
    scroll: document.documentElement.scrollWidth,
    inner: window.innerWidth,
  }));
  expect(scroll, `the page is no wider than the window (${where})`).toBeLessThanOrEqual(
    inner + findingPx,
  );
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
    .filter((e) => e.checkVisibility())
    .map((e) => {
      const [a, b] = [luminance(rgba(getComputedStyle(e).color)), luminance(background(e))];
      return (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
    });
  return ratios.length === 0 ? 21 : Math.min(...ratios);
}

/** Every visible text below 4.5 in the page, for the printed report. */
function lowContrastTexts(elements: Element[]): string[] {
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
  return elements
    .filter((e) => (e.textContent ?? '').trim() !== '' && e.children.length === 0)
    .filter((e) => e.checkVisibility())
    .map((e) => {
      const [a, b] = [luminance(rgba(getComputedStyle(e).color)), luminance(background(e))];
      const r = (Math.max(a, b) + 0.05) / (Math.min(a, b) + 0.05);
      return { r, t: (e.textContent ?? '').trim().slice(0, 48) };
    })
    .filter((x) => x.r < 4.5)
    .map((x) => `${x.r.toFixed(2)}  ${x.t}`);
}

/** The pane a level-2 heading titles: the heading's own container. */
const paneOf = (page: Page, heading: string): Locator =>
  page.getByRole('heading', { name: heading, exact: true }).locator('xpath=..');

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
    await expect(panel).toContainText(/lines \d+–\d+/);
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
  // FINDING (2078 round A): at 390 px the Editor's tree walk lays out 16 px wider
  // than the window. Allowed at exactly today's width; a fix sets it to 0.
  await noOverflow(page, 'editor', info.project.name === '390' ? 16 : 0);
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
  await expect(pane.getByRole('term')).toHaveText('gallery.mode');
  await expect(pane.getByRole('definition')).toHaveText('"bold"');
  // FINDING (2078 round A): the step writes `gallery.mode` = "bold" into the
  // bounded store, but the running app's Switch still shows the "Calm" branch,
  // and the renderer logs a policy-gate refusal of the button's own SetState.
  // Not asserted either way: the store and the journal are the run's record.
  await shoot(page, info, '08-run-mode');
  await pane.getByRole('button', { name: 'Inspect' }).click();
  await expect(pane.getByRole('button', { name: 'Run', exact: true })).toBeEnabled();
  await expect(pane).not.toContainText('performs: WriteToClipboard, Focus');
  await noOverflow(page, 'run mode');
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
  // An empty call runs nothing: the form refuses it, and the log stays empty.
  await run.click();
  await expect(consoleTool).toContainText('Nothing yet — run a call');
  await expect(consoleTool.getByRole('listitem')).toHaveCount(0);
  await consoleTool.getByRole('button', { name: 'inspectTree()' }).click();
  await expect(input).toHaveValue('inspectTree()');
  await run.click();
  const log = consoleTool.getByRole('list');
  await expect(log.getByRole('listitem').first()).toContainText('inspectTree()');
  await expect(log.getByRole('listitem').first()).toContainText('ex-toggle');
  // A call the console does not take is refused by name, and nothing applies.
  await input.fill('window.alert(1)');
  await input.press('Enter');
  await expect(log.getByRole('listitem').first()).toContainText(
    "is not one of this console's calls",
  );
  // An op the edit gate refuses is a logged refusal, and the tree is unchanged.
  await input.fill('apply({"$type":"RemoveNode","target":"ex-toggle"})');
  await run.click();
  await expect(log.getByRole('listitem').first()).toContainText(/"status": "(rejected|denied)"/);
  await expect(preview(page).getByRole('region')).toContainText('Pick a mode');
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
  await shoot(page, info, '10-pattern-bank');
  await bank.getByRole('button', { name: /^KPI card / }).click();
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
    readings['the ask row'] = await ask.locator('*').evaluateAll(worstContrast);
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
      await bankControls.evaluateAll(worstContrast),
      await bank.getByText(/match · deterministic/).evaluateAll(worstContrast),
    );

    await loadExample(page, 'Mode toggle');
    // The Console, with a result in its log.
    const consoleTool = await openTool(page, /Console: query and poke the live tree/);
    await consoleTool.getByRole('button', { name: 'treeRevision()' }).click();
    await consoleTool.getByRole('button', { name: 'Run', exact: true }).click();
    await expect(consoleTool.getByRole('listitem').first()).toContainText('treeRevision()');
    readings['the Console'] = await consoleTool.locator('*').evaluateAll(worstContrast);

    // Run mode, after one step.
    const pane = preview(page);
    await pane.getByRole('button', { name: 'Run', exact: true }).click();
    await pane.getByRole('button', { name: 'Bold' }).click();
    await expect(pane).toContainText(/1 · click on ex-toggle-bold/);
    readings['Run mode'] = await pane.locator('*').evaluateAll(worstContrast);

    readings['the tool summaries'] = await page
      .getByRole('group')
      .locator('summary')
      .evaluateAll(worstContrast);

    for (const [pane, reading] of Object.entries(readings))
      console.log(`  ${theme} · ${pane}: lowest ${reading.toFixed(2)}`);
    for (const low of await page.locator('body *').evaluateAll(lowContrastTexts))
      console.log(`  ${theme} · below 4.5 on the page: ${low}`);
    for (const [pane, reading] of Object.entries(readings)) {
      expect(reading, `${pane} in the ${theme} theme`).toBeGreaterThanOrEqual(floors[pane][theme]);
    }
    expect(errors).toEqual([]);
  });
}
