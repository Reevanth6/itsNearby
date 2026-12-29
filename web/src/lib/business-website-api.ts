import { sendWithSession } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branch-review-api";
import {
  businessReview,
  isReviewSaved,
  isWaitingItem,
  reviewAnswers,
  type ReviewSaved,
  type WaitingItem,
} from "@/lib/business-review-api";
import { isObject, isText, isTextOrNull } from "@/lib/shape";

// The staff review of verified businesses' websites (ST-121 design §5, §8; DEC-107).

/** A link, and the host a browser opens in its ASCII form: a look-alike letter reads as "xn--…". */
export type WebsiteLink = { url: string; host: string | null };

/** One waiting link; `current` is the one customers get now, null for none. */
export type WebsiteItem = WaitingItem & {
  displayName: string;
  displayNameKn: string | null;
  current: WebsiteLink | null;
  pending: WebsiteLink;
  operationalStatus: string;
};

/** The website on the staff's page of a business: what customers get, and the link before it. */
export type StaffWebsite = {
  current: WebsiteLink | null;
  previous: { url: string; endedAt: string } | null;
  isWaiting: boolean;
};

const PATH = "/v1/admin/business-websites";

export const {
  list: listWebsites,
  find: findWebsite,
  decide: decideWebsite,
} = businessReview<WebsiteItem>({
  path: PATH,
  name: "Business website",
  isItem: isWebsiteItem,
  // The link as well as its time: only what staff opened may be shown to customers.
  fenceOf: (item) => ({ website: item.pending.url }),
});

const removals = reviewAnswers("Website removal");

/**
 * Customers stop getting an approved link; the shop stays (design §5). `website` is the link staff
 * read: another one meanwhile is a 409. The same key on a retry replays the stored answer (API-03).
 */
export function stopShowingWebsite(
  businessId: string,
  removal: { website: string; reasonCode: string; note: string },
  idempotencyKey: string,
): Promise<BranchOutcome<ReviewSaved>> {
  return removals.attempt(async () => {
    const response = await sendWithSession(
      `${PATH}/${encodeURIComponent(businessId)}/removal`,
      "POST",
      { ...removal, note: removal.note.trim() },
      { "Idempotency-Key": idempotencyKey },
    );
    return removals.shaped(await response.json(), isReviewSaved);
  });
}

export function isStaffWebsite(value: unknown): value is StaffWebsite {
  return (
    isObject(value) &&
    (value.current === null || isLink(value.current)) &&
    (value.previous === null ||
      (isObject(value.previous) && isText(value.previous.url) && isText(value.previous.endedAt))) &&
    typeof value.isWaiting === "boolean"
  );
}

function isLink(value: unknown): value is WebsiteLink {
  return isObject(value) && isText(value.url) && isTextOrNull(value.host);
}

function isWebsiteItem(value: unknown): value is WebsiteItem {
  return (
    isWaitingItem(value) &&
    isText(value.displayName) &&
    isTextOrNull(value.displayNameKn) &&
    (value.current === null || isLink(value.current)) &&
    isLink(value.pending) &&
    isText(value.operationalStatus)
  );
}
