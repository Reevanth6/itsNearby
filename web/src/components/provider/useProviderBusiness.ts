"use client";

import { createContext, useContext, useEffect, useRef, useState } from "react";
import { onStateRefusal } from "@/lib/auth";
import {
  readBusiness,
  readMyBusinesses,
  type MyBusiness,
  type ProviderBusiness,
  type ProviderOutcome,
} from "@/lib/provider-api";

// One business's pages share one read of it (ST-053 slice b; design §17.3): the shell reads it and
// the caller's other businesses, for the switcher; a page that saves replaces it. Every read is
// keyed on the business and the person, so a late answer after a switch or a sign-out is dropped
// (architect §18 F7, CS-41).

export type BusinessState = {
  business: ProviderBusiness;
  /** After a save: the API's answer, so the next save names its version. */
  replace: (next: ProviderBusiness) => void;
  reload: () => void;
  /**
   * Reads it again and keeps the page meanwhile: after a branch is published, hidden or archived,
   * which can change the business's own state (BUG-027).
   */
  refresh: () => void;
};

export const BusinessContext = createContext<BusinessState | null>(null);

/** The business the page is about; only inside the shell, once it is read. */
export function useBusiness(): BusinessState {
  const state = useContext(BusinessContext);
  if (state === null) throw new Error("useBusiness outside the provider shell");
  return state;
}

export type ShellReads = {
  business: ProviderOutcome<ProviderBusiness> | null;
  businesses: MyBusiness[];
  replace: (next: ProviderBusiness) => void;
  reload: () => void;
  refresh: () => void;
};

const nothing = () => {};

/** The business and the switcher's list, read again for another business or person. */
export function useShellReads(businessId: string, userId: string | null): ShellReads {
  const [business, setBusiness] = useState<ProviderOutcome<ProviderBusiness> | null>(null);
  const [businesses, setBusinesses] = useState<MyBusiness[]>([]);
  const [reloads, setReloads] = useState(0);
  const readQuietly = useRef(nothing);
  // Counts the quiet reads and the saves: a read that a later one of either overtook is dropped.
  const newest = useRef(0);

  useEffect(() => {
    setBusiness(null);
    // Signed out: nothing read for the last person stays in the page (security S-11).
    if (userId === null) {
      setBusinesses([]);
      return;
    }
    let isCurrent = true;
    void readBusiness(businessId).then((next) => {
      if (isCurrent) setBusiness(next);
    });
    void readMyBusinesses().then((next) => {
      // The switcher is a convenience: without the list, the page still shows this business.
      if (isCurrent) setBusinesses(next.status === "found" ? next.value : []);
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId, userId, reloads]);

  // A change refused for its state: staff may have suspended the business since it was read. Read
  // quietly, so the page and what was typed stay; the shell then says why, and the forms are off.
  useEffect(() => {
    if (userId === null) return;
    let isCurrent = true;
    readQuietly.current = () => {
      const own = ++newest.current;
      void readBusiness(businessId).then((next) => {
        const isNewest = isCurrent && own === newest.current;
        if (isNewest && next.status === "found") setBusiness(next);
      });
    };
    const stop = onStateRefusal((path) => {
      // A change of a business's own, not a staff one or an account's.
      if (path.startsWith("/v1/provider/")) readQuietly.current();
    });
    return () => {
      isCurrent = false;
      readQuietly.current = nothing;
      stop();
    };
  }, [businessId, userId]);

  return {
    business,
    businesses,
    replace: (next) => {
      newest.current++;
      setBusiness({ status: "found", value: next });
    },
    reload: () => setReloads((count) => count + 1),
    refresh: () => readQuietly.current(),
  };
}
