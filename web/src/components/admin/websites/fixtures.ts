import type { WebsiteItem } from "@/lib/business-website-api";

// A waiting website as the API answers it (ST-121 design §5), for the console's tests.

export function aWebsite(overrides: Partial<WebsiteItem> = {}): WebsiteItem {
  return {
    businessId: "business-1",
    displayName: "Meera Tailoring Works",
    displayNameKn: null,
    current: null,
    pending: { url: "https://meera.example.in/shop", host: "meera.example.in" },
    requestedAt: "2026-12-29T04:30:00.123456+00:00",
    verificationStatus: "VERIFIED",
    operationalStatus: "ACTIVE",
    branchCount: 2,
    categories: ["Tailoring"],
    localities: ["Koramangala"],
    ...overrides,
  };
}
