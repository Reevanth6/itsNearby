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

  // Nothing until the session is known: a returning user never sees "Sign in" flash first.
  if (session.status === "unknown") return null;
  if (session.status === "guest")
    return (
      <SignInLink locale={locale} returnTo={returnTo} className="sign-in">
        {t(locale, "nav.signIn")}
      </SignInLink>
    );
  return <AccountMenu locale={locale} phoneMasked={session.user.phoneMasked} />;
}
