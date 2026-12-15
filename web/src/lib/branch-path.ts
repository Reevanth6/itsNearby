import type { Locale } from "@/lib/i18n";
import { isUuid } from "@/lib/uuid";

// The profile's path segment (ST-042 design §2, UX-WEB-02): "{business slug}-{branch uuid}", or the
// uuid alone. The page redirects (308) to the canonical segment when the one asked for differs.

const UUID_LENGTH = 36;

export type BranchSegment = { id: string; slug: string | null };

/** The canonical segment: the slug and the id, or the id alone when the API gave no slug. */
export function branchSegment(id: string, slug?: string | null): string {
  return slug ? `${slug}-${id}` : id;
}

/** A branch's profile path in a locale. */
export function profilePath(locale: Locale, id: string, slug?: string | null): string {
  return `/${locale}/b/${branchSegment(id, slug)}`;
}

/**
 * The id (lower case, as the API writes it) and the slug part of a segment; null when no uuid ends
 * it.
 */
export function parseBranchSegment(segment: string): BranchSegment | null {
  const id = segment.slice(-UUID_LENGTH);
  if (!isUuid(id)) return null;
  if (segment.length === UUID_LENGTH) return { id: id.toLowerCase(), slug: null };
  const separatorIndex = segment.length - UUID_LENGTH - 1;
  if (separatorIndex < 1 || segment[separatorIndex] !== "-") return null;
  return { id: id.toLowerCase(), slug: segment.slice(0, separatorIndex) };
}
