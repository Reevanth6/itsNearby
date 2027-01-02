// The web's pages by their templates (ST-088 design §3): a fault names its page by one of these,
// never by its address, which can name a shop or hold what someone searched for. A test compares
// the list with src/app; the API holds the same one (ClientErrorRules.Pages).

export const PAGES = [
  "/admin",
  "/admin/authenticator",
  "/admin/branches",
  "/admin/branches/contacts/[branchId]",
  "/admin/branches/locations/[branchId]",
  "/admin/business-renames",
  "/admin/business-renames/[businessId]",
  "/admin/business-websites",
  "/admin/business-websites/[businessId]",
  "/admin/businesses",
  "/admin/businesses/[businessId]",
  "/admin/grievances",
  "/admin/grievances/[grievanceId]",
  "/admin/reports",
  "/admin/reports/[caseId]",
  "/admin/users",
  "/admin/users/[userId]",
  "/admin/verification",
  "/admin/verification/[caseId]",
  "/admin/zero-results",
  "/provider",
  "/provider/b/[businessId]",
  "/provider/b/[businessId]/branches",
  "/provider/b/[businessId]/branches/[branchId]",
  "/provider/b/[businessId]/branches/[branchId]/catalog",
  "/provider/b/[businessId]/branches/[branchId]/catalog/[offerId]",
  "/provider/b/[businessId]/branches/[branchId]/catalog/new",
  "/provider/b/[businessId]/branches/[branchId]/hours",
  "/provider/b/[businessId]/branches/[branchId]/standee",
  "/provider/b/[businessId]/branches/[branchId]/status",
  "/provider/b/[businessId]/branches/new",
  "/provider/b/[businessId]/profile",
  "/provider/claims/[claimId]",
  "/provider/onboarding",
  "/[locale]",
  "/[locale]/account",
  "/[locale]/account/deleted",
  "/[locale]/b/[branchPath]",
  "/[locale]/b/[branchPath]/o/[offerPath]",
  "/[locale]/b/[branchPath]/o/[offerPath]/report",
  "/[locale]/b/[branchPath]/offers",
  "/[locale]/b/[branchPath]/report",
  "/[locale]/c/[categorySlug]",
  "/[locale]/c/[categorySlug]/[localitySlug]",
  "/[locale]/categories",
  "/[locale]/for-business",
  "/[locale]/grievance",
  "/[locale]/legal/about",
  "/[locale]/legal/grievance-officer",
  "/[locale]/legal/how-results-are-ordered",
  "/[locale]/legal/privacy",
  "/[locale]/legal/terms",
  "/[locale]/legal/verified-business",
  "/[locale]/search",
  "/[locale]/signin",
] as const;

export const UNKNOWN_PAGE = "unknown";

const segmentsOf = (path: string) => path.split("/").filter((segment) => segment !== "");
const isParameter = (segment: string) => segment.startsWith("[");
const parametersIn = (page: string) => segmentsOf(page).filter(isParameter).length;

/** The template of an address's page: the one with fewest parameters, as Next.js chooses. */
export function pageOf(pathname: string): string {
  const segments = segmentsOf(pathname);
  const matches = PAGES.filter((page) => {
    const parts = segmentsOf(page);
    return (
      parts.length === segments.length &&
      parts.every((part, at) =>
        part === "[locale]"
          ? segments[at] === "en" || segments[at] === "kn"
          : isParameter(part) || part === segments[at],
      )
    );
  });
  return matches.sort((a, b) => parametersIn(a) - parametersIn(b))[0] ?? UNKNOWN_PAGE;
}

/** Where the way out of a failed page leads: the home of its part of the site. */
export function homeOf(pathname: string): "/admin" | "/provider" | "/en" | "/kn" {
  const homes = ["/admin", "/provider", "/kn"] as const;
  return homes.find((home) => pathname === home || pathname.startsWith(`${home}/`)) ?? "/en";
}

/**
 * What a person may have written in an address: its query, and the parts where our template has a
 * parameter. Our own words (`/branches`) aren't in it; an address we don't know is, whole.
 */
export function typedInAddress(address: string): string {
  const pathname = address.split(/[?#]/)[0] as string;
  const page = pageOf(pathname);
  const isTyped = segmentsOf(page).map((part) => isParameter(part) && part !== "[locale]");
  const typed = segmentsOf(pathname).filter((_, at) => page === UNKNOWN_PAGE || isTyped[at]);
  return readable([...typed, address.slice(pathname.length)].join(" "));
}

/** The path of a call to our API, without its query, ids and slugs: only our own words stay. */
export function callTemplate(path: string): string {
  const parts = (path.split(/[?#]/)[0] as string).split("/");
  return parts
    .map((part, at) =>
      /^(v\d|[a-z-]{0,24})$/.test(part) && parts[at - 1] !== "by-slug" ? part : "{id}",
    )
    .join("/");
}

/** Percent-encoded text decoded, or as it is when it holds a lone %. */
export function readable(text: string): string {
  try {
    return decodeURIComponent(text);
  } catch {
    return text;
  }
}
