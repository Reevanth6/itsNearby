import Link from "next/link";
import { t, type Locale } from "@/lib/i18n";

/**
 * The first two answers are open: what the badge means, and that the order isn't paid for (D010;
 * DEC-114: an advertisement, when there is one, is marked and stands apart from the results).
 */
const QUESTIONS = [
  {
    question: "category.verifiedQuestion",
    answer: "category.verifiedAnswer",
    isOpen: true,
    more: { href: "/en/legal/verified-business", label: "trust.verifiedMore" },
  },
  {
    question: "category.paidQuestion",
    answer: "category.paidAnswer",
    isOpen: true,
    more: { href: "/en/legal/how-results-are-ordered", label: "legal.ranking" },
  },
  {
    question: "category.chargeQuestion",
    answer: "category.chargeAnswer",
    isOpen: false,
    more: null,
  },
  {
    question: "category.pricesQuestion",
    answer: "category.pricesAnswer",
    isOpen: false,
    more: null,
  },
] as const;

/**
 * "Good to know": what people ask before they call a business from a category page (02 §7,
 * ST-119 slice 6). Plain text only: Google shows no result made of questions since May 2026.
 */
export function CategoryQuestions({ locale }: { locale: Locale }) {
  return (
    <section className="category-questions" aria-labelledby="category-questions-heading">
      <h2 id="category-questions-heading">{t(locale, "category.goodToKnow")}</h2>
      {QUESTIONS.map(({ question, answer, isOpen, more }) => (
        <details key={question} open={isOpen}>
          <summary>{t(locale, question)}</summary>
          <p>{t(locale, answer)}</p>
          {more !== null && (
            <p>
              <Link href={more.href} hrefLang="en" prefetch={false}>
                {t(locale, more.label)}
              </Link>
            </p>
          )}
        </details>
      ))}
    </section>
  );
}
