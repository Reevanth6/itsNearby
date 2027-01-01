import Link from "next/link";
import { Icon } from "@/components/Icon";
import { OpenNowLine } from "@/components/profile/OpenNowLine";
import { StatusBanner } from "@/components/profile/ProfileView";
import "@/components/profile/profile.css";
import { VerifiedNote } from "@/components/VerifiedMark";
import { profilePath } from "@/lib/branch-path";
import { format, t, type Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferDetail } from "@/lib/offer-detail";
import { descriptionOf, detailPriceWords, isForSale } from "@/lib/offer-facts";
import { isBusinessClosed, type PublicBranch } from "@/lib/profile-api";
import { isRentalCategory, isRentalTerm } from "@/lib/rental";
import { dateText, stockConfirmedText, stockText } from "@/lib/result-text";
import { guestsText, isStayFact } from "@/lib/stay";
import { PriceFact, StockFact } from "../OfferFacts";
import { IsolatedList } from "../PriceLine";
import { OfferBatches, OfferDetails } from "./OfferDetails";
import { RentalLine } from "./RentalLine";
import { RentalTerms } from "./RentalTerms";

type OfferViewProps = {
  locale: Locale;
  offer: OfferDetail;
  branch: PublicBranch;
  category: OfferCategory | null;
  now: number;
  actions: React.ReactNode;
};

/**
 * One product or service (ST-066 design §4, SCR-MC-08): what it is and costs, who sells it and how
 * to reach them, then the rest. Drawn on the server from guest answers; the parts that run in the
 * browser get only the fields they show (LOC-05, S-4).
 */
export function OfferView({ locale, offer, branch, category, now, actions }: OfferViewProps) {
  const kind = [offer.brand, offer.model].filter((text) => text !== null);
  const description = descriptionOf(offer, locale);
  // "Call to join" is no use for a closed business, whose calls are off (W2-U3).
  const hasBatches = offer.batches.length > 0 && isForSale(branch);
  // A room's facts (ST-114) are drawn with its terms, and who can stay under its name.
  const isTerm = (key: string) => isRentalTerm(key) || isStayFact(key);
  const terms = [...offer.attributes].filter(([key]) => isTerm(key));
  const details = new Map([...offer.attributes].filter(([key]) => !isTerm(key)));
  const guests = offer.stay === null ? null : guestsText(locale, offer.stay);
  // The category says it; without it (it couldn't be read), any of the terms does.
  const isRental = category === null ? terms.length > 0 : isRentalCategory(category);
  // The terms are of a sale that a closed business no longer makes, as its price is.
  const hasTerms = isRental && terms.length > 0 && isForSale(branch);
  const confirmed = <DetailsConfirmed locale={locale} offer={offer} now={now} />;
  return (
    <article className="profile offer-page">
      <header>
        <h1>
          <bdi>{offer.title}</bdi>
        </h1>
        {kind.length > 0 && (
          <p className="muted">
            <IsolatedList texts={kind} separator=" · " />
          </p>
        )}
        {category !== null && <p className="muted">{category.name}</p>}
        {guests !== null && <p className="state guests">{guests}</p>}
      </header>
      <StatusBanner locale={locale} status={branch.operationalStatus} />
      {branch.managementStatus === "UNMANAGED" && (
        <p className="notice">{t(locale, "profile.unmanagedNotice")}</p>
      )}
      {isForSale(branch) && <Price locale={locale} offer={offer} now={now} />}
      {isForSale(branch) && offer.availability !== null && (
        <RentalLine locale={locale} availability={offer.availability} now={now} />
      )}
      {hasTerms && (
        <>
          <RentalTerms locale={locale} attributes={offer.attributes} stay={offer.stay} />
          {confirmed}
        </>
      )}
      <Seller locale={locale} offer={offer} branch={branch} isRental={isRental} />
      {actions}
      {!hasTerms && (description !== null || details.size > 0 || hasBatches) && confirmed}
      {description !== null && (
        <section>
          <h2>{t(locale, "offer.description")}</h2>
          <p className="offer-description" lang={description.lang}>
            <bdi>{description.text}</bdi>
          </p>
        </section>
      )}
      <OfferDetails locale={locale} attributes={details} category={category} />
      {hasBatches && <OfferBatches locale={locale} batches={offer.batches} />}
    </article>
  );
}

type Shown = { locale: Locale; offer: OfferDetail; now: number };

function Price({ locale, offer, now }: Shown) {
  const stock = offer.stock === null ? null : stockText(locale, offer.stock);
  const until = dateText(locale, offer.validUntil);
  return (
    <div className="offer-price">
      <PriceFact
        words={detailPriceWords(locale, offer)}
        price={offer.price}
        locale={locale}
        now={now}
        isPerPerson={offer.stay !== null && offer.stay.guests !== null}
      />
      {offer.stock !== null && stock !== null && (
        <StockFact text={stock} stock={offer.stock} locale={locale} now={now} />
      )}
      {until !== null && (
        <p className="muted">{format(t(locale, "offer.listedUntil"), { date: until })}</p>
      )}
    </div>
  );
}

/** Who sells it, with the way to everything else they sell. */
function Seller({
  locale,
  offer,
  branch,
  isRental,
}: Omit<Shown, "now"> & { branch: PublicBranch; isRental: boolean }) {
  const { name, localityName, isVerifiedProvider } = offer.branch;
  const seller = offer.serviceDetails === null ? "offer.soldBy" : "offer.providedBy";
  const heading = offer.stay !== null ? "stay.runBy" : isRental ? "offer.rentedBy" : seller;
  const isUnmanaged = branch.managementStatus === "UNMANAGED";
  return (
    <section>
      <h2>{t(locale, heading)}</h2>
      <p>
        <Link href={profilePath(locale, branch.id, branch.slug)} className="offers-see-all">
          <bdi>{name}</bdi>
        </Link>
      </p>
      {localityName !== null && <p>{localityName}</p>}
      {isVerifiedProvider && (
        <>
          <p className="badge">
            <Icon name="check" />
            {t(locale, "trust.verifiedProvider")}
          </p>
          <VerifiedNote locale={locale} />
        </>
      )}
      <OpenNowLine
        locale={locale}
        branch={{ hours: branch.hours, liveStatus: isUnmanaged ? undefined : branch.liveStatus }}
        isBusinessClosed={isBusinessClosed(branch)}
      />
    </section>
  );
}

/**
 * When a service's description, details and batches were last confirmed, together (AC-e9b): said just
 * above the first of them.
 */
function DetailsConfirmed({ locale, offer, now }: Shown) {
  if (offer.serviceDetails === null) return null;
  const confirmed =
    stockConfirmedText(locale, offer.serviceDetails, now) ??
    t(locale, "trust.notRecentlyConfirmed");
  return <p className="muted">{format(t(locale, "offer.detailsConfirmed"), { confirmed })}</p>;
}
