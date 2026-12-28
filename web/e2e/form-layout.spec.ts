import { BRANCH_ID, BUSINESS_ID, pastTheWidth, signedInAs } from "./catalog-kit";
import { signedIn } from "./scripted-api";
import { expect, test, type BrowserContext, type Page } from "./watched";
import { aGrievance } from "../src/components/admin/grievances/fixtures";
import { aRename } from "../src/components/admin/renames/fixtures";

// BUG-049: a form's field is its name, its box and its hint, one under the other; the boxes of a
// form line up and stay on the screen (02 §1, NFR-11). On the built site, at both widths, and at
// 320 px, which is a wide window at 400 % too (WCAG 1.4.10).

const BRANCH = `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}`;
const STAFF_ID = signedIn("access-1").user.id;

/** An owner with a branch still to be finished, who is staff too, with a ticket of their own. */
async function signedInBrowser(context: BrowserContext) {
  const api = await signedInAs(context, ["OWNER"]);
  api
    .on(`GET /v1/provider/branches/${BRANCH_ID}`, () => ({ status: 200, body: aShop }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/schedule`, () => ({ status: 200, body: noHours }))
    .on("GET /v1/admin/grievances/grievance-1", () => ({
      status: 200,
      body: aGrievance({}, { status: "RECEIVED", assignedTo: STAFF_ID }),
    }))
    .on(`GET /v1/admin/business-renames/${BUSINESS_ID}`, () => ({
      status: 200,
      body: aRename({ businessId: BUSINESS_ID }),
    }))
    .on("GET /v1/localities", () => ({
      status: 200,
      body: { items: ["J P Nagar", "J C Road", "J J R Nagar"].map(anArea) },
    }));
}

const anArea = (name: string) => ({
  id: name,
  name,
  area: "Bengaluru",
  centroid: { lat: 12.93, lon: 77.58 },
});

/** The areas found stand under the box, one button each. */
async function searchAnArea(page: Page) {
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("j nagar");
  await expect(page.getByRole("button", { name: "J P Nagar" })).toBeVisible();
}

const aShop = {
  id: BRANCH_ID,
  businessId: BUSINESS_ID,
  name: "Jayanagar",
  nameKn: null,
  locationType: "STOREFRONT",
  status: "DRAFT",
  publicLocation: null,
  localityId: null,
  locality: null,
  pincode: null,
  locationSource: null,
  locationAccuracyM: null,
  isLocationApproximate: false,
  locationReview: null,
  privateAddress: null,
  serviceAreas: [],
  contacts: [],
  version: 1,
};

const noHours = {
  branchId: BRANCH_ID,
  name: "Jayanagar",
  nameKn: null,
  version: 1,
  regularHours: [],
  specialHours: [],
  liveStatus: null,
  liveStatusTag: "tag-1",
  isOpenNow: false,
  untilClosingEndsAt: null,
};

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
    name: "the business profile",
    path: `/provider/b/${BUSINESS_ID}/profile`,
    boxes: 5,
    open: (page) => page.getByRole("radio", { name: "Temporarily closed" }).check(),
  },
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

/** What is wrong with where the page's boxes stand; nothing when every one is in its place. */
function misplaced(page: Page, within: string): Promise<{ boxes: number; faults: string[] }> {
  return page.evaluate((scope) => {
    type Box = HTMLInputElement | HTMLSelectElement | HTMLTextAreaElement;
    const typed = "input:not([type=checkbox], [type=radio], [type=file]), select, textarea";
    const choice = "label:has([type=checkbox], [type=radio])";
    const faults: string[] = [];
    let count = 0;
    for (const form of document.querySelectorAll(scope)) {
      const boxes = [...form.querySelectorAll<Box>(typed)];
      count += boxes.length;
      let rowAbove = -Infinity;
      const edges = new Map<Element, Set<string>>();
      for (const box of boxes) {
        const label = box.labels?.[0];
        if (label === undefined) {
          faults.push(`a box has no name: ${box.outerHTML.slice(0, 80)}`);
          continue;
        }
        // The name alone: a label that holds its box is as tall as both.
        const range = document.createRange();
        range.selectNodeContents(label);
        if (label.contains(box)) range.setEndBefore(box);
        const name = range.getBoundingClientRect();
        const at = box.getBoundingClientRect();
        const called = label.textContent!.trim().slice(0, 40);
        if (name.bottom > at.top) faults.push(`"${called}" is beside its box`);
        if (name.top - rowAbove < 8) faults.push(`"${called}" touches the box above`);
        const notes = (box.getAttribute("aria-describedby") ?? "").split(" ").filter(Boolean);
        const lines = notes.map((id) => document.getElementById(id));
        if (lines.includes(null)) faults.push(`"${called}" is described by what isn't there`);
        const lowest = lines.flatMap((line) => (line ? [line.getBoundingClientRect()] : []));
        // The first box of a group can be described by a line over the group.
        if (lowest.some((note) => note.top < at.bottom && note.bottom > name.top))
          faults.push(`the hint of "${called}" isn't under its box`);
        rowAbove = Math.max(at.bottom, ...lowest.map((note) => note.bottom));
        // Boxes of one group stand under each other: from one edge to the other.
        const group = box.closest("fieldset, form")!;
        const reach = `${Math.round(at.left)} to ${Math.round(at.right)}`;
        edges.set(group, (edges.get(group) ?? new Set()).add(reach));
      }
      for (const reaches of edges.values())
        if (reaches.size > 1) faults.push(`boxes reach from ${[...reaches].join(", from ")}`);
      // A button keeps its distance from every button, box, group and card over or under it.
      for (const button of form.querySelectorAll("button")) {
        const at = button.getBoundingClientRect();
        for (const other of form.querySelectorAll(
          `${choice}, button, fieldset, section, form, ${typed}`,
        )) {
          const next = other.getBoundingClientRect();
          if (other.contains(button) || next.left >= at.right || next.right <= at.left) continue;
          const room = Math.max(next.top - at.bottom, at.top - next.bottom);
          if (room < 8) faults.push(`"${button.textContent}" has ${Math.round(room)} px beside it`);
        }
      }
    }
    return { boxes: count, faults };
  }, within);
}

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

    await page.setViewportSize({ width: 320, height: 800 });
    expect((await misplaced(page, within)).faults).toEqual([]);
    expect(await pastTheWidth(page)).toEqual([]);
  });
