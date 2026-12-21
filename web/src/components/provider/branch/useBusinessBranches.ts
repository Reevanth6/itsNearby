"use client";

import { useEffect, useState } from "react";
import type { Locale } from "@/lib/i18n";
import { readBusinessBranches, type BranchSummary, type ProviderOutcome } from "@/lib/provider-api";

// API-40.6b for the overview, the branch list and a branch's page (ST-053 slices b, c1, c2), read
// again for another business or language. A reload of the same list keeps the last answer shown
// until the next comes (the checklist after a save, architect m2); another business or language
// starts again. The shell unmounts its page at a sign-out or another sign-in, which drops an
// answer still on its way. The list holds no address and no point.

/** `revision` reads the list again when it changes (a branch's version after a save). */
export function useBusinessBranches(businessId: string, locale: Locale, revision = 0) {
  const key = `${businessId}:${locale}`;
  const [read, setRead] = useState<{ key: string; outcome: ProviderOutcome<BranchSummary[]> }>();
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    let isCurrent = true;
    void readBusinessBranches(businessId, locale).then((outcome) => {
      if (isCurrent) setRead({ key, outcome });
    });
    return () => {
      isCurrent = false;
    };
  }, [businessId, locale, key, reloads, revision]);
  return {
    read: read?.key === key ? read.outcome : null,
    reload: () => setReloads((count) => count + 1),
  };
}
