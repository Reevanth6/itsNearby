import { DRAFT, PAUSED, PUBLISHED, SUSPENDED, type ProviderOffer } from "@/lib/offers-api";
import type { ProviderBusiness } from "@/lib/provider-api";
import { isSuspended } from "../suspension";

// What a catalog card offers (ST-053 slice e1; design §38.10, D-E6, D-E8; security S-77). The
// buttons are display only: the API decides every write, and its refusals are still mapped.

const OWNER = "OWNER";
const BRANCH_MANAGER = "BRANCH_MANAGER";
const CATALOG_EDITOR = "CATALOG_EDITOR";
/** API-40.4's role for the creator of a draft nobody owns (BusinessDraftService). */
const DRAFT_CREATOR = "DRAFT_CREATOR";
/**
 * ProviderScope's grants: an owner and a draft's creator hold every permission, a branch
 * manager and a catalog editor `catalog.offer.edit` and `catalog.stock.confirm` on their
 * branch. API-40.4's `permissions` lists only `business.profile.edit`, so the page reads the
 * roles. A role this page doesn't know (ST-102's) shows the catalog read only; the API
 * decides either way.
 */
const CATALOG_ROLES = [OWNER, BRANCH_MANAGER, CATALOG_EDITOR, DRAFT_CREATOR];
/** The roles that open a branch's own page (API-40.7); never a catalog editor's. */
const BRANCH_ROLES = [OWNER, BRANCH_MANAGER, DRAFT_CREATOR];
const VERIFIED = "VERIFIED";
const MANAGED = "MANAGED";
const FRESH = "FRESH";

/**
 * What the person may do in this business, from API-40.4 (never 40.7 or the schedule, S-77),
 * as the API decides it (design §41.10; BUG-020, BUG-021).
 */
export type CatalogRights = {
  /** Pause and delete: any catalog role, on any business. */
  canEdit: boolean;
  /**
   * Create, edit and confirm: `OfferAccess.CheckAsync` lets a role holder do them on a verified,
   * managed business only, and a draft's creator on its own (never verified) business too.
   */
  canWrite: boolean;
  /** `PublishChecks`: every catalog role publishes but a draft's creator (ST-060 S-2). */
  canPublish: boolean;
  isManaged: boolean;
  /** J04: staff suspended the business or this branch, so nobody changes its offers. */
  isSuspended: boolean;
};

const holdsAny = (business: ProviderBusiness, roles: readonly string[]) =>
  business.roles.some((role) => roles.includes(role));

export function catalogRightsOf(business: ProviderBusiness, branchStatus: string): CatalogRights {
  const isPaused = isSuspended(business, branchStatus);
  const canEdit = holdsAny(business, CATALOG_ROLES) && !isPaused;
  const isDraftCreator = business.roles.includes(DRAFT_CREATOR);
  const isManaged =
    business.verificationStatus === VERIFIED && business.managementStatus === MANAGED;
  return {
    canEdit,
    canWrite: canEdit && (isManaged || isDraftCreator),
    canPublish: canEdit && !isDraftCreator,
    isManaged,
    isSuspended: isPaused,
  };
}

/**
 * Why the business's offers are limited: a draft's creator writes drafts only; a role holder can
 * only pause and delete while the business is not verified yet, or not managed now (UX review 11).
 */
export function unmanagedNoticeOf(
  business: ProviderBusiness,
): "wp.catalog.unmanaged" | "wp.catalog.notManaged" | "wp.catalog.draftsOnly" | null {
  // One place decides it, as `publishOf` does for the cards: a draft's creator is told whatever
  // the business's status (architect hook review of BUG-020/021, MINOR 2).
  if (business.roles.includes(DRAFT_CREATOR)) return "wp.catalog.draftsOnly";
  if (business.verificationStatus !== VERIFIED) return "wp.catalog.unmanaged";
  return business.managementStatus === MANAGED ? null : "wp.catalog.notManaged";
}

/** S-77: whether the person may open a branch's own page; a catalog editor has only the catalog. */
export function canOpenBranch(business: ProviderBusiness): boolean {
  return holdsAny(business, BRANCH_ROLES);
}

/** D-E8: whether the offer's category still takes offers; unknown until it is read. */
export type CategoryUse = "open" | "closed" | "unknown";

/** Each action a card shows; `publish` is "after-verification" when the person can't publish. */
export type CardActions = {
  confirmPrice: boolean;
  confirmDetails: boolean;
  saveStock: boolean;
  /** Say whether a rental can be had (ST-111). */
  setAvailability: boolean;
  publish: "yes" | "after-verification" | "no";
  pause: boolean;
  remove: boolean;
};

const NONE: CardActions = {
  confirmPrice: false,
  confirmDetails: false,
  saveStock: false,
  setAvailability: false,
  publish: "no",
  pause: false,
  remove: false,
};

export function cardActionsOf(
  offer: ProviderOffer,
  rights: CatalogRights,
  category: CategoryUse,
): CardActions {
  // SUSPENDED: read only, delete refused too (D-E6).
  if (offer.status === SUSPENDED) return NONE;
  const { canEdit, canWrite } = rights;
  return {
    confirmPrice: canWrite && offer.price.freshness !== FRESH,
    confirmDetails:
      canWrite && offer.serviceDetails !== null && offer.serviceDetails.freshness !== FRESH,
    saveStock: canWrite && offer.stock !== null,
    setAvailability: canWrite && offer.availability !== null,
    publish: publishOf(offer, rights, category),
    pause: canEdit && offer.status === PUBLISHED,
    remove: canEdit,
  };
}

/**
 * A draft or paused offer, in a category that takes offers; an ended one renews first. A draft's
 * creator is told why it can't publish (E-UX8), whatever the business's status.
 */
function publishOf(
  offer: ProviderOffer,
  rights: CatalogRights,
  category: CategoryUse,
): CardActions["publish"] {
  const isPublishable = offer.status === DRAFT || offer.status === PAUSED;
  if (!isPublishable || !rights.canEdit || category === "closed") return "no";
  if (!rights.canPublish) return "after-verification";
  return rights.isManaged ? "yes" : "no";
}
