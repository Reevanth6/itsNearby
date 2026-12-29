"use client";

import Link from "next/link";
import { useEffect } from "react";
import { AccountMenu } from "@/components/AccountMenu";
import { restoreSession, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";

type Props = {
  locale: Locale;
  /** Asks first while the page holds what was typed. */
  askFirst?: (leave: () => void) => void;
  /** As the menu's: its choices lie in the page. */
  staysOpen?: boolean;
};

/**
 * The corner of an owner's or a staff member's page (BUG-063): "Account", with the way back to the
 * customer's site in it. A guest gets that way back alone: the page itself offers "Sign in".
 */
export function ConsoleAccount({ locale, askFirst, staysOpen }: Props) {
  const session = useSession();
  useEffect(() => {
    void restoreSession();
  }, []);

  // Unseen until the session is known, but its place is kept: what is under it doesn't move then.
  if (session.status === "unknown")
    return (
      <button type="button" className="account-wait" disabled aria-hidden="true">
        {t(locale, "nav.account")}
      </button>
    );
  const customerSite = (
    <Link href={`/${locale}`} className="customer-site">
      {t(locale, "nav.customerSite")}
    </Link>
  );
  if (session.status === "guest") return customerSite;
  return (
    <AccountMenu
      locale={locale}
      phoneMasked={session.user.phoneMasked}
      askFirst={askFirst}
      staysOpen={staysOpen}
    >
      {customerSite}
    </AccountMenu>
  );
}
