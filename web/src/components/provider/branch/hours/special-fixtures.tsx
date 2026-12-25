import type { ReactNode } from "react";
import { vi } from "vitest";
import type { CallGuard } from "@/lib/auth";
import type { SpecialHoursRow } from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import { aBusiness } from "../../fixtures";
import { ProviderLocaleProvider } from "../../ProviderLocale";
import { BusinessContext } from "../../useProviderBusiness";
import type { BranchWrites } from "../useBranchWrites";

// ST-053 slice d: what the holiday and special-hours tests share.

export const TODAY = "2026-12-21";

export const GUARD: CallGuard = { signal: new AbortController().signal, userId: "user-1" };

export function aSpecialRow(overrides: Partial<SpecialHoursRow> = {}): SpecialHoursRow {
  return {
    id: "special-1",
    dateFrom: "2026-12-25",
    dateTo: "2026-12-25",
    kind: "CLOSED",
    opensAt: null,
    closesAt: null,
    note: null,
    ...overrides,
  };
}

/** Writes that run each call at once under GUARD; `sending` as the test sets it. */
export function stubWrites(sending: string | null = null): BranchWrites {
  return { sending, run: (_, call) => call(GUARD) };
}

/** Writes that never run: as when another write is on its way, or the page went. */
export const droppedWrites: BranchWrites = {
  sending: null,
  run: () => Promise.resolve(null),
};

export const added = <T,>(value: T): BranchOutcome<T> => ({ status: "found", value });

export function inShell(node: ReactNode) {
  return (
    <ProviderLocaleProvider>
      <BusinessContext.Provider
        value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
      >
        {node}
      </BusinessContext.Provider>
    </ProviderLocaleProvider>
  );
}
