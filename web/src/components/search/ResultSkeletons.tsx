import { t, type Locale } from "@/lib/i18n";

/** UX-ST-01: cards in the shape of the results, said once to a screen reader. */
export function ResultSkeletons({ locale, count = 6 }: { locale: Locale; count?: number }) {
  return (
    <div role="status">
      <p className="visually-hidden">{t(locale, "results.loading")}</p>
      <ul className="results" aria-hidden="true">
        {Array.from({ length: count }, (_, index) => (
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
