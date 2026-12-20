"use client";

import Link from "next/link";
import { useEffect, useState } from "react";
import { ConfirmSheet } from "@/components/provider/ConfirmSheet";
import { restoreSession, signOut, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import { signInHref } from "@/lib/returnTo";

/**
 * Header links: "Sign in" for guests (back to this page afterwards); once signed in, "Sign out" and
 * "Sign out of all devices", which asks first (DEC-060 item 6).
 */
export function AccountNav({ locale, returnTo }: { locale: Locale; returnTo: string }) {
  const session = useSession();
  const [isConfirming, setIsConfirming] = useState(false);
  const [isSending, setIsSending] = useState(false);

  useEffect(() => {
    void restoreSession();
  }, []);

  // Nothing until the session is known: a returning user never sees "Sign in" flash first.
  if (session.status === "unknown") return null;
  if (session.status !== "signed-in")
    return <Link href={signInHref(locale, returnTo)}>{t(locale, "nav.signIn")}</Link>;

  async function signOutEverywhere() {
    setIsSending(true);
    try {
      // signOut ends with the local sign-out, so this component then shows "Sign in".
      await signOut({ allDevices: true });
    } finally {
      setIsSending(false);
      setIsConfirming(false);
    }
  }

  return (
    <>
      <button type="button" className="link" onClick={() => void signOut()}>
        {t(locale, "nav.signOut")}
      </button>
      <button type="button" className="link" onClick={() => setIsConfirming(true)}>
        {t(locale, "nav.signOutEverywhere")}
      </button>
      <ConfirmSheet
        isOpen={isConfirming}
        title={t(locale, "nav.signOutEverywhere.title")}
        description={t(locale, "nav.signOutEverywhere.body")}
        keepLabel={t(locale, "nav.signOutEverywhere.cancel")}
        confirmLabel={t(locale, "nav.signOutEverywhere.confirm")}
        canConfirm
        isSending={isSending}
        onKeep={() => setIsConfirming(false)}
        onConfirm={() => void signOutEverywhere()}
      />
    </>
  );
}
