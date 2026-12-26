"use client";

import { usePathname } from "next/navigation";
import { createContext, useCallback, useContext, useState, type ReactNode } from "react";
import { SignInForm } from "@/app/[locale]/signin/SignInForm";
import { t, type Locale } from "@/lib/i18n";
import { loadPage } from "@/lib/navigate";
import { safeReturnTo } from "@/lib/returnTo";
import { Sheet } from "./Sheet";

export type SignInRequest = {
  /** Where to go once signed in, its action included (ADR-12). */
  returnTo: string;
  /** What signing in is for: "Sign in to call Sharma Hardware". */
  title: string;
};

/** Opens the sheet; null where no sheet is on the page, and a link goes to the sign-in page. */
const OpenSignIn = createContext<((request: SignInRequest) => void) | null>(null);
export const useSignInSheet = () => useContext(OpenSignIn);

/**
 * Sign-in as a sheet over the page the person is on (ST-097d, SCR-MC-18). It lives in the layout,
 * not in the link that opens it: that link goes the moment the code is right, while the consents
 * are still being recorded (ID-02.0). The steps are the sign-in page's own.
 */
export function SignInSheetHost({ locale, children }: { locale: Locale; children: ReactNode }) {
  const [request, setRequest] = useState<SignInRequest | null>(null);
  const [openPath, setOpenPath] = useState<string | null>(null);
  const path = usePathname();
  const open = useCallback(
    (next: SignInRequest) => {
      setOpenPath(path);
      setRequest(next);
    },
    [path],
  );
  // Another page came under it (Back, or a link in it): what it was for is gone.
  if (request !== null && openPath !== path) setRequest(null);

  return (
    <OpenSignIn value={open}>
      {children}
      {request !== null && (
        <Sheet
          title={request.title}
          closeLabel={t(locale, "signin.close")}
          onClose={() => setRequest(null)}
        >
          <SignInForm
            locale={locale}
            onSignedIn={() => loadPage(safeReturnTo(request.returnTo, locale))}
            onBrowse={() => setRequest(null)}
          />
        </Sheet>
      )}
    </OpenSignIn>
  );
}
