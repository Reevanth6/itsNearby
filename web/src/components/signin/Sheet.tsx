"use client";

import { useEffect, useId, useRef, type ReactNode } from "react";
import { BrandLogo } from "@/components/BrandLogo";
import { Icon } from "@/components/Icon";

type SheetProps = {
  title: string;
  closeLabel: string;
  onClose: () => void;
  /** Finds what takes the focus when the opener has gone. The same function at each render. */
  insteadOfOpener?: () => HTMLElement | null;
  children: ReactNode;
};

/**
 * A sheet over the page: sign-in (ST-097d), or a code for one thing (ST-115). A native modal, so
 * focus stays in it, Esc closes it and focus goes back to what opened it, or to what the caller
 * names when that is gone.
 */
export function Sheet({ title, closeLabel, onClose, insteadOfOpener, children }: SheetProps) {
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
      (opener.isConnected ? opener : insteadOfOpener?.())?.focus();
    };
  }, [insteadOfOpener]);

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
        <button type="button" aria-label={closeLabel} onClick={onClose}>
          <Icon name="close" />
        </button>
      </div>
      <h2 id={titleId}>{title}</h2>
      {children}
    </dialog>
  );
}
