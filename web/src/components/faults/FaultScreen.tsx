"use client";

import { useRouter } from "next/navigation";
import { startTransition, useEffect, useRef } from "react";
import { t, type Locale } from "@/lib/i18n";
import { usePageTitle } from "@/lib/use-page-title";
import { useFaultReport } from "./use-fault-report";

type Props = {
  error: Error;
  /** Next.js's: draws the failed part again. */
  reset: () => void;
  locale: Locale;
  homePath: string;
  /** A console's pages hold forms. */
  mayLoseChanges?: boolean;
};

/**
 * What a person sees in place of a page that failed (ST-088 design §4; WCAG 2.4.2, 2.4.3): that it
 * is our fault, Try again, and a way out. The heading takes the focus, as the page they were on is
 * gone.
 */
export function FaultScreen({ error, reset, locale, homePath, mayLoseChanges = false }: Props) {
  const router = useRouter();
  const heading = useRef<HTMLHeadingElement>(null);
  const title = t(locale, "fault.title");
  usePageTitle(title);
  useFaultReport(error);
  useEffect(() => heading.current?.focus(), []);
  const isRetrying = useRef(false);
  useEffect(
    () => () => {
      if (isRetrying.current) focusRecoveredPage();
    },
    [],
  );

  // `reset` alone draws the same server answer again; the refresh asks for a new one.
  const tryAgain = () => {
    isRetrying.current = true;
    startTransition(() => {
      router.refresh();
      reset();
    });
  };

  return (
    <main className="fault-screen">
      <h1 ref={heading} tabIndex={-1}>
        {title}
      </h1>
      <p>{t(locale, "fault.text")}</p>
      {mayLoseChanges && <p>{t(locale, "fault.unsaved")}</p>}
      <p>
        <button type="button" onClick={tryAgain}>
          {t(locale, "results.retry")}
        </button>
      </p>
      <p>
        {/* A plain link: a full load leaves the failed page's state behind. */}
        <a href={homePath}>{t(locale, "fault.home")}</a>
      </p>
    </main>
  );
}

/** Try again is gone with this screen, and the focus with it: on to the page that came back. */
function focusRecoveredPage() {
  if (document.activeElement !== document.body) return;
  const place =
    document.querySelector<HTMLElement>("main h1") ?? document.querySelector<HTMLElement>("main");
  if (place === null) return;
  place.tabIndex = -1;
  place.focus();
}
