import { apiBaseUrl } from "@/lib/api";
import type { Locale } from "@/lib/i18n";
import { isWords } from "@/lib/public-offers";
import { isObject } from "@/lib/shape";
import { isSlug } from "@/lib/slug";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

/** A public business, enough to link to it. */
export type BusinessLink = { id: string; slug: string | null; name: string };

const TIMEOUT_MS = 5_000;

/** API-21.1 read in the browser as a guest; null unless the branch is public and readable. */
export async function readBusinessLink(
  branchId: string,
  locale: Locale,
  signal: AbortSignal,
): Promise<BusinessLink | null> {
  try {
    const response = await fetch(
      `${apiBaseUrl()}/v1/branches/${encodeURIComponent(branchId)}?lang=${locale}`,
      { signal: firstSignal([signal, timeoutSignal(TIMEOUT_MS)]) },
    );
    if (!response.ok) return null;
    const branch: unknown = await response.json();
    if (!isObject(branch) || !isWords(branch.name)) return null;
    return {
      id: branchId,
      slug: isSlug(branch.slug) ? branch.slug : null,
      name: nameOf(branch, branch.name, locale),
    };
  } catch {
    return null;
  }
}

/**
 * The business and the branch, as the API's cards name them: "Lakshmi Stores – Jayanagar", or the
 * one that already says the other. "Jayanagar" alone would name no business.
 */
function nameOf(branch: Record<string, unknown>, name: string, locale: Locale): string {
  const inLanguage = (english: unknown, kannada: unknown) =>
    locale === "kn" && isWords(kannada) ? kannada : english;
  const own = String(inLanguage(name, branch.nameKn));
  const business = inLanguage(branch.businessName, branch.businessNameKn);
  if (!isWords(business) || own.toLowerCase().includes(business.toLowerCase())) return own;
  return business.toLowerCase().includes(own.toLowerCase()) ? business : `${business} – ${own}`;
}
