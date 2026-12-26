import Link from "next/link";
import { format, t, type Locale } from "@/lib/i18n";
import type { OffersPreview } from "@/lib/public-offers";
import { OfferCard } from "./OfferCard";

type ProfileOffersProps = {
  locale: Locale;
  preview: OffersPreview;
  branch: { id: string; slug: string | null };
  /** The business's name as the page shows it, for "See all"'s own name. */
  name: string;
  /** A place to stay, whose offers are kinds of room (ST-114). */
  isStay: boolean;
  /** The whole list, `/{locale}/b/{branch}/offers`. */
  listPath: string;
  now: number;
};

/**
 * What a business sells, on its profile (ST-066 design §3, SCR-MC-07's catalog section). A full
 * preview may not be everything, so only then "See all" leads to the list.
 */
export function ProfileOffers({
  locale,
  preview,
  branch,
  name,
  isStay,
  listPath,
  now,
}: ProfileOffersProps) {
  const { offers } = preview;
  return (
    <section className="profile-offers" aria-labelledby="offers-title">
      <h2 id="offers-title">{t(locale, isStay ? "stay.rooms" : "offers.title")}</h2>
      {offers.length === 0 ? (
        <p>{t(locale, preview.isUnreadable ? "offers.unavailable" : "offers.empty")}</p>
      ) : (
        <ul className="results" role="list">
          {offers.map((offer) => (
            <OfferCard
              key={offer.id}
              locale={locale}
              offer={offer}
              branch={branch}
              now={now}
              level={3}
            />
          ))}
        </ul>
      )}
      {preview.mayHaveMore && (
        <p>
          <Link
            href={listPath}
            className="offers-see-all"
            aria-label={format(t(locale, "a11y.offersSeeAll"), { name })}
          >
            {t(locale, "offers.seeAll")}
          </Link>
        </p>
      )}
    </section>
  );
}
