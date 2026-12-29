import type { StaffWebsite, WebsiteItem } from "@/lib/business-website-api";

// Websites as the API answers staff (ST-121 design §5; API-90.26), for the console's tests.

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

/** The website of a business on its staff page: one that customers see, and nothing else. */
export function aStaffWebsite(overrides: Partial<StaffWebsite> = {}): StaffWebsite {
  return {
    current: { url: "https://meera.example.in/shop", host: "meera.example.in" },
    previous: null,
    isWaiting: false,
    ...overrides,
  };
}
