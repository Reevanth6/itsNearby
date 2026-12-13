"use client";

import { useEffect, useState } from "react";
import { getWithSession, useSession } from "@/lib/auth";
import { contactLinksOf, type ContactLinks } from "@/lib/contact-links";
import type { PublicBranch } from "@/lib/profile-api";

/**
 * - `waiting`: the session isn't known yet, the signed-in read is under way, or reading is off.
 * - `sign-in`: a guest, or a signed-in user the API still answers as one (consents missing:
 *   DEC-006).
 * - `failed`: the signed-in read failed; the page offers nothing rather than a wrong action.
 */
export type BranchContacts =
  | { status: "waiting" }
  | { status: "sign-in" }
  | { status: "failed" }
  | { status: "ready"; links: ContactLinks };

type SignedInRead = { userId: string; result: BranchContacts };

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

  useEffect(() => {
    if (userId === null || !isEnabled) return;
    let isCurrent = true;
    void readContacts(branchId).then((result) => {
      if (isCurrent) setRead({ userId, result });
    });
    return () => {
      isCurrent = false;
    };
  }, [branchId, userId, isEnabled]);

  if (session.status === "unknown") return { status: "waiting" };
  if (userId === null) return { status: "sign-in" };
  return read?.userId === userId ? read.result : { status: "waiting" };
}

async function readContacts(branchId: string): Promise<BranchContacts> {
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
