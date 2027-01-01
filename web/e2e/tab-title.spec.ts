import { BRANCH_ID, CATALOG_PATH, fan, NO_STORE, openCatalog, signedInAs } from "./catalog-kit";
import { expect, test, type Page } from "./watched";
import { BRAND_NAME } from "../src/lib/brand";

// BUG-073 (WCAG 2.4.2): on a slow line the last part of Next's answer to a move, which holds the
// layout's own title, comes after the page has named the tab.

type HeldBack = { releaseTitle: () => void; isTitleHeld?: boolean };

/** From now on the part of Next's answers with the title waits for `releaseTitle()`. */
async function holdTheTitleBack(page: Page) {
  await page.evaluate((title) => {
    const released = new Promise<void>((resolve) => {
      (window as unknown as HeldBack).releaseTitle = resolve;
    });
    const fetchNow = window.fetch;
    window.fetch = async (input, init) => {
      const answer = await fetchNow(input, init);
      const headers = new Headers(init?.headers);
      if (!headers.has("rsc") || headers.has("next-router-prefetch")) return answer;
      const rows = (await answer.text()).split(/(?<=\n)/);
      const first = rows.findIndex((row) => row.includes(title));
      // Only ever raised: a later answer without the title takes nothing back.
      if (first > 0) (window as unknown as HeldBack).isTitleHeld = true;
      const body = new ReadableStream<Uint8Array>({
        async start(controller) {
          const send = (part: string[]) =>
            controller.enqueue(new TextEncoder().encode(part.join("")));
          send(rows.slice(0, first));
          await released;
          send(rows.slice(first));
          controller.close();
        },
      });
      const late = new Response(body, { status: answer.status, headers: answer.headers });
      // Next reads where the answer came from.
      return Object.defineProperty(late, "url", { value: answer.url });
    };
  }, `${BRAND_NAME} for businesses`);
}

test("BUG-073: a page of the console keeps its own title when Next's comes in late", async ({
  context,
}) => {
  const offer = fan();
  const answer = (body: unknown) => () => ({ status: 200, headers: NO_STORE, body });
  (await signedInAs(context, ["OWNER"]))
    .on(
      `GET /v1/provider/branches/${BRANCH_ID}/offers`,
      answer({ items: [offer], nextCursor: null }),
    )
    .on(`GET /v1/provider/offers/${offer.id}`, answer(offer));
  const [page] = await openCatalog(context, CATALOG_PATH);
  await holdTheTitleBack(page);

  await page.getByRole("link", { name: "Ceiling fan" }).click();
  await expect(page.getByRole("heading", { level: 1 })).toHaveText("Edit Ceiling fan");
  expect(
    await page.evaluate(() => (window as unknown as HeldBack).isTitleHeld),
    "a part of Next's answer with the layout's title is held back",
  ).toBe(true);
  const ownTitle = new RegExp(`^Edit a product or service – .*Jayanagar.* – ${BRAND_NAME}$`);
  await expect(page).toHaveTitle(ownTitle);
  // The layout's description comes with its title: gone with the last page, and not here yet.
  const description = page.locator('head > meta[name="description"]');
  await expect(description).toHaveCount(0);

  await page.evaluate(() => (window as unknown as HeldBack).releaseTitle());
  await expect(description).toHaveCount(1);
  await expect(page).toHaveTitle(ownTitle);
});
