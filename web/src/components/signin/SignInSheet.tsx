"use client";

import { usePathname } from "next/navigation";
import {
  createContext,
  useCallback,
  useContext,
  useEffect,
  useId,
  useRef,
  useState,
  type ReactNode,
} from "react";
import { SignInForm } from "@/app/[locale]/signin/SignInForm";
import { BrandLogo } from "@/components/BrandLogo";
import { Icon } from "@/components/Icon";
import { t, type Locale } from "@/lib/i18n";
import { loadPage } from "@/lib/navigate";
import { safeReturnTo } from "@/lib/returnTo";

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
        <Sheet locale={locale} request={request} onClose={() => setRequest(null)} />
      )}
    </OpenSignIn>
  );
}

type SheetProps = { locale: Locale; request: SignInRequest; onClose: () => void };

/** A native modal, so focus stays in it, Esc closes it and focus goes back to the link. */
function Sheet({ locale, request, onClose }: SheetProps) {
  const dialog = useRef<HTMLDialogElement>(null);
  const titleId = useId();
  useEffect(() => {
    // Rendered with the effect's component, so the ref is set.
    const element = dialog.current as HTMLDialogElement;
    // The link just tapped, or the page itself where a tap gives no focus (Safari).
    const opener = document.activeElement as HTMLElement;
    element.showModal();
    return () => {
      element.close();
      // By hand: React has taken the dialog out by now, so the browser no longer does it.
      opener.focus();
    };
  }, []);

  return (
    <dialog
      ref={dialog}
      className="signin-sheet"
      aria-labelledby={titleId}
      onCancel={(event) => {
        event.preventDefault();
        onClose();
      }}
    >
      <div className="signin-sheet-top">
        <BrandLogo />
        <button type="button" aria-label={t(locale, "signin.close")} onClick={onClose}>
          <Icon name="close" />
        </button>
      </div>
      <h2 id={titleId}>{request.title}</h2>
      <SignInForm
        locale={locale}
        onSignedIn={() => loadPage(safeReturnTo(request.returnTo, locale))}
        onBrowse={onClose}
      />
    </dialog>
  );
}
