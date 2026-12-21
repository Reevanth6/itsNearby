"use client";

import { useEffect, useState } from "react";
import type { Locale } from "@/lib/i18n";
import { readBusinessBranches, type BranchSummary, type ProviderOutcome } from "@/lib/provider-api";

// API-40.6b for the overview, the branch list and the branch switcher (ST-053 slices b, c1), read
// again for another business or language. The shell unmounts its page at a sign-out or another
// sign-in, which drops an answer still on its way. The list holds no address and no point.

export function useBusinessBranches(businessId: string, locale: Locale) {
  const [read, setRead] = useState<ProviderOutcome<BranchSummary[]> | null>(null);
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    setRead(null);
    let isCurrent = true;
    void readBusinessBranches(businessId, locale).then((next) => {
      if (isCurrent) setRead(next);
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId, locale, reloads]);
  return { read, reload: () => setReloads((count) => count + 1) };
}
