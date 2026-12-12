import { defineConfig, devices } from "@playwright/test";

// End-to-end tests against a production build (tester skill: web desktop and mobile widths).
// No API: pages render their empty or "couldn't load" states. The server is pointed at a port
// nothing listens on, so a local API on 5080 (the compose stack) can't change them (BUG-017).
const port = 3100;
const unreachableApi = "http://127.0.0.1:5999";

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
  webServer: {
    command: `pnpm exec next start -p ${port}`,
    env: { WEB_SERVER_API_BASE_URL: unreachableApi },
    url: `http://localhost:${port}/en`,
    reuseExistingServer: !process.env.CI,
    timeout: 120_000,
  },
});
