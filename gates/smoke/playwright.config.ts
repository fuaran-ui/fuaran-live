import { fileURLToPath } from 'node:url';

import { defineConfig } from '@playwright/test';

// Phase 3184 — the showcase page-load gate.
//
// Serves the BUILT showcase (`dist-showcase/`; the `smoke:showcase` npm script
// runs `build:showcase` first) and mounts every registered page route in a real
// browser. Nothing else in the suite mounts a showcase page, so a page that
// throws on mount was green everywhere before this gate existed.
//
// The preview port is 24074, inside the client band this repo's own
// `ports.json` declares (24070-24079), clear of the dev server (24070) and of
// the parity and measure previews.
//
// PLAYWRIGHT_CHANNEL drives an installed browser (`msedge`, `chrome`) on a
// machine where the Playwright browser binaries are not installed; CI installs
// chromium and leaves it unset.

const PORT = 24074;

export default defineConfig({
  testDir: '.',
  // The playground's gate shares this folder and has its own config.
  testMatch: 'showcase.spec.ts',
  fullyParallel: false,
  workers: 1,
  forbidOnly: !!process.env.CI,
  retries: 0,
  timeout: 60_000,
  reporter: process.env.CI ? 'github' : 'list',
  use: {
    baseURL: `http://localhost:${PORT}`,
    ...(process.env.PLAYWRIGHT_CHANNEL ? { channel: process.env.PLAYWRIGHT_CHANNEL } : {}),
  },
  webServer: {
    command: `vite preview --outDir dist-showcase --port ${PORT} --strictPort`,
    // Playwright spawns the command with cwd = this config file's directory,
    // where vite preview finds no build output — pin the repo root.
    cwd: fileURLToPath(new URL('../..', import.meta.url)),
    url: `http://localhost:${PORT}/index.html`,
    reuseExistingServer: false,
    timeout: 60_000,
  },
});
