"use client";

import { usePathname } from "next/navigation";
import { createContext, useCallback, useContext, useState, type ReactNode } from "react";
import { SignInForm } from "@/app/[locale]/signin/SignInForm";
import { accountButton } from "@/components/AccountMenu";
import { getSession, useSession } from "@/lib/auth";
import { t, type Locale } from "@/lib/i18n";
import { loadPage } from "@/lib/navigate";
import { safeReturnTo } from "@/lib/returnTo";
import { isWritingPage } from "@/lib/writing-pages";
import { Sheet } from "./Sheet";
import { SignedInStep } from "./SignedInStep";

export type SignInRequest = {
  /** Where to go once signed in, its action included (ADR-12). */
  returnTo: string;
  /** What signing in is for: "Sign in to call Sharma Hardware". */
  title: string;
};

/** Opens the sheet; null where no sheet is on the page, and a link goes to the sign-in page. */
const OpenSignIn = createContext<((request: SignInRequest) => void) | null>(null);
export const useSignInSheet = () => useContext(OpenSignIn);

type Opened = SignInRequest & {
  /** The page it was opened on. */
  path: string;
  /** Who was signed in when it opened: they sign in no more, and may owe the consents. */
  userId: string | undefined;
};

/**
 * Sign-in as a sheet over the page the person is on (ST-097d, SCR-MC-18). It lives in the layout,
 * not in the link that opens it: that link goes the moment the code is right, while the consents
 * are still being recorded (ID-02.0). The steps are the sign-in page's own.
 */
export function SignInSheetHost({ locale, children }: { locale: Locale; children: ReactNode }) {
  const [opened, setOpened] = useState<Opened | null>(null);
  const path = usePathname();
  const userId = useSession().user?.id;
  const open = useCallback(
    // Asked here and not taken from the render, so that the links aren't drawn again for it.
    (request: SignInRequest) => setOpened({ ...request, path, userId: getSession().user?.id }),
    [path],
  );
  const close = () => setOpened(null);
  const returnTo = opened?.returnTo;
  const goOn = useCallback(() => {
    const target = safeReturnTo(returnTo, locale);
    // Loading it again would lose what they wrote, and the forms follow the session as it changes.
    if (target === path && isWritingPage(path)) setOpened(null);
    else loadPage(target);
  }, [returnTo, locale, path]);
  // Another page came under it (Back, or a link in it): what it was for is gone.
  if (opened !== null && opened.path !== path) close();
  // Their session ended meanwhile: whoever goes on signs in.
  else if (opened?.userId !== undefined && opened.userId !== userId)
    setOpened({ ...opened, userId: undefined });

  return (
    <OpenSignIn value={open}>
      {children}
      {opened !== null && (
        <Sheet
          title={opened.userId === undefined ? opened.title : t(locale, "account.terms.title")}
          closeLabel={t(
            locale,
            opened.userId === undefined ? "signin.close" : "account.terms.close",
          )}
          onClose={close}
          insteadOfOpener={accountButton}
        >
          {opened.userId === undefined ? (
            <SignInForm locale={locale} onSignedIn={goOn} onBrowse={close} />
          ) : (
            <SignedInStep locale={locale} userId={opened.userId} onGiven={goOn} onBrowse={close} />
          )}
        </Sheet>
      )}
    </OpenSignIn>
  );
}
