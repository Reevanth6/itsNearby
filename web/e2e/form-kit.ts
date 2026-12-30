import { BRANCH_ID, BUSINESS_ID, signedInAs } from "./catalog-kit";
import { signedIn } from "./scripted-api";
import type { BrowserContext, Page } from "./watched";
import { aStaffBusiness } from "../src/components/admin/enforcement/fixtures";
import { aGrievance } from "../src/components/admin/grievances/fixtures";
import { aRename } from "../src/components/admin/renames/fixtures";
import { aStaffWebsite, aWebsite } from "../src/components/admin/websites/fixtures";
import { aClaim } from "../src/components/provider/claim-fixtures";
import { aBusiness } from "../src/components/provider/fixtures";

// What the tests of every form share: a person who sees them all, and where the boxes stand
// (BUG-049, BUG-050).

export const BRANCH = `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}`;
export const CLAIM = "/provider/claims/claim-1";
const STAFF_ID = signedIn("access-1").user.id;

/** An owner with a branch still to be finished, who is staff too, with a ticket of their own. */
export async function signedInBrowser(context: BrowserContext) {
  const api = await signedInAs(context, ["OWNER"]);
  api
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}`, () => ({ status: 200, body: aWaitingShop }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}`, () => ({ status: 200, body: aShop }))
    .on(`GET /v1/provider/branches/${BRANCH_ID}/schedule`, () => ({ status: 200, body: noHours }))
    .on("GET /v1/provider/claims/claim-1", () => ({ status: 200, body: aClaimedListing }))
    .on("GET /v1/admin/grievances/grievance-1", () => ({
      status: 200,
      body: aGrievance({}, { status: "RECEIVED", assignedTo: STAFF_ID }),
    }))
    .on(`GET /v1/admin/business-renames/${BUSINESS_ID}`, () => ({
      status: 200,
      body: aRename({ businessId: BUSINESS_ID }),
    }))
    .on(`GET /v1/admin/business-websites/${BUSINESS_ID}`, () => ({
      status: 200,
      body: aWebsite({ businessId: BUSINESS_ID, pending: aLongLink, current: aLongLink }),
    }))
    .on(`GET /v1/admin/businesses/${BUSINESS_ID}`, () => ({
      status: 200,
      body: aStaffBusiness({
        id: BUSINESS_ID,
        website: aStaffWebsite({
          current: aLongLink,
          previous: { url: aLongLink.url, endedAt: "2026-12-28T06:00:00Z" },
        }),
      }),
    }))
    .on("GET /v1/localities", () => ({
      status: 200,
      body: { items: ["J P Nagar", "J C Road", "J J R Nagar"].map(anArea) },
    }));
  return api;
}

/** The longest kind of address, with nowhere to break: it must not widen a small screen. */
const aLongLink = {
  url: `https://meera-tailoring-works-koramangala.example.in/${"shop".repeat(40)}`,
  host: "meera-tailoring-works-koramangala.example.in",
};

/** Its new name and its new website wait for staff, so its form can take both back. */
const aWaitingShop = aBusiness({
  id: BUSINESS_ID,
  displayName: "Lakshmi Stores",
  pendingName: {
    displayName: "Lakshmi Provision Stores",
    displayNameKn: null,
    requestedAt: "2026-12-29T04:30:00Z",
  },
  website: aLongLink.url,
  websiteReview: { approved: "https://lakshmi.example.in" },
});

/** A claim on a listing that exists, being checked: its claimant can get the listing ready. */
export const aClaimedListing = aClaim({
  status: "SUBMITTED",
  listingDraft: { displayName: "Lakshmi Stores", description: "Rice and pulses", website: null },
});

const anArea = (name: string) => ({
  id: name,
  name,
  area: "Bengaluru",
  centroid: { lat: 12.93, lon: 77.58 },
});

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

/** What is wrong with where the page's boxes stand; nothing when every one is in its place. */
export function misplaced(
  page: Page,
  within: string,
): Promise<{ boxes: number; faults: string[] }> {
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
        // What a group says after its last box describes the boxes before it too: not their row.
        const next = boxes[boxes.indexOf(box) + 1]?.getBoundingClientRect();
        const own = lowest.filter((note) => next === undefined || note.top < next.top);
        rowAbove = Math.max(at.bottom, ...own.map((note) => note.bottom));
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
