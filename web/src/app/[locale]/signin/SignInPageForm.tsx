"use client";

import { useRouter } from "next/navigation";
import type { Locale } from "@/lib/i18n";
import { SignInForm } from "./SignInForm";

/** The steps on the sign-in page, which then gives its place to where the person was going. */
export function SignInPageForm({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const router = useRouter();
  return <SignInForm locale={locale} onSignedIn={() => router.replace(returnTo)} />;
}
