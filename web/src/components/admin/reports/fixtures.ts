import type { ReportCase, ReportSummary } from "@/lib/report-admin-api";

/** A phone number three people say is wrong, and the shop that it is right (ST-071). */
export const aReportSummary = (overrides: Partial<ReportSummary> = {}): ReportSummary => ({
  id: "case-1",
  businessName: "Ravi Electricals",
  localityName: "Koramangala",
  offer: null,
  reason: "WRONG_PHONE",
  people: 3,
  why: "PEOPLE_DISAGREE",
  staffFrom: "2026-12-24T06:30:00Z",
  dueAt: "2026-12-27T06:30:00Z",
  isOverdue: false,
  outcome: null,
  closedAt: null,
  version: 4,
  ...overrides,
});

export const aReportCase = (
  overrides: Partial<ReportCase> = {},
  summary: Partial<ReportSummary> = {},
): ReportCase => ({
  summary: aReportSummary(summary),
  businessId: "business-1",
  branchId: "0193b000-0000-7000-8000-0000000000aa",
  now: {
    name: "Koramangala",
    locationType: "STOREFRONT",
    localityName: "Koramangala",
    address: "12, 5th Block",
    phone: "+919845012340",
    operationalStatus: "ACTIVE",
  },
  shopAnswer: "RIGHT",
  shopAnsweredAt: "2026-12-24T06:30:00Z",
  canAskShop: true,
  texts: [
    { at: "2026-12-24T05:00:00Z", details: "It should be 98450 12345" },
    { at: "2026-12-23T05:00:00Z", details: null },
  ],
  history: [
    { kind: "SHOP_ASKED", code: null, note: null, at: "2026-12-22T05:00:00Z" },
    { kind: "SHOP_ANSWERED", code: "RIGHT", note: null, at: "2026-12-24T06:30:00Z" },
  ],
  ...overrides,
});
