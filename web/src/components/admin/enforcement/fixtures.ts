import type { StaffBranch, StaffBusiness, StaffUser } from "@/lib/enforcement-api";

// A business and a person as the API answers staff (ST-081; API-90.15, API-90.26), for the tests.

export function aStaffBranch(overrides: Partial<StaffBranch> = {}): StaffBranch {
  return {
    id: "branch-1",
    name: "Meera Tailoring Koramangala",
    status: "PUBLISHED",
    locationType: "STOREFRONT",
    localityName: "Koramangala",
    version: 4,
    openFlags: [],
    suspension: null,
    ...overrides,
  };
}

export function aStaffBusiness(overrides: Partial<StaffBusiness> = {}): StaffBusiness {
  return {
    id: "business-1",
    name: "Meera Tailoring",
    previousNames: null,
    statuses: {
      verification: "VERIFIED",
      publication: "PUBLISHED",
      operational: "ACTIVE",
      management: "MANAGED",
      isArchived: false,
    },
    suspension: null,
    hasRenameWaiting: false,
    website: { current: null, previous: null, isWaiting: false },
    version: 7,
    people: [
      {
        userId: "user-9",
        maskedPhone: "+91XXXXXX3210",
        accountStatus: "ACTIVE",
        isOwner: true,
        isCreator: true,
      },
    ],
    branches: [aStaffBranch()],
    history: [],
    ...overrides,
  };
}

/** The same business once suspended for fraud. */
export function aSuspendedBusiness(): StaffBusiness {
  const business = aStaffBusiness({ version: 8 });
  return {
    ...business,
    statuses: { ...business.statuses, operational: "SUSPENDED" },
    suspension: {
      reasonCode: "FRAUD",
      note: "Two callers never got what they paid for.",
      at: "2026-12-23T06:00:00Z",
    },
  };
}

export function aStaffUser(overrides: Partial<StaffUser> = {}): StaffUser {
  return {
    id: "user-9",
    maskedPhone: "+91XXXXXX3210",
    status: "ACTIVE",
    isStaff: false,
    createdAt: "2026-11-01T06:00:00Z",
    lock: null,
    businesses: [
      {
        id: "business-1",
        name: "Meera Tailoring",
        operationalStatus: "ACTIVE",
        roles: ["OWNER"],
        isCreator: true,
        claimStatus: "APPROVED",
        isOwnerRoleMissing: false,
      },
    ],
    ...overrides,
  };
}
