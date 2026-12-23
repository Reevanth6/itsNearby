"use client";

import { useEffect, useState } from "react";
import { getWithSession, useSession } from "@/lib/auth";
import { contactLinksOf, type ContactLinks } from "@/lib/contact-links";
import type { PublicBranch } from "@/lib/profile-api";

/**
 * - `waiting`: the session isn't known yet, the signed-in read is under way, or reading is off.
 * - `sign-in`: a guest, or a signed-in user the API still answers as one (consents missing:
 *   DEC-006).
 * - `failed`: the signed-in read failed; the page says so and offers `retry`, never a wrong action.
 */
export type BranchContacts =
  | { status: "waiting" }
  | { status: "sign-in" }
  | { status: "failed"; retry: () => void }
  | { status: "ready"; links: ContactLinks };

type ReadResult = Exclude<BranchContacts, { status: "failed" }> | { status: "failed" };
type SignedInRead = { userId: string; result: ReadResult };

/**
 * A branch's contacts for this visitor, read in the browser with the session and never on the
 * server (security review S-1: no server render or cache holds a contact). Read again when the user
 * changes; an answer for a user who has since signed out or changed is dropped. `isEnabled` false
 * reads nothing.
 */
export function useBranchContacts(branchId: string, isEnabled: boolean): BranchContacts {
  const session = useSession();
  const userId = session.status === "signed-in" ? session.user.id : null;
  const [read, setRead] = useState<SignedInRead | null>(null);
  const [attempt, setAttempt] = useState(0);

  useEffect(() => {
    if (userId === null || !isEnabled) return;
    let isCurrent = true;
    void readContacts(branchId).then((result) => {
      if (isCurrent) setRead({ userId, result });
    });
    return () => {
      isCurrent = false;
    };
  }, [branchId, userId, isEnabled, attempt]);

  if (session.status === "unknown") return { status: "waiting" };
  if (userId === null) return { status: "sign-in" };
  if (read?.userId !== userId) return { status: "waiting" };
  // A failure stays said while it is tried again, so its button keeps the focus.
  if (read.result.status !== "failed") return read.result;
  return { status: "failed", retry: () => setAttempt((count) => count + 1) };
}

async function readContacts(branchId: string): Promise<ReadResult> {
  try {
    // getWithSession throws an ApiError for any answer that isn't 2xx: an error lands in `failed`.
    const response = await getWithSession(`/v1/branches/${encodeURIComponent(branchId)}`);
    const branch = (await response.json()) as PublicBranch;
    if (branch.contactAccess !== "AVAILABLE") return { status: "sign-in" };
    return { status: "ready", links: contactLinksOf(branch) };
  } catch {
    return { status: "failed" };
  }
}
