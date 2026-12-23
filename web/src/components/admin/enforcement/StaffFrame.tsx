"use client";

import Link from "next/link";
import { useEffect, useRef, type ReactNode } from "react";
import type { Session } from "@/lib/auth";
import type { EnforcementRefusal, StaffReason } from "@/lib/enforcement-api";
import { signInHref } from "@/lib/returnTo";
import { when } from "../branches/format";
import { StaffRefusalNotice } from "../StaffRefusalNotice";
import { BUSINESS_COPY, REASON_LABELS, REFUSAL_TEXT, RETRY_LABELS, labelOf } from "./labels";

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

/** What a change came to: said, and given the keyboard, as its form is gone (design §7). */
export function DoneLine({ line }: { line: string | null }) {
  const element = useRef<HTMLParagraphElement>(null);
  useEffect(() => {
    if (line !== null) element.current?.focus();
  }, [line]);
  return (
    <p ref={element} role="status" tabIndex={-1}>
      {line}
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
