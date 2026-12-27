"use client";

import Link from "next/link";
import { useEffect, useId, useRef, useState, type ReactNode } from "react";
import { ConfirmSheet } from "@/components/provider/ConfirmSheet";
import { SignInLink } from "@/components/signin/SignInLink";
import { restoreSession, signOut, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";

/**
 * The header's "Sign in" for guests (back to this page afterwards); once signed in, "Account" with
 * "Your data" (ST-115), "Sign out" and "Sign out of all devices", which asks first (DEC-060 item
 * 6).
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
    return (
      <SignInLink locale={locale} returnTo={returnTo} className="sign-in">
        {t(locale, "nav.signIn")}
      </SignInLink>
    );

  async function signOutEverywhere() {
    setIsSending(true);
    try {
      // Signed out here at once, so this component shows "Sign in" while the API is asked.
      await signOut({ allDevices: true });
    } finally {
      setIsSending(false);
      setIsConfirming(false);
    }
  }

  return (
    <>
      <AccountMenu label={t(locale, "nav.account")}>
        <Link href={`/${locale}/account`}>{t(locale, "nav.yourData")}</Link>
        <button type="button" onClick={() => void signOut()}>
          {t(locale, "nav.signOut")}
        </button>
        <button type="button" onClick={() => setIsConfirming(true)}>
          {t(locale, "nav.signOutEverywhere")}
        </button>
      </AccountMenu>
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

/** A button that shows its choices under it; Esc, or going elsewhere, hides them. */
function AccountMenu({ label, children }: { label: string; children: ReactNode }) {
  const [isOpen, setOpen] = useState(false);
  const button = useRef<HTMLButtonElement>(null);
  const choicesId = useId();
  return (
    <div
      className="account-menu"
      onKeyDown={(event) => {
        if (event.key !== "Escape" || !isOpen) return;
        setOpen(false);
        button.current?.focus();
      }}
      onBlur={(event) => {
        if (!event.currentTarget.contains(event.relatedTarget)) setOpen(false);
      }}
    >
      <button
        ref={button}
        type="button"
        aria-expanded={isOpen}
        aria-controls={choicesId}
        onClick={() => setOpen(!isOpen)}
      >
        {label}
      </button>
      <div
        id={choicesId}
        className="account-choices"
        hidden={!isOpen}
        // Chosen: the button takes the focus first, so a question asked next gives it back there.
        onClickCapture={() => {
          button.current?.focus();
          setOpen(false);
        }}
      >
        {children}
      </div>
    </div>
  );
}
