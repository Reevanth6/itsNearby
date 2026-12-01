"use client";

import Link from "next/link";
import { useEffect } from "react";
import { restoreSession, signOut, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import { signInHref } from "@/lib/returnTo";

/** Header link: "Sign in" for guests (back to this page afterwards), "Sign out" once signed in. */
export function AccountNav({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const session = useSession();

  useEffect(() => {
    void restoreSession();
  }, []);

  // Nothing until the session is known, so a returning user never sees "Sign in" flash before "Sign out".
  if (session.status === "unknown") return null;
  if (session.status === "signed-in")
    return (
      <button type="button" className="link" onClick={() => void signOut()}>
        {t(locale, "nav.signOut")}
      </button>
    );
  return <Link href={signInHref(locale, returnTo)}>{t(locale, "nav.signIn")}</Link>;
}
