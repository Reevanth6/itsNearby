import type { PublicBranch } from "@/lib/profile-api";

// ST-042: guest answers of API-21.1 for the profile tests. 2026-12-14 is a Monday.

export const branchId = "0193b000-0000-7000-8000-0000000000aa";

/** A storefront open 09:00-18:00 every day, with a public address and point. */
export function storefront(overrides: Partial<PublicBranch> = {}): PublicBranch {
  return {
    id: branchId,
    businessId: "0193b000-0000-7000-8000-0000000000bb",
    slug: "sharma-hardware",
    name: "Sharma Hardware",
    nameKn: "ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್",
    businessName: "Sharma Hardware",
    businessNameKn: null,
    description: "Pipes, taps and fittings.",
    categories: [{ id: "c-1", name: "Hardware shop", nameKn: "ಹಾರ್ಡ್‌ವೇರ್ ಅಂಗಡಿ" }],
    locationType: "STOREFRONT",
    publicLocation: { lat: 12.9254, lon: 77.5936, addressText: "12, 4th Main, Jayanagar" },
    contacts: [],
    contactAccess: "SIGN_IN_REQUIRED",
    directionsAvailable: true,
    hours: {
      regular: [1, 2, 3, 4, 5, 6, 7].map((dayOfWeek) => ({
        scheduleKind: "OPENING",
        dayOfWeek,
        opensAt: "09:00",
        closesAt: "18:00",
      })),
      special: [],
      openNow: true,
      nextChange: { at: "2026-12-14T18:00:00+05:30", isOpenAfter: false },
    },
    isVerifiedProvider: true,
    managementStatus: "MANAGED",
    operationalStatus: "OPERATIONAL",
    lastUpdatedAt: "2026-12-10T08:00:00Z",
    offersPreview: [],
    ...overrides,
  };
}

/** A service-area plumber: localities and a radius only, never a point or an address (LOC-05). */
export function serviceArea(overrides: Partial<PublicBranch> = {}): PublicBranch {
  // No point or address of its own; a test may still pass one, as a wrongly built answer would.
  const base: PublicBranch = { ...storefront(), publicLocation: undefined };
  delete base.publicLocation;
  return {
    ...base,
    slug: "ravi-plumbing",
    name: "Ravi Plumbing",
    nameKn: null,
    businessName: "Ravi Plumbing Services",
    locationType: "SERVICE_AREA_ONLY",
    serviceArea: {
      summary: "Jayanagar, JP Nagar, BTM Layout…",
      localityNames: ["Jayanagar", "JP Nagar", "BTM Layout", "Banashankari"],
      approxRadiusKm: 6,
    },
    directionsAvailable: false,
    ...overrides,
  };
}
