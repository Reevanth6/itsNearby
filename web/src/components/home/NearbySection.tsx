import Link from "next/link";
import { Icon } from "@/components/Icon";
import { ShopLine } from "@/components/search/ShopLine";
import { profilePath } from "@/lib/branch-path";
import { openStateText } from "@/lib/card-hours";
import { format, t, type Locale } from "@/lib/i18n";
import type { Origin, Point } from "@/lib/location";
import { placeText } from "@/lib/result-text";
import type { ResultCard } from "@/lib/search-answer";
import { useNearby } from "./use-nearby";

/** As many as fill the width before the row scrolls. */
const SKELETON_COUNT = 3;

type NearbySectionProps = {
  locale: Locale;
  /** Where the visitor's searches start from; null until it is known. */
  origin: Origin | null;
};

/**
 * "Nearby" (ENG-01, SCR-MC-03, DEC-104): verified businesses around the visitor's place, in a row
 * that scrolls sideways, ordered as the search orders them and never by plan. Nothing shows before
 * a place is known, or when the answer fails.
 */
export function NearbySection({ locale, origin }: NearbySectionProps) {
  const area = areaOf(origin);
  const nearby = useNearby(locale, area?.point ?? null);
  if (area === null || nearby.status === "none") return null;
  return (
    <section className="nearby" aria-labelledby="nearby-title">
      <h2 id="nearby-title">{t(locale, "home.nearby")}</h2>
      {nearby.status === "loading" ? (
        <NearbySkeleton locale={locale} />
      ) : nearby.cards.length === 0 ? (
        <p>{emptyText(locale, area.name)}</p>
      ) : (
        <ul>
          {nearby.cards.map((card) => (
            <NearbyCard key={card.key} locale={locale} card={card} now={nearby.now} />
          ))}
        </ul>
      )}
    </section>
  );
}

type NearbyCardProps = { locale: Locale; card: ResultCard; now: number };

/** Its name opens its page, where Call and Directions are. */
function NearbyCard({ locale, card, now }: NearbyCardProps) {
  return (
    <li className="result">
      <h3>
        <Link href={profilePath(locale, card.branchId, card.slug)}>
          <bdi>{card.name}</bdi>
        </Link>
      </h3>
      <ShopLine name={null} localityName={card.localityName} place={placeText(locale, card)} />
      {card.hours !== null && (
        <div className="result-states">
          <p className={`state ${card.hours.isOpen ? "good" : "bad"}`}>
            {openStateText(locale, card.hours, now)}
          </p>
        </div>
      )}
      <p className="verified">
        <Icon name="check" />
        {t(locale, "trust.verifiedProvider")}
      </p>
    </li>
  );
}

function NearbySkeleton({ locale }: { locale: Locale }) {
  return (
    <div role="status">
      <p className="visually-hidden">{t(locale, "home.nearby.loading")}</p>
      <ul aria-hidden="true">
        {Array.from({ length: SKELETON_COUNT }, (_, index) => (
          <li key={index} className="result skeleton">
            <span />
            <span />
            <span />
          </li>
        ))}
      </ul>
    </div>
  );
}

/**
 * Where to look, and the area's name when it is one. A fix or a saved place has none: "near Home"
 * or "near Current location" would read wrong. Null while no place is known.
 */
function areaOf(origin: Origin | null): { point: Point; name: string | null } | null {
  switch (origin?.kind) {
    case "CHOSEN": {
      const { choice } = origin;
      return { point: choice.point, name: choice.source === "LOCALITY" ? choice.label : null };
    }
    case "APPROXIMATE": {
      const { centroid, name } = origin.area.locality;
      return { point: centroid, name };
    }
    default:
      return null;
  }
}

function emptyText(locale: Locale, locality: string | null): string {
  return locality === null
    ? t(locale, "home.nearby.emptyNearYou")
    : format(t(locale, "home.nearby.emptyNear"), { locality });
}
