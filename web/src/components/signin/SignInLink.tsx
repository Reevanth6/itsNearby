"use client";

import Link from "next/link";
import type { MouseEvent, ReactNode } from "react";
import { isPlainTap, rememberChosenAction } from "@/lib/chosen-action";
import { t, type Locale } from "@/lib/i18n";
import { signInHref } from "@/lib/returnTo";
import { useSignInSheet } from "./SignInSheet";

type SignInLinkProps = {
  locale: Locale;
  returnTo: string;
  /** The sheet's title; "Sign in" unless it is for something. */
  title?: string;
  className?: string;
  children: ReactNode;
};

/**
 * A link to the sign-in page that opens the sheet instead on a plain tap (ST-097d). Without
 * scripts, in a new tab or where there is no sheet, it is the link it looks like.
 */
export function SignInLink({ locale, returnTo, title, className, children }: SignInLinkProps) {
  const openSheet = useSignInSheet();
  function open(event: MouseEvent) {
    if (!isPlainTap(event)) return;
    // A tap on "Sign in to call": the profile runs the call on return only for this mark.
    rememberChosenAction(returnTo);
    if (openSheet === null) return;
    event.preventDefault();
    openSheet({ returnTo, title: title ?? t(locale, "signin.title") });
  }
  return (
    <Link href={signInHref(locale, returnTo)} className={className} onClick={open}>
      {children}
    </Link>
  );
}
