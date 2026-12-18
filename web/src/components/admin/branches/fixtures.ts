import type { ContactItem, LocationItem } from "@/lib/branch-review-api";

// Test data for the branch checks (ST-051 slice 5), in the shapes of §26.3 and §31.

export function aLocation(change: Partial<LocationItem> = {}): LocationItem {
  return {
    branchId: "branch-1",
    branchName: "Jayanagar",
    businessId: "business-1",
    businessName: "Sri Lakshmi Stores",
    status: "PUBLISHED",
    locationType: "STOREFRONT",
    version: 7,
    reason: "MOVED_FAR",
    flaggedSince: "2026-12-16T06:30:00Z",
    current: {
      lat: 12.9250012,
      lon: 77.5938,
      addressText: "12 4th Block",
      localityName: "Jayanagar",
      pincode: "560011",
      source: "GEOCODED_ADDRESS",
    },
    proposed: {
      lat: 12.97161,
      lon: 77.59456,
      addressText: "5 MG Road",
      localityName: "Ashok Nagar",
      pincode: "560001",
      source: "OWNER_GPS",
      accuracyM: 12.4,
    },
    distanceMetres: 5160,
    recentChanges: [
      {
        occurredAt: "2026-12-16T06:30:00Z",
        source: "OWNER_GPS",
        movedMetres: 5160,
        reason: "MOVED_FAR",
        actorRole: "BRANCH_MANAGER",
      },
    ],
    changesIn30Days: 2,
    ...change,
  };
}

export function aContact(change: Partial<ContactItem> = {}): ContactItem {
  return {
    branchId: "branch-2",
    branchName: "Indiranagar",
    businessId: "business-2",
    businessName: "Ravi Hardware",
    status: "PUBLISHED",
    locationType: "STOREFRONT",
    version: 4,
    reason: "PHONE_CHANGE_LIMIT",
    flaggedSince: "2026-12-17T04:00:00Z",
    phones: ["+919800000004"],
    recentChanges: [
      { occurredAt: "2026-12-17T04:00:00Z", previousPhones: ["+919800000003"], actorRole: "NONE" },
    ],
    changesIn30Days: 4,
    ...change,
  };
}
