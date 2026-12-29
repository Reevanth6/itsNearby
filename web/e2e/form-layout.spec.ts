import { BUSINESS_ID, pastTheWidth } from "./catalog-kit";
import { BRANCH, CLAIM, misplaced, signedInBrowser } from "./form-kit";
import { expect, test, type Page } from "./watched";

// BUG-049: a form's field is its name, its box and its hint, one under the other; the boxes of a
// form line up and stay on the screen (02 §1, NFR-11). On the built site, at both widths, and at
// 320 px, which is a wide window at 400 % too (WCAG 1.4.10).

/** The areas found stand under the box, one button each. */
async function searchAnArea(page: Page) {
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("j nagar");
  await expect(page.getByRole("button", { name: "J P Nagar" })).toBeVisible();
}

type Form = {
  name: string;
  path: string;
  /** How many boxes it has, so a form that didn't show isn't taken for a tidy one. */
  boxes: number;
  /** The part of the page that is the form; all of it otherwise. */
  within?: string;
  open?: (page: Page) => Promise<void>;
};

const FORMS: Form[] = [
  { name: "a complaint, and a ticket's check", path: "/en/grievance", boxes: 6 },
  { name: "the authenticator's code", path: "/admin/authenticator", boxes: 1 },
  {
    name: "the authenticator's set-up",
    path: "/admin/authenticator",
    boxes: 2,
    open: (page) => page.getByRole("button", { name: "Set up an authenticator app" }).click(),
  },
  // The whole page: "Acknowledge" stands between two cards, in no form.
  {
    name: "a complaint's decision",
    path: "/admin/grievances/grievance-1",
    boxes: 4,
    within: "main",
  },
  {
    name: "a new name's decision",
    path: `/admin/business-renames/${BUSINESS_ID}`,
    boxes: 2,
    // The reasons, the longest options there are, come with the choice.
    open: (page) => page.getByRole("radio", { name: "Approve the new name" }).check(),
  },
  {
    name: "a website's decision",
    path: `/admin/business-websites/${BUSINESS_ID}`,
    boxes: 2,
    open: (page) => page.getByRole("radio", { name: "Show this website to customers" }).check(),
  },
  {
    name: "the business profile",
    path: `/provider/b/${BUSINESS_ID}/profile`,
    boxes: 5,
    open: (page) => page.getByRole("radio", { name: "Temporarily closed" }).check(),
  },
  { name: "what a claimant prepares", path: CLAIM, boxes: 3 },
  {
    name: "a new branch",
    path: `/provider/b/${BUSINESS_ID}/branches/new`,
    boxes: 6,
    open: searchAnArea,
  },
  {
    name: "a branch's page",
    path: BRANCH,
    boxes: 10,
    // A second phone brings "Remove" to each, and which of them is the first.
    open: (page) => page.getByRole("button", { name: "Add another phone" }).click(),
  },
  // The week and what comes under it; every day is closed at first, so the boxes are the holiday's.
  { name: "the opening hours", path: `${BRANCH}/hours`, boxes: 3, within: "main" },
  {
    name: "a holiday",
    path: `${BRANCH}/hours`,
    boxes: 5,
    within: "form[aria-labelledby=special-add]",
    open: (page) => page.getByRole("radio", { name: "Special hours" }).check(),
  },
];

for (const { name, path, boxes, within = "main form", open } of FORMS)
  test(`BUG-049: ${name}: each box is under its name and on the screen`, async ({ context }) => {
    await signedInBrowser(context);
    const page = await context.newPage();
    await page.goto(path);
    await expect(page.locator(within).first()).toBeVisible();
    await open?.(page);

    await expect.poll(async () => (await misplaced(page, within)).boxes).toBe(boxes);
    expect((await misplaced(page, within)).faults).toEqual([]);
    expect(await pastTheWidth(page)).toEqual([]);

    // Polled: the page may draw itself again for the new width.
    await page.setViewportSize({ width: 320, height: 800 });
    await expect.poll(async () => (await misplaced(page, within)).faults).toEqual([]);
    await expect.poll(() => pastTheWidth(page)).toEqual([]);
  });
