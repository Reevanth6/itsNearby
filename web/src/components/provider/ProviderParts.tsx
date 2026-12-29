"use client";

import Link from "next/link";
import { useEffect, useState, type MouseEvent } from "react";
import { BrandLogo } from "@/components/BrandLogo";
import { ConsoleAccount } from "@/components/ConsoleAccount";
import { SignOutNotice } from "@/components/SignOutNotice";
import { tp } from "@/lib/copy-provider";
import { otherLocale, t } from "@/lib/i18n";
import { isKannadaOffered } from "@/lib/offered-locales";
import { PROVIDER_HOME_PATH } from "./paths";
import { useProviderLocale } from "./ProviderLocale";

// Pieces every provider page shares (ST-053 slice b; design §12 common states, §26 UX review).

/** §12 common states: a read slower than this says so and offers a retry, as search does. */
export const SLOW_AFTER_MS = 8_000;

/**
 * U8 (owner, 2026-12-20): "Contact support" leads to the grievance page, which takes tickets and
 * shows their status, until a support channel of its own exists.
 */
export function SupportLink() {
  const { locale } = useProviderLocale();
  return (
    <p>
      <Link href={`/${locale}/grievance`}>{tp(locale, "wp.common.contactSupport")}</Link>
    </p>
  );
}

/**
 * The switch to the other language (U18), and whether the account was told. The status region is
 * always there and only its text changes, so screen readers announce it (U16). Nothing while there
 * is no other language to switch to (ST-096).
 */
export function LanguageSwitch() {
  const { locale, isUnsaved, choose } = useProviderLocale();
  if (!isKannadaOffered()) return null;
  const other = otherLocale(locale);
  return (
    <>
      <button type="button" lang={other} onClick={() => choose(other)}>
        {t(locale, "nav.otherLanguage")}
      </button>
      <p role="status">{isUnsaved ? tp(locale, "wp.shell.languageNotSaved") : ""}</p>
    </>
  );
}

/** The logo, home to the person's businesses (ST-097a). */
export function HomeLogo({ onClick }: { onClick?: (event: MouseEvent) => void }) {
  return (
    <Link href={PROVIDER_HOME_PATH} className="brand" onClick={onClick}>
      <BrandLogo />
    </Link>
  );
}

/**
 * How every owner's header ends: the language switch, the account (BUG-063) and, on a line of its
 * own, a sign-out our server hasn't confirmed yet (DEC-097).
 */
export function HeaderEnd({ askFirst }: { askFirst?: (leave: () => void) => void }) {
  const { locale } = useProviderLocale();
  return (
    <>
      <LanguageSwitch />
      <ConsoleAccount locale={locale} askFirst={askFirst} />
      <SignOutNotice locale={locale} />
    </>
  );
}

/** A page's frame before it knows its business: home (U59), and the header's end. */
export function PlainHeader({ hasHomeLink = false }: { hasHomeLink?: boolean }) {
  const { locale } = useProviderLocale();
  return (
    <header className="provider-header">
      <HomeLogo />
      {hasHomeLink && <Link href={PROVIDER_HOME_PATH}>{tp(locale, "wp.shell.homeLink")}</Link>}
      <HeaderEnd />
    </header>
  );
}

/**
 * The skeleton of what is loading, without words (U17); after `SLOW_AFTER_MS` it says the read is
 * slow and offers to read again. The region is always there, so the slow line is announced.
 */
export function LoadingState({ onRetry }: { onRetry: () => void }) {
  const { locale } = useProviderLocale();
  // A retry starts the wait again, as a new attempt.
  const [attempt, setAttempt] = useState(0);
  const [slowAttempt, setSlowAttempt] = useState<number | null>(null);
  useEffect(() => {
    const timer = setTimeout(() => setSlowAttempt(attempt), SLOW_AFTER_MS);
    return () => clearTimeout(timer);
  }, [attempt]);
  const isSlow = slowAttempt === attempt;
  const retry = () => {
    setAttempt((count) => count + 1);
    onRetry();
  };
  return (
    <div aria-busy="true">
      <div className="provider-skeleton" />
      <div role="status">
        {isSlow && (
          <>
            <p>{t(locale, "results.slow")}</p>
            <button type="button" onClick={retry}>
              {tp(locale, "wp.common.retry")}
            </button>
          </>
        )}
      </div>
    </div>
  );
}

/** U19: the page's own `<title>`, put back when the page goes. */
export function usePageTitle(title: string): void {
  useEffect(() => {
    const previous = document.title;
    document.title = title;
    return () => {
      document.title = previous;
    };
  }, [title]);
}
