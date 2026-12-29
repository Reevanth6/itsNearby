"use client";

import Link from "next/link";
import type { ReactNode } from "react";
import { SignInLink } from "@/components/signin/SignInLink";
import { useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";

// The customer site's ways to a business (BUG-051 design §3). Until the session is known they are a
// guest's, as the server draws them.

const DASHBOARD = "/provider";
const ONBOARDING = "/provider/onboarding";

/**
 * "For businesses", and "Claim it" on a shop's page: to the page that says what a listing is, or
 * for a signed-in person, owner or not, to `/provider`, where an owner starts each day.
 */
export function ForBusinessesLink({ locale, children }: { locale: Locale; children: ReactNode }) {
  const isSignedIn = useSession().user !== null;
  return <Link href={isSignedIn ? DASHBOARD : `/${locale}/for-business`}>{children}</Link>;
}

/** "List your business": the first step of adding one, after signing in. */
export function StartListing({ locale }: { locale: Locale }) {
  const isSignedIn = useSession().user !== null;
  const label = t(locale, "business.start");
  if (isSignedIn)
    return (
      <Link href={ONBOARDING} className="action primary">
        {label}
      </Link>
    );
  return (
    <SignInLink
      locale={locale}
      returnTo={ONBOARDING}
      title={t(locale, "business.signIn")}
      className="action primary"
    >
      {label}
    </SignInLink>
  );
}
