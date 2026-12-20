// The provider pages' paths that slice f links between (ST-053 slice f; design §27.2).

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
