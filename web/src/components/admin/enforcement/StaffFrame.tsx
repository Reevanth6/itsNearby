"use client";

import Link from "next/link";
import { useEffect, useRef, useState, type ReactNode } from "react";
import type { Session } from "@/lib/auth";
import type { EnforcementRefusal, StaffReason } from "@/lib/enforcement-api";
import { signInHref } from "@/lib/returnTo";
import { when } from "../branches/format";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import {
  BUSINESS_COPY,
  FRAME_COPY,
  REASON_LABELS,
  REFUSAL_TEXT,
  RETRY_LABELS,
  labelOf,
} from "./labels";

// What the find, suspend and lock pages share (ST-081 slice 3).

type FrameProps = {
  session: Session;
  title: string;
  /** After "Sign in": what for. */
  guest: string;
  pagePath: string;
  children: ReactNode;
};

/** Nothing until the session is known, and "Sign in" for a guest, coming back to this page. */
export function StaffFrame({ session, title, guest, pagePath, children }: FrameProps) {
  if (session.status === "unknown") return <main aria-busy="true">Loading…</main>;
  if (session.status === "guest") {
    return (
      <main>
        <h1>{title}</h1>
        <p>
          <Link href={signInHref("en", pagePath)}>Sign in</Link> {guest}
        </p>
      </main>
    );
  }
  return <main>{children}</main>;
}

export function Refusal({
  refusal,
  pagePath,
  onRetry,
}: {
  refusal: EnforcementRefusal;
  pagePath: string;
  onRetry: () => void;
}) {
  return (
    <StaffRefusalNotice
      refusal={refusal}
      returnTo={pagePath}
      texts={REFUSAL_TEXT}
      retryLabels={RETRY_LABELS}
      onRetry={onRetry}
    />
  );
}

/** One line about the thing `id` is about; `count` tells two equal lines apart. */
type Said = { id: string; line: string; count: number };

/** What was last said about this page's subject, kept whatever becomes of the page's own read. */
export function useSaid(id: string) {
  const [said, setSaid] = useState<Said | null>(null);
  return {
    said: said?.id === id ? said : null,
    say: (line: string) => setSaid((last) => ({ id, line, count: (last?.count ?? 0) + 1 })),
  };
}

/** What a change came to: said each time, and given the keyboard, as its form is gone (§7). */
export function DoneLine({ said }: { said: Said | null }) {
  const element = useRef<HTMLParagraphElement>(null);
  const count = said?.count;
  useEffect(() => {
    if (count !== undefined) element.current?.focus();
  }, [count]);
  return (
    <p ref={element} role="status" tabIndex={-1}>
      {said?.line}
    </p>
  );
}

/** A page kept after its new read failed: what it shows may be old. */
export function StaleNotice({ isStale, onRetry }: { isStale: boolean; onRetry: () => void }) {
  if (!isStale) return null;
  return (
    <p role="alert">
      {FRAME_COPY.stale}{" "}
      <button type="button" onClick={onRetry}>
        {RETRY_LABELS.unavailable}
      </button>
    </p>
  );
}

/** Why it was suspended or locked, for whoever lifts it (OPS-01.3). */
export function Reason({ label, reason }: { label: string; reason: StaffReason }) {
  return (
    <p className="enforcement-reason">
      <strong>
        {label} {when(reason.at)}
      </strong>
      {": "}
      {reason.reasonCode === null
        ? BUSINESS_COPY.noReason
        : `${labelOf(REASON_LABELS, reason.reasonCode)}.`}
      {reason.note !== null && ` “${reason.note}”`}
    </p>
  );
}
