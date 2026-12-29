import type { Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";

// A public profile's names and closed state (ST-042 design §3), with no server read, so the
// customer pages and the provider's preview (ST-053 slice c2) share them.

/** The branch's and the business's names in the page language (UX-I18N-03): Kannada when given. */
export function namesOf(
  branch: Pick<PublicBranch, "name" | "nameKn" | "businessName" | "businessNameKn">,
  locale: Locale,
): { name: string; businessName: string } {
  return locale === "kn"
    ? {
        name: branch.nameKn ?? branch.name,
        businessName: branch.businessNameKn ?? branch.businessName,
      }
    : { name: branch.name, businessName: branch.businessName };
}

/** As the API joins the two on a search card (`BranchNames.CardJoiner`). */
const JOINER = " – ";
const WORD = /[\p{L}\p{M}\p{N}]+/gu;

/**
 * Whose page it is (DEC-084): the business first, then its branch, which an owner often names only
 * by its area ("Jayanagar"). When one name holds the other as whole words, that one says both, by
 * the same rule as the API's `BranchNames`, so a page and its search card agree.
 */
export function shopTitleOf(
  branch: Parameters<typeof namesOf>[0],
  locale: Locale,
): { title: string; branchLine: string | null; full: string } {
  const { name, businessName } = namesOf(branch, locale);
  // Judged in one script: when a part has no Kannada name, the English names decide.
  const isJudgedInKannada =
    locale === "kn" && branch.nameKn !== null && branch.businessNameKn !== null;
  const judged = isJudgedInKannada ? { name, businessName } : namesOf(branch, "en");
  const nameWords = wordsOf(judged.name);
  const businessWords = wordsOf(judged.businessName);
  const alone = (title: string) => ({ title, branchLine: null, full: title });
  const isInBusiness = holdsRun(businessWords, nameWords);
  const isInName = holdsRun(nameWords, businessWords);
  // The same name twice: the one that has it in Kannada, where the card would say the English one.
  const isOnlyNameKannada = locale === "kn" && branch.businessNameKn === null;
  if (isInBusiness && !(isInName && isOnlyNameKannada)) return alone(businessName);
  if (isInName) return alone(name);
  return { title: businessName, branchLine: name, full: businessName + JOINER + name };
}

/** Compared after NFKC, without case or joiners (ZWJ, ZWNJ), as search compares them. */
function wordsOf(name: string): string[] {
  return (
    name
      .normalize("NFKC")
      .replace(/\p{Cf}/gu, "")
      .toLowerCase()
      .match(WORD) ?? []
  );
}

function holdsRun(words: string[], run: string[]): boolean {
  if (run.length === 0) return true;
  return words.some((_, start) => run.every((word, at) => words[start + at] === word));
}

/** A category's name in the page language. */
export function categoryName(category: PublicBranch["categories"][number], locale: Locale): string {
  return locale === "kn" ? (category.nameKn ?? category.name) : category.name;
}

/** 01 §4.6: a temporarily or permanently closed business is closed whatever its hours. */
export function isBusinessClosed(branch: Pick<PublicBranch, "operationalStatus">): boolean {
  return (
    branch.operationalStatus === "TEMPORARILY_CLOSED" ||
    branch.operationalStatus === "PERMANENTLY_CLOSED"
  );
}
