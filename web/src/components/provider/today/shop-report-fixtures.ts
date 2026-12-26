import type { ShopReport } from "@/lib/shop-reports-api";

/** What customers say of a shop's phone number (ST-071). */
export const aShopReport = (overrides: Partial<ShopReport> = {}): ShopReport => ({
  id: "report-1",
  branchId: "branch-1",
  offer: null,
  reason: "WRONG_PHONE",
  people: 2,
  lastReportedOn: "2026-12-25",
  answerBy: "2026-12-28T06:30:00Z",
  currentPhone: "+919845012340",
  version: 3,
  ...overrides,
});
