import type { RenameItem } from "@/lib/business-rename-api";

// A waiting rename as the API answers it (ST-053 slice b0b, §21.3), for the console's tests.

export function aRename(overrides: Partial<RenameItem> = {}): RenameItem {
  return {
    businessId: "business-1",
    current: { displayName: "Meera Tailoring Works", displayNameKn: null },
    pending: { displayName: "Meera Couture", displayNameKn: "ಮೀರಾ ಕುಟೂರ್" },
    requestedAt: "2026-12-19T04:30:00.123456+00:00",
    verificationStatus: "VERIFIED",
    branchCount: 2,
    categories: ["Tailoring"],
    localities: ["Koramangala"],
    previous: null,
    ...overrides,
  };
}
