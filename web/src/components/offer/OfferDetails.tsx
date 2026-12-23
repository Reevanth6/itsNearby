import { isProviderCopyKey, tp } from "@/lib/copy-provider";
import { clockText } from "@/lib/hours-text";
import { t, type Locale } from "@/lib/i18n";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferBatch, OfferDetail } from "@/lib/offer-detail";
import { attributeFacts, batchDaysText } from "@/lib/offer-facts";

/** The offer's details, label and value; a line of its own when their labels couldn't be read. */
export function OfferDetails({
  locale,
  attributes,
  category,
}: {
  locale: Locale;
  attributes: OfferDetail["attributes"];
  /** Null when the category couldn't be read. */
  category: OfferCategory | null;
}) {
  if (attributes.size === 0) return null;
  const facts = category === null ? null : attributeFacts(attributes, category, locale);
  if (facts?.length === 0) return null;
  return (
    <section>
      <h2>{t(locale, "offer.details")}</h2>
      {facts === null ? (
        <p>{t(locale, "offer.detailsFailed")}</p>
      ) : (
        <dl className="offer-facts">
          {facts.map(({ key, label, value }) => (
            <div key={key}>
              <dt>{label}</dt>
              <dd>
                <bdi>{value}</bdi>
              </dd>
            </div>
          ))}
        </dl>
      )}
    </section>
  );
}

/** Class batches, for information: nothing is booked here (08 G-3, D001). */
export function OfferBatches({ locale, batches }: { locale: Locale; batches: OfferBatch[] }) {
  return (
    <section>
      <h2>{t(locale, "offer.batches")}</h2>
      <p>{t(locale, "offer.batchesInfo")}</p>
      <ul className="offer-batches" role="list">
        {batches.map((batch, index) => (
          <li key={index}>
            <strong>{batchDaysText(batch.days, locale)}</strong>
            <br />
            {clockText(locale, batch.startTime)} – {clockText(locale, batch.endTime)}
            {wordsOf(locale, batch).map((words) => (
              <span key={words}> · {words}</span>
            ))}
            {batch.note !== null && (
              <>
                <br />
                <bdi>{batch.note}</bdi>
              </>
            )}
          </li>
        ))}
      </ul>
    </section>
  );
}

/** The age group and the level in the words the provider chose them by; an unknown code is left out. */
function wordsOf(locale: Locale, { ageGroup, level }: OfferBatch): string[] {
  return [`wp.offer.age.${ageGroup}`, `wp.offer.level.${level}`]
    .filter(isProviderCopyKey)
    .map((key) => tp(locale, key));
}
