import { SERVICE_AREA_ONLY } from "@/lib/branches-api";
import { isProviderCopyKey, tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";
import { isRentalCategory } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";

// Whose words the owner's pages speak (BUG-054, DEC-112): a plumber's list is "Services", a PG's
// "Rooms". A page about a business goes by everything the business does, as its QR standee does
// (DEC-083 item 7); a form, or a row of a list, goes by its category.

/** "general" is a business of any other kind, or of more than one: "Products and services". */
export type BusinessKind = "general" | "service" | "rental" | "stay";

type Category = { kind: string | null; attributes: readonly { key: string }[] };

/** What something in this category is; `kind` is its own where the category takes both kinds. */
export function categoryKindOf(category: Category): BusinessKind {
  if (isStayCategory(category)) return "stay";
  if (isRentalCategory(category)) return "rental";
  return category.kind === "SERVICE" ? "service" : "general";
}

/** What a business is by its categories' kinds. Rooms and bikes together are things for rent. */
export function businessKindOf(kinds: readonly BusinessKind[]): BusinessKind {
  const [first] = kinds;
  if (first === undefined) return "general";
  if (kinds.every((kind) => kind === first)) return first;
  return kinds.every((kind) => kind === "stay" || kind === "rental") ? "rental" : "general";
}

/** Whose words: a business's, or a branch's whose address customers never see. */
export type Speaker = BusinessKind | "areaOnly";

/** Whose words speak of coming to a branch, or of its walls: an area-only one has neither. */
export const addressSpeakerOf = (branch: { locationType: string }): Speaker =>
  branch.locationType === SERVICE_AREA_ONLY ? "areaOnly" : "general";

/** The provider copy `key` in this speaker's own words, else the words true of any business. */
export function tpAs(
  locale: Locale,
  speaker: Speaker,
  key: ProviderCopyKey,
  values?: Record<string, string | number>,
): string {
  const own = `${key}.${speaker}`;
  return tp(locale, isProviderCopyKey(own) ? own : key, values);
}
