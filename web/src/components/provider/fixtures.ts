import type { BranchSummary, ClaimDraft, MyBusiness, ProviderBusiness } from "@/lib/provider-api";

// Test data for the provider dashboard (ST-053 slice b): an owner's verified, open business.

export function aBusiness(overrides: Partial<ProviderBusiness> = {}): ProviderBusiness {
  return {
    id: "business-1",
    displayName: "Meera Tailors",
    displayNameKn: null,
    primaryCategoryId: "category-1",
    categoryIds: ["category-1"],
    description: "Blouses and alterations",
    website: null,
    verificationStatus: "VERIFIED",
    publicationStatus: "PUBLISHED",
    managementStatus: "MANAGED",
    operationalStatus: "ACTIVE",
    operationalReasonCode: null,
    reopensOn: null,
    branchCount: 2,
    publishedBranchCount: 2,
    roles: ["OWNER"],
    permissions: ["business.profile.edit", "branch.create"],
    version: 4,
    ...overrides,
  };
}

/** What the owner wrote while their claim was checked (DEC-105). */
export function aClaimDraft(overrides: Partial<ClaimDraft> = {}): ClaimDraft {
  return {
    claimId: "claim-1",
    displayName: "Meera Boutique",
    description: "Blouses, alterations and pickup",
    website: null,
    keptAt: "2026-12-28T05:40:00Z",
    ...overrides,
  };
}

export function aMyBusiness(overrides: Partial<MyBusiness> = {}): MyBusiness {
  return {
    id: "business-1",
    name: "Meera Tailors",
    nameKn: null,
    roles: ["OWNER"],
    verificationStatus: "VERIFIED",
    publicationStatus: "PUBLISHED",
    managementStatus: "MANAGED",
    operationalStatus: "ACTIVE",
    branchCount: 2,
    ...overrides,
  };
}

export function aBranch(overrides: Partial<BranchSummary> = {}): BranchSummary {
  return {
    id: "branch-1",
    name: "Jayanagar",
    nameKn: null,
    status: "PUBLISHED",
    locationType: "STOREFRONT",
    localityName: "Jayanagar",
    version: 3,
    publishBlockers: [],
    hasHours: true,
    locationReview: null,
    liveStatus: null,
    ...overrides,
  };
}
