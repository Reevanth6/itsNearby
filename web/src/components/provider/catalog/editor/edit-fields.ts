import type { OfferCategory } from "@/lib/offer-category";
import type { ConfirmPart } from "../catalog-writes";
import { SERVICE, kindOf, type OfferDraft } from "./offer-draft";
import type { EditGroup } from "./offer-edit";

// Editing an offer's fields and stamps (ST-053 slices e3a and e3b; design §43.11 items 9 and 10;
// D-E3-4, D-E3-11): the group an API field belongs to, the field the page draws it at, and what a
// save of some groups confirms as correct today.

/** The group a field's problem belongs to; null for the fields edit never sends (the kind). */
export function groupOfField(field: string): EditGroup | null {
  if (field.startsWith("price") || field === "mrpAmount") return "price";
  if (field === "stockStatus" || field === "stockQuantity") return "stock";
  if (field === "newItem.name" || field === "newItem.nameKn") return "names";
  if (field === "newItem.brand" || field === "newItem.model") return "identity";
  if (field === "newItem.attributes" || field.startsWith("newItem.attributes.")) return "identity";
  if (field === "description" || field === "descriptionKn") return "description";
  if (field === "attributes" || field.startsWith("attributes.")) return "details";
  if (field.startsWith("batches")) return "batches";
  if (field === "sku" || field === "validUntil") return field;
  return null;
}

/**
 * D-E3-4: the API names the names `titleOverride*`; the form draws them as create's. E3-UX6 d:
 * a 409 on `catalogItemId` comes from the identity sent, so it is drawn at the brand, its first
 * input.
 */
export function editFieldOf(field: string): string {
  if (field === "catalogItemId") return "newItem.brand";
  if (field === "titleOverride") return "newItem.name";
  return field === "titleOverrideKn" ? "newItem.nameKn" : field;
}

/** The groups whose change restates a service's details (AC-e9b, D-E3-11). */
export const DETAILS_GROUPS: readonly EditGroup[] = [
  "description",
  "identity",
  "details",
  "batches",
];

/** E-UX7, AC-e9: what a save of these groups confirms as correct today. */
export function confirmedPartsOf(
  groups: readonly EditGroup[],
  category: OfferCategory,
  draft: OfferDraft,
): ConfirmPart[] {
  const parts: ConfirmPart[] = [];
  if (groups.includes("price")) parts.push("price");
  if (groups.includes("stock")) parts.push("stock");
  // D-E3-11: identity always sends `newItem.attributes`, which states a service's details.
  const restatesDetails = groups.some((group) => DETAILS_GROUPS.includes(group));
  if (restatesDetails && kindOf(category, draft) === SERVICE) parts.push("details");
  return parts;
}
