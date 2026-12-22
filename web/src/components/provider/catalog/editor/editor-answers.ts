import type { OfferRefusal } from "@/lib/offers-api";
import type { Problem } from "./offer-checks";
import { FALLBACK_REFUSAL, refusalOf, type Refusal } from "./offer-errors";

// What a refused create shows (ST-053 slice e2; design §41.10 "Saving", D-E2-4, E2-UX3,
// E2-UX13): the fields the API named, a refusal of the whole save, a blocked publish's checks, or
// one of two states of their own: signed out, and "this most likely landed the first time".

/** The summary: field problems by API field, refusals of the whole save, and a blocked publish. */
export type Summary = {
  problems: readonly Problem[];
  refusals: readonly Refusal[];
  isPublishBlocked: boolean;
};

export const NO_SUMMARY: Summary = { problems: [], refusals: [], isPublishBlocked: false };

export type RefusalView =
  | { kind: "summary"; summary: Summary; isCategoryOutdated: boolean }
  | { kind: "signed-out" }
  /** A Try again answered 409 on the item: the first attempt most likely saved it (D-E2-5). */
  | { kind: "landed" };

const CATEGORY_CODES = new Set([
  "category_directory_only",
  "category_restricted",
  "category_not_available",
]);
/** A blocked publish's checks, each pointing at the field that fixes it. */
export const CHECK_FIELDS: ReadonlyMap<string, string> = new Map([
  ["stock_missing", "stockStatus"],
]);

export function refusalViewOf(refusal: OfferRefusal, isRetry: boolean): RefusalView {
  switch (refusal.status) {
    case "signed-out":
      return { kind: "signed-out" };
    case "invalid":
      if (isRetry && refusal.fields.some(isItemConflict)) return { kind: "landed" };
      return refusal.fields.length > 0
        ? view({ ...NO_SUMMARY, problems: refusal.fields })
        : view({ ...NO_SUMMARY, refusals: [FALLBACK_REFUSAL] });
    case "blocked":
      return view({
        problems: refusal.fields.map(({ field, code }) => ({
          field: CHECK_FIELDS.get(code) ?? field,
          code,
        })),
        refusals: [],
        isPublishBlocked: true,
      });
    case "too-large":
      return view({ ...NO_SUMMARY, refusals: [refusalOf("too_large")] });
    case "refused":
      return {
        kind: "summary",
        summary: { ...NO_SUMMARY, refusals: [refusalOf(refusal.code)] },
        // `category_*` at save: the category changed since it was read, so it is read again.
        isCategoryOutdated: CATEGORY_CODES.has(refusal.code),
      };
    default:
      // A 404 (the branch gone or out of reach) and anything else: one plain sentence.
      return view({ ...NO_SUMMARY, refusals: [FALLBACK_REFUSAL] });
  }
}

const isItemConflict = ({ field, code }: Problem) =>
  field === "catalogItemId" && code === "conflict";

const view = (summary: Summary): RefusalView => ({
  kind: "summary",
  summary,
  isCategoryOutdated: false,
});
