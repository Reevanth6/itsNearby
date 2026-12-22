import { getCategories } from "@/lib/api";
import { readCategoryFacts } from "@/lib/catalog-categories";
import type { Locale } from "@/lib/i18n";

// The business's own categories, first in the leaf picker (ST-053 slice e2; design §41.10 "The
// picker", D-E2-2, E2-UX1): each read once by id for its name, and once by `?parentId=` to know
// whether it is a leaf (no children) or opens more specific ones. A hidden one is left out.

/** A row of the picker: a leaf is chosen, a category with children is opened. */
export type PickerRow = { id: string; name: string; hasChildren: boolean; cluster: string | null };

export type OwnCategories = { status: "found"; rows: PickerRow[] } | { status: "unavailable" };

export async function readOwnCategories(
  ids: readonly string[],
  locale: Locale,
): Promise<OwnCategories> {
  const rows = await Promise.all([...new Set(ids)].map((id) => readOwnCategory(id, locale)));
  if (rows.includes("unavailable")) return { status: "unavailable" };
  return { status: "found", rows: rows.filter((row): row is PickerRow => row !== "gone") };
}

async function readOwnCategory(
  id: string,
  locale: Locale,
): Promise<PickerRow | "gone" | "unavailable"> {
  const [facts, children] = await Promise.all([
    readCategoryFacts(id, locale),
    getCategories(locale, { parentId: id }),
  ]);
  if (facts.status === "gone") return "gone";
  if (facts.status !== "found" || children.status !== "found") return "unavailable";
  return { id, name: facts.name, hasChildren: children.value.length > 0, cluster: null };
}

const isText = (value: unknown): value is string => typeof value === "string" && value !== "";
const isRecord = (value: unknown): value is Record<string, unknown> =>
  typeof value === "object" && value !== null;

/**
 * API-20.6's rows as the picker draws them, each checked (S-95, S-99): `lib/api.ts` casts the
 * answer, so a row whose id, name, children flag or cluster is of another shape is left out
 * rather than drawn or chosen.
 */
export function pickerRowsOf(items: readonly unknown[]): PickerRow[] {
  return items.flatMap((item) => {
    if (!isRecord(item) || !isText(item.id) || !isText(item.name)) return [];
    if (typeof item.hasChildren !== "boolean") return [];
    if (item.cluster !== null && !isText(item.cluster)) return [];
    return [{ id: item.id, name: item.name, hasChildren: item.hasChildren, cluster: item.cluster }];
  });
}

/** DEC-010's cluster names by code, each checked the same way; another shape is left out. */
export function clusterNamesOf(items: readonly unknown[]): ReadonlyMap<string, string> {
  return new Map(
    items.flatMap((item) =>
      isRecord(item) && isText(item.code) && isText(item.name) ? [[item.code, item.name]] : [],
    ),
  );
}
