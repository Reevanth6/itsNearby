import { defineConfig, devices } from "@playwright/test";
import { HAS_OWN_PORTS, SITE, SITE_PORT, STUB_API, STUB_API_PORT } from "./e2e/addresses";

// End-to-end tests against a production build (tester skill: web desktop and mobile widths).
// The web server reads from e2e/stub-api.mjs, which answers only the ST-042 guest reads (profile,
// category and sitemap pages) from fixtures and 503 for anything else, so other pages render their
// "couldn't load" states. A local API on 5080 (the compose stack) can't change them (BUG-017); the
// browser's calls to 5080 are scripted per test.
const reuseExistingServer = !process.env.CI && !HAS_OWN_PORTS;

export default defineConfig({
  testDir: "./e2e",
  fullyParallel: true,
  forbidOnly: !!process.env.CI,
  retries: process.env.CI ? 1 : 0,
  reporter: process.env.CI ? [["github"], ["html", { open: "never" }]] : "list",
  use: {
    baseURL: SITE,
    trace: "retain-on-failure",
  },
  projects: [
    { name: "desktop", use: { ...devices["Desktop Chrome"] } },
    { name: "mobile", use: { ...devices["Pixel 7"] } },
  ],
  webServer: [
    {
      command: "node e2e/stub-api.mjs",
      env: { STUB_API_PORT: String(STUB_API_PORT) },
      url: `${STUB_API}/health`,
      reuseExistingServer,
    },
    {
      command: `pnpm exec next start -p ${SITE_PORT}`,
      env: {
        WEB_SERVER_API_BASE_URL: STUB_API,
        OTEL_EXPORTER_OTLP_ENDPOINT: STUB_API,
        // The QR standee is on here (ST-098); the site keeps its local default address.
        WEB_QR_STANDEE: "on",
        WEB_SITE_URL: "http://localhost:3000",
      },
      url: `${SITE}/en`,
      reuseExistingServer,
      timeout: 120_000,
    },
  ],
});
