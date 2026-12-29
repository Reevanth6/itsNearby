"use client";

import Link from "next/link";
import { usePathname } from "next/navigation";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { isWritingPage } from "@/lib/writing-pages";

/** In English in every language: these pages have no Kannada yet (DEC-047). */
const LINKS: readonly { href: string; label: CopyKey }[] = [
  { href: "/en/legal/terms", label: "legal.terms" },
  { href: "/en/legal/privacy", label: "legal.privacy" },
  { href: "/en/legal/grievance-officer", label: "legal.officer" },
  { href: "/en/grievance", label: "legal.grievance" },
];

const NEW_TAB = { target: "_blank", rel: "noopener noreferrer" };

/**
 * Under every customer page: the Terms, the Privacy Notice, the Grievance Officer and the complaint
 * form (LEG-01, LEG-04; BUG-052). They are on every page and seldom opened, so none is fetched
 * ahead. Where someone is writing they open in a new tab, as the links of the sign-in's ticks do.
 */
export function SiteFooter({ locale }: { locale: Locale }) {
  const path = usePathname();
  const isWriting = isWritingPage(path);
  return (
    <footer className="site-footer">
      <nav aria-label={t(locale, "legal.title")}>
        {locale === "kn" && <p>{t(locale, "legal.inEnglish")}</p>}
        <ul>
          {LINKS.map(({ href, label }) => (
            <li key={href}>
              <Link
                href={href}
                hrefLang="en"
                prefetch={false}
                {...(isWriting && href !== path ? NEW_TAB : {})}
              >
                {t(locale, label)}
              </Link>
            </li>
          ))}
        </ul>
      </nav>
    </footer>
  );
}
