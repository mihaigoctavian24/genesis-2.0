import { defineConfig, devices } from "@playwright/test";
import { webPort } from "./scripts/fixtures/env.mjs";

/*
 * The browser matrix of SRS-NFR-CMP-01. Desktop projects run at the frame size of the approved design (1440x900), the
 * phone ones at 390x844. Microsoft Edge needs the installed browser, so it runs only in CI. The server is the
 * standalone build on top of the fixture stack (scripts/lhci-stack.mjs); build it first with `npm run build:fixture`.
 * Locally, set FIXTURE_SUPABASE_PORT when a Supabase of the Supabase CLI holds port 54321.
 */
const CI = Boolean(process.env.CI);
const DESKTOP = { width: 1440, height: 900 };
const PHONE = { width: 390, height: 844 };
const port = webPort();

export default defineConfig({
  testDir: "e2e",
  // The visual suites compare against the Pencil frames on a developer machine; fonts and OS differ in CI.
  ...(CI ? { grepInvert: /@visual/ } : {}),
  forbidOnly: CI,
  retries: CI ? 1 : 0,
  workers: CI ? 2 : 1,
  reporter: CI ? [["github"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: `http://localhost:${port}`,
    trace: "retain-on-failure",
  },
  webServer: {
    command: "node scripts/lhci-stack.mjs",
    url: `http://localhost:${port}/ro/login`,
    reuseExistingServer: !CI,
    timeout: 120_000,
    stdout: "ignore",
    stderr: "pipe",
  },
  projects: [
    { name: "chromium-desktop", use: { ...devices["Desktop Chrome"], viewport: DESKTOP } },
    {
      name: "chromium-telefon",
      use: { ...devices["Pixel 7"], viewport: PHONE, isMobile: true, hasTouch: true },
    },
    { name: "webkit-desktop", use: { ...devices["Desktop Safari"], viewport: DESKTOP } },
    {
      name: "webkit-telefon",
      use: { ...devices["iPhone 15"], viewport: PHONE, isMobile: true, hasTouch: true },
    },
    { name: "firefox-desktop", use: { ...devices["Desktop Firefox"], viewport: DESKTOP } },
    ...(CI
      ? [
          {
            name: "msedge-desktop",
            use: { ...devices["Desktop Edge"], channel: "msedge", viewport: DESKTOP },
          },
        ]
      : []),
  ],
});
