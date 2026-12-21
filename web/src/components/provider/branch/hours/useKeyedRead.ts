"use client";

import { useEffect, useState } from "react";
import type { CallGuard } from "@/lib/auth";
import type { BranchOutcome } from "@/lib/branches-api";
import { useProviderLocale } from "../../ProviderLocale";

// A read for this person and branch (ST-053 slice d; design §36.1; S-56, architect m6), as the
// branch page's: a reload keeps the page until the answer comes, another person or branch starts
// again, and an answer for the last one is dropped.

type Read<T> = { key: string; outcome: BranchOutcome<T> };

export function useKeyedRead<T>(
  branchId: string,
  reader: (branchId: string, guard: CallGuard) => Promise<BranchOutcome<T>>,
) {
  const { session } = useProviderLocale();
  const userId = session.user?.id ?? null;
  const key = `${userId}:${branchId}`;
  const [read, setRead] = useState<Read<T>>();
  const [reloads, setReloads] = useState(0);
  useEffect(() => {
    // Signed out: the shell shows the sign-in, and nothing is read for the last person.
    if (userId === null) return;
    const controller = new AbortController();
    void reader(branchId, { signal: controller.signal, userId }).then((outcome) => {
      if (!controller.signal.aborted) setRead({ key, outcome });
    });
    return () => controller.abort();
  }, [reader, branchId, userId, key, reloads]);
  return {
    read: read?.key === key ? read.outcome : null,
    reloads,
    reload: () => setReloads((count) => count + 1),
    replace: (value: T) => setRead({ key, outcome: { status: "found", value } }),
  };
}
