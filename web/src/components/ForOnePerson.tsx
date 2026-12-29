"use client";

import { Fragment, useState, type ReactNode } from "react";
import { useSession } from "@/lib/auth";

/**
 * What is in it begins anew once a person has signed out, here or in another tab: what was read or
 * typed for them isn't kept for the next. Round the staff's pages (BUG-063, as S-11 for owners), a
 * complaint and a report (BUG-052). What a guest typed stays when they sign in, and when a page
 * load finds its session. A customer page that uses it is one of `isWritingPage`.
 */
export function ForOnePerson({ children }: { children: ReactNode }) {
  const userId = useSession().user?.id ?? null;
  const [lastUserId, setLastUserId] = useState(userId);
  const [signOuts, setSignOuts] = useState(0);
  if (userId !== lastUserId) {
    setLastUserId(userId);
    if (lastUserId !== null) setSignOuts(signOuts + 1);
  }
  return <Fragment key={signOuts}>{children}</Fragment>;
}
