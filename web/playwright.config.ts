import { defineConfig, devices } from "@playwright/test";

// End-to-end tests against a production build (tester skill: web desktop and mobile widths).
// The web server reads from e2e/stub-api.mjs, which answers only the ST-042 guest reads (profile,
// category and sitemap pages) from fixtures and 503 for anything else, so other pages render their
// "couldn't load" states. A local API on 5080 (the compose stack) can't change them (BUG-017); the
// browser's calls to 5080 are scripted per test.
const port = 3100;
const stubApiPort = 5999;
const stubApi = `http://127.0.0.1:${stubApiPort}`;

export default defineConfig({
  testDir: "./e2e",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: `http://localhost:${port}`,
    trace: "retain-on-failure",
  },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
  ],
  webServer: [
    {
      command: "node e2e/stub-api.mjs",
      env: { STUB_API_PORT: String(stubApiPort) },
      url: `${stubApi}/health`,
      reuseExistingServer: !process.env.CI,
    },
    {
      command: `pnpm exec next start -p ${port}`,
      env: {
        WEB_SERVER_API_BASE_URL: stubApi,
        OTEL_EXPORTER_OTLP_ENDPOINT: stubApi,
        // The QR standee is on here (ST-098); the site keeps its local default address.
        WEB_QR_STANDEE: "on",
        WEB_SITE_URL: "http://localhost:3000",
      },
      url: `http://localhost:${port}/en`,
      reuseExistingServer: !process.env.CI,
      timeout: 120_000,
    },
  ],
});
