import { expect, test as base, type BrowserContext } from "@playwright/test";

export { expect };
export type {
  APIRequestContext,
  APIResponse,
  BrowserContext,
  Locator,
  Page,
  Request,
  Route,
} from "@playwright/test";

const REFUSAL = /Content Security Policy|Refused to/i;

/** What the browser refused on any page of the context, from now on. */
export function refusalsIn(context: BrowserContext): string[] {
  const refusals: string[] = [];
  context.on("console", (message) => {
    if (REFUSAL.test(message.text())) refusals.push(`${message.page()?.url()}: ${message.text()}`);
  });
  return refusals;
}

/**
 * The `test` of every spec (ST-092 design §5): it fails when the browser refused anything on any
 * page it opened, such as a script without the response's nonce. The lint refuses Playwright's own.
 * A test that expects a refusal says so: `test.use({ mayBeRefused: true })`. A context that a test
 * makes itself, with `browser.newContext()`, isn't watched.
 */
export const test = base.extend<{ mayBeRefused: boolean; watch: void }>({
  mayBeRefused: [false, { option: true }],
  watch: [
    async ({ context, mayBeRefused }, use) => {
      const refusals = refusalsIn(context);
      await use();
      if (!mayBeRefused) expect(refusals, "refused by the page's policy").toEqual([]);
    },
    { auto: true },
  ],
});
