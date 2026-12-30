import type { Category } from "@/lib/api";
import { WHO_CAN_JOIN, closedKindOf, type ClosedKind } from "@/lib/closed-kinds";
import { tp } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";

/**
 * What a search found that can't join yet (ST-064, BUG-081): why, and who close to it can, once for
 * the categories that wait for the same check.
 */
export function ClosedCategories({ locale, found }: { locale: Locale; found: Category[] }) {
  const byKind = new Map<ClosedKind | null, string[]>();
  for (const { slug, name } of found) {
    const kind = closedKindOf(slug);
    byKind.set(kind, [...(byKind.get(kind) ?? []), name]);
  }
  return (
    <>
      <ul className="closed-categories">
        {[...byKind].map(([kind, names]) => (
          <li key={kind ?? "other"}>
            <strong>{names.join(" · ")}</strong>: {tp(locale, "wp.category.closed")}
            {kind !== null && (
              <>
                {" "}
                {tp(locale, `wp.closed.${kind}.why`)} {tp(locale, `wp.closed.${kind}.instead`)}
              </>
            )}
          </li>
        ))}
      </ul>
      <p>{tp(locale, "wp.category.closedNote")}</p>
      <WhoCanJoin locale={locale} />
    </>
  );
}

/** In a new tab, as the form isn't kept. */
export function WhoCanJoin({ locale }: { locale: Locale }) {
  return (
    <p>
      <a
        href={`/${locale}/for-business#${WHO_CAN_JOIN}`}
        target="_blank"
        rel="noopener noreferrer"
        className="see-who-can-join"
      >
        {tp(locale, "wp.closed.seeWho")}
      </a>
    </p>
  );
}
