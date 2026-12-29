"use client";

import Link from "next/link";
import { useId, useRef, useState, type ReactNode } from "react";
import { flushSync } from "react-dom";
import { ConfirmSheet } from "@/components/provider/ConfirmSheet";
import { signOut } from "@/lib/auth";
import { format, t, type Locale } from "@/lib/i18n";

type Props = {
  locale: Locale;
  phoneMasked: string;
  /** Asks first where a sign-out would lose something typed; by itself it signs out at once. */
  askFirst?: (leave: () => void) => void;
  /** Where the choices lie in the page and cover nothing: closing would move it under a tap. */
  staysOpen?: boolean;
  /** More to choose, after "Your data". */
  children?: ReactNode;
};

const atOnce = (leave: () => void) => leave();

/** The button of the menu below, for a sheet whose "Sign in" link it has replaced (BUG-052). */
export const accountButton = () => document.querySelector<HTMLElement>(".account-menu > button");

/**
 * "Account" in the header of a signed-in person, on the customer's site and in both consoles
 * (BUG-063): whose session it is, "Your data" (ST-115), "Sign out", and "Sign out of all devices",
 * which asks first (DEC-060 item 6).
 */
export function AccountMenu({
  locale,
  phoneMasked,
  askFirst = atOnce,
  staysOpen = false,
  children,
}: Props) {
  const [isConfirming, setIsConfirming] = useState(false);
  const whoseId = useId();

  function leave(end: () => Promise<void>) {
    setIsConfirming(false);
    askFirst(() => {
      // `signOut` makes a guest before it waits for anything (auth.sign-out.test.ts), so in this
      // very pass the menu goes, and in the consoles its page too. The keyboard goes to the first
      // "Sign in" there is then: the header's on the customer's site, the page's own in a console.
      flushSync(() => void end());
      document.querySelector<HTMLElement>('a[href*="/signin?"]')?.focus();
    });
  }

  return (
    <>
      <Disclosure label={t(locale, "nav.account")} choicesNameId={whoseId} staysOpen={staysOpen}>
        <p id={whoseId}>{format(t(locale, "account.signedInAs"), { phone: phoneMasked })}</p>
        <Link href={`/${locale}/account`}>{t(locale, "nav.yourData")}</Link>
        {children}
        <button type="button" onClick={() => leave(() => signOut())}>
          {t(locale, "nav.signOut")}
        </button>
        <button type="button" onClick={() => setIsConfirming(true)}>
          {t(locale, "nav.signOutEverywhere")}
        </button>
      </Disclosure>
      <ConfirmSheet
        isOpen={isConfirming}
        title={t(locale, "nav.signOutEverywhere.title")}
        description={t(locale, "nav.signOutEverywhere.body")}
        keepLabel={t(locale, "nav.signOutEverywhere.cancel")}
        confirmLabel={t(locale, "nav.signOutEverywhere.confirm")}
        canConfirm
        isSending={false}
        onKeep={() => setIsConfirming(false)}
        onConfirm={() => leave(() => signOut({ allDevices: true }))}
      />
    </>
  );
}

type DisclosureProps = {
  label: string;
  /** The element that names the choices, for whoever moves through them by keyboard. */
  choicesNameId: string;
  staysOpen: boolean;
  children: ReactNode;
};

/** A button that shows its choices under it; Esc hides them, and so does going elsewhere. */
function Disclosure({ label, choicesNameId, staysOpen, children }: DisclosureProps) {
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
        if (!staysOpen && !event.currentTarget.contains(event.relatedTarget)) setOpen(false);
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
        role="group"
        aria-labelledby={choicesNameId}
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
