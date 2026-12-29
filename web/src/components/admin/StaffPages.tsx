"use client";

import { Fragment, useState, type ReactNode } from "react";
import { useSession } from "@/lib/auth";

/**
 * The staff's pages begin anew once a person has signed out, here or in another tab (BUG-063): what
 * was read or typed for them, a case or a decision, isn't kept for the next (as S-11 for owners). A
 * page load that finds its session keeps what was typed meanwhile.
 */
export function StaffPages({ children }: { children: ReactNode }) {
  const userId = useSession().user?.id ?? null;
  const [lastUserId, setLastUserId] = useState(userId);
  const [timesLeft, setTimesLeft] = useState(0);
  if (userId !== lastUserId) {
    setLastUserId(userId);
    if (lastUserId !== null) setTimesLeft(timesLeft + 1);
  }
  return <Fragment key={timesLeft}>{children}</Fragment>;
}
