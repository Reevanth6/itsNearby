"use client";

import { useCallback, useEffect, useRef, useState } from "react";
import { finishSignOut, useSession } from "@/lib/auth";
import { t, type CopyKey, type Locale } from "@/lib/i18n";
import { dismissSignOutNote, useSignOutNote, type SignOutNote } from "@/lib/sign-out-note";

/** Long enough to see and hear that something was tried: offline, the answer is there at once. */
const SHORTEST_TRY_MS = 600;

const TEXTS: Readonly<Record<SignOutNote, CopyKey>> = {
  this: "nav.signOut.unfinished",
  all: "nav.signOut.unfinishedAll",
  others: "nav.signOut.others",
};

/**
 * Under the header, after a sign-out our server hasn't confirmed (DEC-097): the session could still
 * be used from this browser, or on the other devices. It is asked again when the connection
 * returns, or on the button; the next page load asks too, whatever this page does.
 */
export function SignOutNotice({ locale }: { locale: Locale }) {
  const { status } = useSession();
  // Begun afresh by a sign-in: what was told before says nothing about the next sign-out.
  return status === "unknown" ? null : <Notice key={status} locale={locale} />;
}

function Notice({ locale }: { locale: Locale }) {
  const note = useSignOutNote();
  const [lastNote, setLastNote] = useState<SignOutNote | null>(null);
  const [asked, setAsked] = useState<"notYet" | "now" | "before">("notYet");
  const text = useRef<HTMLParagraphElement>(null);
  const button = useRef<HTMLButtonElement | null>(null);
  const hadFocus = useRef(false);
  const timer = useRef<ReturnType<typeof setTimeout>>(undefined);
  const isPending = note === "this" || note === "all";
  if (note !== null && note !== lastNote) setLastNote(note);

  // React calls it with null just before the button goes, while it still has the focus.
  const onButton = useCallback((next: HTMLButtonElement | null) => {
    hadFocus.current = next === null && document.activeElement === button.current;
    button.current = next;
  }, []);

  useEffect(() => {
    if (!isPending) {
      // The button took the focus with it: it moves to what is said instead.
      if (hadFocus.current) text.current?.focus({ preventScroll: true });
      return;
    }
    const onOnline = () => void finishSignOut();
    window.addEventListener("online", onOnline);
    return () => window.removeEventListener("online", onOnline);
  }, [isPending]);

  useEffect(() => () => clearTimeout(timer.current), []);

  async function askAgain(): Promise<void> {
    if (asked === "now") return;
    setAsked("now");
    const shortest = new Promise((resolve) => {
      timer.current = setTimeout(resolve, SHORTEST_TRY_MS);
    });
    await Promise.all([finishSignOut(), shortest]);
    setAsked("before");
  }

  // Nothing waited while this page showed, or the person has read of the other devices.
  if (note === null && (lastNote === null || lastNote === "others")) return null;
  return (
    <div className="notice">
      {note !== null && (
        <p role="alert" ref={isPending ? undefined : text} tabIndex={-1}>
          {t(locale, TEXTS[note])}
        </p>
      )}
      {isPending && (
        <button
          key="again"
          ref={onButton}
          type="button"
          aria-disabled={asked === "now"}
          onClick={() => void askAgain()}
        >
          {t(locale, "nav.signOut.retry")}
        </button>
      )}
      {note === "others" && (
        <button key="ok" type="button" onClick={dismissSignOutNote}>
          {t(locale, "nav.signOut.ok")}
        </button>
      )}
      <p role="status" ref={note === null ? text : undefined} tabIndex={-1}>
        {note === null &&
          t(locale, lastNote === "all" ? "nav.signOut.finishedAll" : "nav.signOut.finished")}
        {isPending && asked === "now" && t(locale, "nav.signOut.retrying")}
        {isPending && asked === "before" && t(locale, "nav.signOut.retryFailed")}
      </p>
    </div>
  );
}
