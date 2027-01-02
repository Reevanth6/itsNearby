import Link from "next/link";
import { Icon } from "@/components/Icon";
import { t, type Locale } from "@/lib/i18n";

/** What "Verified business" means: in English in every language, as the legal pages are. */
const MEANING_PATH = "/en/legal/verified-business";

/**
 * "Verified business" on a card: the mark itself leads to what was checked and what wasn't
 * (BUG-101, D012). Many stand on a page, so none is fetched ahead.
 */
export function VerifiedMark({ locale }: { locale: Locale }) {
  const mark = t(locale, "trust.verifiedProvider");
  return (
    <Link
      href={MEANING_PATH}
      hrefLang="en"
      prefetch={false}
      className="verified-mark"
      aria-label={`${mark}: ${t(locale, "trust.verifiedMore")}`}
    >
      <Icon name="check" />
      {mark}
    </Link>
  );
}

/** The same beside the mark on a shop's or an item's page, where there is room to say it. */
export function VerifiedNote({ locale }: { locale: Locale }) {
  return (
    <p className="muted verified-note">
      {t(locale, "trust.verifiedNote")}{" "}
      <Link href={MEANING_PATH} hrefLang="en" prefetch={false}>
        {t(locale, "trust.verifiedMore")}
      </Link>
    </p>
  );
}
