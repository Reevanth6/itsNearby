"use client";

import { Fragment, type ReactNode } from "react";
import { useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import { putOffConsents, useMissingConsents } from "@/lib/missing-consents";
import { ConsentStep } from "./ConsentStep";
import { Sheet } from "./Sheet";

/**
 * The owners' and the staff's pages, which need the consents for everything (BUG-038, DEC-006): the
 * API refused a call for missing ones, so a sheet asks for them over the page. Over it, not in its
 * place: a refused save keeps what was typed. After a refused read the pages start again.
 */
export function ConsentsSheetHost({ locale, children }: { locale: Locale; children: ReactNode }) {
  const session = useSession();
  const { userId, timesToReadAgain } = useMissingConsents();
  return (
    <>
      <Fragment key={timesToReadAgain}>{children}</Fragment>
      {userId !== undefined && userId === session.user?.id && (
        <Sheet
          title={t(locale, "account.terms.title")}
          closeLabel={t(locale, "account.terms.close")}
          onClose={putOffConsents}
        >
          <ConsentStep locale={locale} userId={userId} />
        </Sheet>
      )}
    </>
  );
}
