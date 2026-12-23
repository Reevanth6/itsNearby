import type { Locale } from "@/lib/i18n";
import type { ProviderOffer } from "@/lib/offers-api";
import { EXPIRED, PUBLISHED } from "@/lib/offers-api";
import type { ConfirmPart } from "../catalog-writes";
import { DETAILS_GROUPS } from "./edit-fields";
import type { Summary } from "./editor-answers";
import type { OfferDraft } from "./offer-draft";
import { isSameGroup, type EditBase, type EditGroup, type Flag } from "./offer-edit";

// The edit page's model and what it shows (ST-053 slice e3a; design §43.11; D-E3, S-105, S-106,
// S-111): the options `useOfferEdit` takes, why an offer is read again, and the one notice.

export type EditOptions = {
  offerId: string;
  branchId: string;
  businessId: string;
  locale: Locale;
  /** `catalogRightsOf(...).canWrite`: without it nothing is sent (S-105). */
  canWrite: boolean;
  /** `catalogRightsOf(...).canPublish`: without it "Save and publish" sends nothing (S-112). */
  canPublish: boolean;
  /** A save the API took: the offer as saved, and what it confirmed. */
  onSaved: (offer: ProviderOffer, isPublished: boolean, confirmed: readonly ConfirmPart[]) => void;
};

export type Model = { base: EditBase; draft: OfferDraft; flags: ReadonlyMap<EditGroup, Flag> };

/** The first read of the offer. */
export type EditRead = "reading" | "not-found" | "signed-out" | "failed" | "found";

/** Why the offer is read again, and what its answer then means. */
export type Cause =
  | { kind: "save"; how: "conflict" | "lost"; isPublish: boolean }
  | { kind: "publish"; how: "conflict" | "lost"; afterPatch: boolean }
  /** A confirm's 412 says what moved; its replay only when something did. */
  | { kind: "confirm"; how: "conflict" | "replay" }
  | { kind: "locked"; reason: "unmanaged" | "not-allowed" | "category" };

/** What the page shows beside the form, one at a time. */
export type Notice =
  | { kind: "none" }
  /** A refused save's problems; after a landed PATCH, headed "saved, not published" (E3-UX11). */
  | { kind: "summary"; summary: Summary; isSavedNotPublished: boolean }
  /** S-106, S-111: what moved elsewhere; after a landed PATCH, also "saved, not published". */
  | { kind: "conflict"; how: "conflict" | "lost"; isSavedNotPublished: boolean }
  /** The re-read had no answer: the form is held, and Try again reads again (E3-UX12). */
  | { kind: "held"; cause: Cause }
  | { kind: "locked"; reason: "suspended" | "unmanaged" | "not-allowed" | "category" }
  | { kind: "signed-out" };

export const NONE: Notice = { kind: "none" };

/** The groups whose change a part's Save confirms (AC-e9b: a service's details are three). */
export const GROUPS_OF_PART: Readonly<Record<ConfirmPart, readonly EditGroup[]>> = {
  price: ["price"],
  stock: ["stock"],
  details: DETAILS_GROUPS,
};

/** What renewing an ended offer still needs (D-E3-10, E3-UX7 c): a date ahead, and the price. */
export type RenewSteps = { hasDate: boolean; hasPrice: boolean };

/**
 * D-E3-10: publishing an EXPIRED offer needs a date not past (or none) and the price confirmed
 * since it ended; the DTO has no `expiredAt`, so the page counts a confirm or a change of the price
 * in this visit. Null for any other status.
 */
export function renewStepsOf(
  model: Model,
  firstDay: string,
  confirmed: readonly ConfirmPart[],
): RenewSteps | null {
  const { base, draft } = model;
  if (base.offer.status !== EXPIRED) return null;
  return {
    hasDate: draft.validUntil === "" || draft.validUntil >= firstDay,
    hasPrice: confirmed.includes("price") || !isSameGroup("price", draft, base.held, base.category),
  };
}

/**
 * "Save and publish" (S-112, D-E3-10): for someone who may publish, an offer not PUBLISHED, and an
 * ended offer only once its renew steps are done. The view draws it by this; `save` refuses by
 * it.
 */
export function canPublishOf(
  model: Model,
  canPublish: boolean,
  firstDay: string,
  confirmed: readonly ConfirmPart[],
): boolean {
  const steps = renewStepsOf(model, firstDay, confirmed);
  const isRenewed = steps === null || (steps.hasDate && steps.hasPrice);
  return canPublish && model.base.offer.status !== PUBLISHED && isRenewed;
}
