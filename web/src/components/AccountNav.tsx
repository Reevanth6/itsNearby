"use client";

import { useEffect } from "react";
import { AccountMenu } from "@/components/AccountMenu";
import { SignInLink } from "@/components/signin/SignInLink";
import { restoreSession, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";

/**
 * The customer header's "Sign in" for guests (back to this page afterwards), and "Account" once
 * signed in.
 */
export function AccountNav({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const session = useSession();
  useEffect(() => {
    void restoreSession();
  }, []);

  // Unseen until the session is known, so a returning user never sees "Sign in" flash first. Its
  // place is kept: on a small phone it starts a row, which would move the whole page (BUG-075).
  if (session.status === "unknown")
    return (
      <span className="sign-in account-wait" aria-hidden="true">
        {t(locale, "nav.signIn")}
      </span>
    );
  if (session.status === "guest")
    return (
      <SignInLink locale={locale} returnTo={returnTo} className="sign-in">
        {t(locale, "nav.signIn")}
      </SignInLink>
    );
  return <AccountMenu locale={locale} phoneMasked={session.user.phoneMasked} />;
}
