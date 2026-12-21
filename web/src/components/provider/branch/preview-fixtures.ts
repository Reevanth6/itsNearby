// ST-053 slice c2: the preview read's answers (API-21.1's public body) as the tests start from.

/** API-21.1's body for a shop, with fields the preview doesn't show. */
export function aPublicBody(overrides: Record<string, unknown> = {}): Record<string, unknown> {
  return {
    id: "branch-1",
    businessId: "business-1",
    slug: "meera-tailors-jayanagar",
    name: "Jayanagar",
    nameKn: null,
    businessName: "Meera Tailors",
    businessNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್",
    description: "Blouses and alterations",
    categories: [{ id: "c", name: "Tailor", nameKn: null }],
    locationType: "STOREFRONT",
    publicLocation: { lat: 12.93, lon: 77.58, addressText: "12, 4th Block", isApproximate: true },
    contacts: [{ kind: "PHONE", value: "+919876543210", isPrimary: true }],
    contactAccess: "AVAILABLE",
    directionsAvailable: true,
    hours: {
      regular: [{ scheduleKind: "OPEN", dayOfWeek: 1, opensAt: "09:00", closesAt: "18:00" }],
      special: [
        {
          dateFrom: "2026-12-25",
          dateTo: "2026-12-25",
          kind: "CLOSED",
          opensAt: null,
          closesAt: null,
          note: null,
        },
      ],
      openNow: true,
      nextChange: { at: "2026-12-21T12:30:00Z", isOpenAfter: false },
    },
    liveStatus: {
      status: "AVAILABLE",
      isCurrent: true,
      setAt: "2026-12-21T08:00:00Z",
      expiresAt: "2026-12-21T12:00:00Z",
    },
    isVerifiedProvider: false,
    managementStatus: "MANAGED",
    operationalStatus: "OPERATIONAL",
    ratingSummary: { avg: null, count: 0, histogram: [] },
    media: [],
    offersPreview: [],
    lastUpdatedAt: "2026-12-21T08:00:00Z",
    ...overrides,
  };
}

/** A service-area branch's body: its localities and radius, no point and no address. */
export function aServiceAreaBody(): Record<string, unknown> {
  const body = aPublicBody({
    locationType: "SERVICE_AREA_ONLY",
    serviceArea: {
      summary: "Koramangala, about 5 km",
      localityNames: ["Koramangala"],
      approxRadiusKm: 5,
    },
  });
  Reflect.deleteProperty(body, "publicLocation");
  return body;
}
