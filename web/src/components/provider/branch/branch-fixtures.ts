import type { ProviderBranch } from "@/lib/branches-api";

// ST-053 slice c1: an API-40.7 branch as the tests start from: a shop with its location.

export function aProviderBranch(overrides: Partial<ProviderBranch> = {}): ProviderBranch {
  return {
    id: "branch-1",
    businessId: "business-1",
    name: "Jayanagar",
    nameKn: null,
    locationType: "STOREFRONT",
    status: "DRAFT",
    publicLocation: { lat: 12.93, lon: 77.58, addressText: "12, 4th Block" },
    localityId: "loc-1",
    locality: { id: "loc-1", name: "Jayanagar", nameKn: "ಜಯನಗರ" },
    pincode: "560011",
    locationSource: "GEOCODED_ADDRESS",
    locationAccuracyM: null,
    isLocationApproximate: true,
    locationReview: null,
    privateAddress: null,
    version: 3,
    ...overrides,
  };
}
