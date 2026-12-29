// The provider pages' paths that slices f and c link between (ST-053; design §27.2, §33.2).

/** Home: the person's businesses and claims. */
export const PROVIDER_HOME_PATH = "/provider";

export const ONBOARDING_PATH = "/provider/onboarding";

export function claimPath(claimId: string): string {
  return `/provider/claims/${encodeURIComponent(claimId)}`;
}

/** Home's "Start verification": step 3 for a business the caller created (§30.1 item 7). */
export function verificationPath(businessId: string): string {
  const query = new URLSearchParams({ step: "relationship", business: businessId });
  return `${ONBOARDING_PATH}?${query}`;
}

/** SCR-WP-05, the business's branches (slice c1). */
export function branchesPath(businessId: string): string {
  return `/provider/b/${encodeURIComponent(businessId)}/branches`;
}

/** "Add branch": an owner's new draft branch (slice c1). */
export function newBranchPath(businessId: string): string {
  return `${branchesPath(businessId)}/new`;
}

/** SCR-WP-06, one branch's details, under the business it belongs to (security S-57). */
export function branchPath(businessId: string, branchId: string): string {
  return `${branchesPath(businessId)}/${encodeURIComponent(branchId)}`;
}

/** The branch page's location part, as the address's hash (ST-119 slice 5). */
export const BRANCH_LOCATION_ID = "branch-location";

/** SCR-WP-07, a branch's hours, holidays and special hours (slice d). */
export function branchHoursPath(businessId: string, branchId: string): string {
  return `${branchPath(businessId, branchId)}/hours`;
}

/** SCR-WP-08, a branch's live status (slice d). */
export function branchStatusPath(businessId: string, branchId: string): string {
  return `${branchPath(businessId, branchId)}/status`;
}

/** A branch's QR standee (ST-098). */
export function branchStandeePath(businessId: string, branchId: string): string {
  return `${branchPath(businessId, branchId)}/standee`;
}

/** SCR-WP-09, a branch's products and services (slice e1). */
export function catalogPath(businessId: string, branchId: string): string {
  return `${branchPath(businessId, branchId)}/catalog`;
}

/** SCR-WP-10's edit half (ST-053 slice e3a): the offer's id in the path only (S-93, S-102). */
export function offerEditPath(businessId: string, branchId: string, offerId: string): string {
  return `${catalogPath(businessId, branchId)}/${encodeURIComponent(offerId)}`;
}

/** SCR-WP-10 (ST-053 slice e2): nothing goes in its query (S-93). */
export function newOfferPath(businessId: string, branchId: string): string {
  return `${catalogPath(businessId, branchId)}/new`;
}
