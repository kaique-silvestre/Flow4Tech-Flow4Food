import { defineConfig } from "@playwright/test";

/**
 * Browser tests of the Control Tower (F4-0289): web only, so one project at the computer size of ADR-019 (1440x900).
 * The control is served by `vite preview` (the production build); the API is answered inside the page (`e2e/api-simulada.ts`), no backend.
 * `PW_CHROMIUM` points at an installed Chromium when the one Playwright wants is missing; `PW_PORT` moves the preview server (default 4174).
 */
const executablePath = process.env["PW_CHROMIUM"];
const launchOptions = executablePath ? { executablePath, args: ["--no-sandbox"] } : { args: ["--no-sandbox"] };
const porta = process.env["PW_PORT"] ?? "4174";

export default defineConfig({
  testDir: "e2e",
  outputDir: "e2e-results/artifacts",
  fullyParallel: false,
  workers: 1,
  timeout: 60_000,
  reporter: [["list"]],
  use: {
    baseURL: `http://127.0.0.1:${porta}`,
    trace: "off",
    launchOptions,
  },
  projects: [{ name: "computer-1440x900", use: { viewport: { width: 1440, height: 900 }, deviceScaleFactor: 1 } }],
  webServer: {
    command: `pnpm run build && pnpm exec vite preview --host 127.0.0.1 --port ${porta} --strictPort`,
    url: `http://127.0.0.1:${porta}/control/`,
    reuseExistingServer: !process.env["CI"],
    timeout: 180_000,
  },
});
