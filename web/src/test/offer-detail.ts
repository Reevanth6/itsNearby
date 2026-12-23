import type { OfferCategory } from "@/lib/offer-category";
import { offerDetailOf, type OfferDetail } from "@/lib/offer-detail";
import { branchId } from "@/test/profile";
import { apiOffer } from "@/test/public-offers";

// ST-066 s2: API-21.3's answer, and the category it is in.
export const offerId = "0193b000-0000-7000-8000-00000000f001";

export const apiOfferDetail = (overrides: Record<string, unknown> = {}) => ({
  ...apiOffer({ id: offerId, slug: "ceiling-fan" }),
  description: "Quiet and strong.",
  descriptionKn: null,
  attributes: { fabric: "COTTON_SILK", sweep: 1200, remote: true },
  batches: [],
  branch: {
    id: branchId,
    name: "Sharma Hardware",
    slug: "sharma-hardware",
    locationType: "STOREFRONT",
    localityName: "Jayanagar",
    isVerifiedProvider: true,
  },
  ...overrides,
});

export const offerDetail = (overrides: Record<string, unknown> = {}): OfferDetail =>
  offerDetailOf(apiOfferDetail(overrides))!;

const shared = { unit: null, isRequired: false, isIdentity: false, choices: [] };
export const fanCategory: OfferCategory = {
  id: "category-1",
  name: "Fans",
  kind: "PRODUCT",
  path: ["Home appliances", "Fans"],
  rules: {
    allowedPriceTypes: ["FIXED"],
    isStockTracked: true,
    areBatchesAllowed: false,
    isDirectoryOnly: false,
    isRestricted: false,
  },
  attributes: [
    { ...shared, key: "sweep", kind: "UNIT_NUMBER", label: "Sweep", unit: "mm" },
    {
      ...shared,
      key: "fabric",
      kind: "ENUM",
      label: "Fabric",
      choices: [
        { value: "COTTON_SILK", label: "Cotton silk" },
        { value: "LINEN", label: null },
      ],
    },
    { ...shared, key: "remote", kind: "BOOLEAN", label: "Remote" },
    { ...shared, key: "finish", kind: "TEXT", label: "Finish" },
  ],
  skipped: 0,
};
