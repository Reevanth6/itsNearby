import type { CategoryDetail } from "@/lib/api";
import type { ProviderBusiness } from "@/lib/provider-api";
import { isRentalCategory } from "@/lib/rental";
import { isStayCategory } from "@/lib/stay";

// What a branch's QR standee holds and says (ST-098, DEC-083).

export type StandeeLine = "menu" | "rooms" | "rental" | "shop" | "service";

const FOOD_CLUSTER = "FOOD_DINING";
/** Food places that the taxonomy keeps among the everyday shops (migration 0015). */
const FOOD_SHOPS = new Set(["bakery", "sweets-snacks"]);

/** Only a verified business, for a branch that customers can already see (DEC-083 item 3). */
export function canMakeStandee(
  business: Pick<ProviderBusiness, "verificationStatus" | "operationalStatus">,
  branchStatus: string,
): boolean {
  return (
    business.verificationStatus === "VERIFIED" &&
    business.operationalStatus !== "SUSPENDED" &&
    branchStatus === "PUBLISHED"
  );
}

/**
 * The address in the printed code: the branch by its id, so a new name doesn't break it, and no
 * language, so the site picks the reader's (middleware). Never change it: codes are on paper.
 */
export function standeeAddress(site: string, branchId: string): string {
  return `${site}/b/${branchId}`;
}

type Kind = Pick<CategoryDetail, "slug" | "kind" | "cluster" | "ancestors" | "attributes">;

/**
 * "Menu" only when everything the business does is food, "rooms and rent" only when everything is a
 * place to stay (DEC-112), "rental prices" only when everything is a rental (DEC-085), "services"
 * only when everything is a service, else prices and hours, which is true of any shop. A category
 * that customers can't see (null) counts as none of them.
 */
export function standeeLine(categories: readonly (Kind | null)[]): StandeeLine {
  if (categories.length === 0) return "shop";
  if (categories.every((category) => category !== null && isFood(category))) return "menu";
  if (categories.every((category) => category !== null && isStayCategory(category))) return "rooms";
  if (categories.every((category) => category !== null && isRentalCategory(category)))
    return "rental";
  return categories.every((category) => category?.kind === "SERVICE") ? "service" : "shop";
}

function isFood({ slug, cluster, ancestors }: Kind): boolean {
  return (
    cluster === FOOD_CLUSTER ||
    [slug, ...ancestors.map((ancestor) => ancestor.slug)].some((name) => FOOD_SHOPS.has(name))
  );
}

/** The widest a name may be on the standee, and its sizes, in the drawing's millimetres. */
export const NAME_WIDTH_MM = 128;
const ONE_LINE_MM = 11;
const TWO_LINES_MM = 7.8;
/** A name on one line smaller than this reads better on two. */
const SMALLEST_ONE_LINE_MM = 8.6;

/** The name on one line or two, at the largest size that fits. */
export function fitName(name: string): { lines: string[]; sizeMm: number } {
  const words = name.trim().split(/\s+/);
  const whole = [words.join(" ")];
  const wholeMm = Math.min(ONE_LINE_MM, NAME_WIDTH_MM / widest(whole));
  if (wholeMm >= SMALLEST_ONE_LINE_MM || words.length === 1)
    return { lines: whole, sizeMm: wholeMm };
  const lines = words
    .slice(1)
    .map((_, at) => [words.slice(0, at + 1).join(" "), words.slice(at + 1).join(" ")])
    .reduce((best, split) => (widest(split) < widest(best) ? split : best));
  return { lines, sizeMm: Math.min(TWO_LINES_MM, NAME_WIDTH_MM / widest(lines)) };
}

const widest = (lines: string[]) => Math.max(...lines.map(widthInEms));

/**
 * At least as wide as the bold letters are drawn, so a name never runs off the paper; a script the
 * font lacks (Kannada) counts a full em a character.
 */
function widthInEms(text: string): number {
  return [...text].reduce((sum, character) => sum + emsOf(character), 0);
}

function emsOf(character: string): number {
  if (/[MW@%]/.test(character) || character > "\u024f") return 1.08;
  if (/[A-Zmw&]/.test(character)) return 0.92;
  return /[ ilj.,'|!:;]/.test(character) ? 0.42 : 0.66;
}
