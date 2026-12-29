import { createServer, type IncomingMessage, type ServerResponse } from "node:http";
import type { AddressInfo } from "node:net";
import { signedIn, SITE } from "./scripted-api";
import { expect, test as base } from "./watched";

// BUG-070: a page is left just as it renews the session. The API has taken its refresh cookie, and
// takes each one once: used again, it ends the session (DEC-098). A scripted route would answer
// inside the page that is gone, so these tests have an API of their own, over the network, with a
// real cookie.

const REFRESH = "/v1/auth/token/refresh";

class RenewingApi {
  /** The number in the only cookie it takes; null once one was used twice: the session is over. */
  private current: number | null = 1;
  private onRenewal: () => void = () => {};
  renewals = 0;
  answerAfterMs = 0;

  readonly server = createServer((request, response) => {
    response.setHeader("Access-Control-Allow-Origin", SITE);
    response.setHeader("Access-Control-Allow-Credentials", "true");
    response.setHeader("Access-Control-Allow-Headers", "authorization, content-type, x-device-id");
    if (request.method === "OPTIONS") response.writeHead(204).end();
    else if (request.url === REFRESH) this.renew(request, response);
    else response.writeHead(503).end();
  });

  start(answerAfterMs: number): void {
    this.current = 1;
    this.renewals = 0;
    this.answerAfterMs = answerAfterMs;
  }

  /** Resolves when a renewal has reached the API, before it is answered. */
  nextRenewal(): Promise<void> {
    return new Promise((resolve) => (this.onRenewal = resolve));
  }

  /** As the API does it: the old token is spent as the call arrives, whoever hears the answer. */
  private renew(request: IncomingMessage, response: ServerResponse): void {
    this.renewals += 1;
    const token = /refresh=(\d+)/.exec(request.headers.cookie ?? "")?.[1];
    this.current =
      this.current !== null && token === String(this.current) ? this.current + 1 : null;
    const { current } = this;
    setTimeout(() => {
      if (current === null) return response.writeHead(401).end();
      response.setHeader("Set-Cookie", `refresh=${current}; HttpOnly; Path=/v1/auth`);
      response.setHeader("Content-Type", "application/json");
      return response.writeHead(200).end(JSON.stringify(signedIn(`access-${current}`)));
    }, this.answerAfterMs);
    this.onRenewal();
  }
}

const test = base.extend<object, { api: RenewingApi }>({
  api: [
    async ({}, use) => {
      const api = new RenewingApi();
      await new Promise<void>((resolve) => api.server.listen(0, "127.0.0.1", resolve));
      await use(api);
      api.server.closeAllConnections();
      api.server.close();
    },
    { scope: "worker" },
  ],
  // The pages call the API where they were built for; this browser finds the one above there.
  launchOptions: [
    async ({ api }, use) => {
      const { port } = api.server.address() as AddressInfo;
      await use({ args: [`--host-resolver-rules=MAP localhost:5080 127.0.0.1:${port}`] });
    },
    { scope: "worker" },
  ],
});

test.beforeEach(async ({ context }) => {
  await context.addCookies([
    { name: "refresh", value: "1", domain: "localhost", path: "/v1/auth", httpOnly: true },
  ]);
  await context.addInitScript(() => {
    if (sessionStorage.getItem("began") === null) localStorage.setItem("itsnearby.signedIn", "1");
    sessionStorage.setItem("began", "1");
  });
});

for (const answerAfterMs of [0, 300, 1_500])
  test(`left before an answer that takes ${answerAfterMs} ms, the person stays signed in`, async ({
    page,
    api,
  }) => {
    api.start(answerAfterMs);
    const renewal = api.nextRenewal();
    await page.goto("/en", { waitUntil: "commit" });
    await renewal;

    await page.goto("/en/legal/terms");

    await expect(page.getByRole("button", { name: "Account" })).toBeVisible();
    expect(api.renewals).toBe(2);
    await page.reload();
    await expect(page.getByRole("button", { name: "Account" })).toBeVisible();
  });
