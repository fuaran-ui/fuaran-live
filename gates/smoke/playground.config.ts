import { fileURLToPath } from 'node:url';

import { defineConfig } from '@playwright/test';

// Phase 2078 — the playground behaviour gate.
//
// Serves the BUILT playground (`dist/`; the `smoke:playground` npm script runs
// `build` first) and drives it in a real browser: first paint, the theme, the
// keyless demo run, the examples, the Source and Editor tabs, Run mode, the
// Console, the pattern bank, the host preview, a permalink, the two `?live=`
// windows and a keyboard-opened disclosure. Before this gate nothing mounted
// the playground, so a pane that threw was green everywhere.
//
// The preview port is 24075, inside the client band this repo's own
// `ports.json` declares (24070-24079), clear of the dev server (24070), the
// measure preview (24071) and the gallery's smoke preview (24074).
//
// PLAYWRIGHT_CHANNEL drives an installed browser (`msedge`, `chrome`) on a
// machine where the Playwright browser binaries are not installed; CI installs
// chromium and leaves it unset.

const PORT = 24075;

export default defineConfig({
  testDir: '.',
  testMatch: 'playground.spec.ts',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: 0,
  timeout: 90_000,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL: `http://localhost:${PORT}`,
    ...(process.env.PLAYWRIGHT_CHANNEL ? { channel: process.env.PLAYWRIGHT_CHANNEL } : {}),
  },
  // Every test at a laptop width and at a phone width: the page must be no
  // wider than the window at either.
  projects: [
    { name: '1024', use: { viewport: { width: 1024, height: 800 } } },
    { name: '390', use: { viewport: { width: 390, height: 844 } } },
  ],
  webServer: {
    command: `vite preview --outDir dist --port ${PORT} --strictPort`,
    // Playwright spawns the command with cwd = this config file's directory,
    // where vite preview finds no build output — pin the repo root.
    cwd: fileURLToPath(new URL('../..', import.meta.url)),
    url: `http://localhost:${PORT}/index.html`,
    reuseExistingServer: false,
    timeout: 60_000,
  },
});
