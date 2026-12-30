import { getWithSession, type CallGuard } from "@/lib/auth";
import {
  attempt,
  branchPath,
  isNumber,
  isObject,
  isText,
  isTextOrNull,
  SERVICE_AREA_ONLY,
  shaped,
  type BranchOutcome,
  type ProviderBranch,
} from "@/lib/branches-api";
import type { Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";

// "What customers will see" (ST-053 slice c2; design §33.3, §33.10 item 8; security S-54, S-55,
// architect M3): the provider-scoped preview of API-21.1's profile, read with the session (never
// as a guest or from a cache) and with the page's guard (S-56). The answer is the public DTO; this
// copies out only the fields the preview shows (an allowlist), and refuses a body that holds a
// private field anywhere, or names another location type than the branch's, so a server leak is
// never rendered (LOC-05, F9, S-66).

/** The fields the preview shows, as the public profile's components take them. */
export type BranchPreview = Pick<
  PublicBranch,
  | "id"
  | "name"
  | "nameKn"
  | "businessName"
  | "businessNameKn"
  | "locationType"
  | "isStay"
  | "hasPhone"
  | "publicLocation"
  | "serviceArea"
  | "contacts"
  | "hours"
  | "liveStatus"
  | "operationalStatus"
>;

/**
 * Keys no public profile holds, at any depth and in any letter case (S-55: AC-c6's scan, on the
 * raw body; S-66: the names a leaked address or point could come under).
 */
const PRIVATE_KEY = new RegExp(
  "^(privateAddress|line[12]|landmark|pincode|address(Line[0-9]*)?" +
    "|latitude|longitude|coordinates|geom(etry)?|polygon)$",
  "i",
);
/** A point: only a storefront's public location holds one, and a service area never (LOC-05). */
const POINT_KEY = /^(lat|lon)$/i;
const PUBLIC_POINT_PATHS = new Set(["publicLocation.lat", "publicLocation.lon"]);

type PreviewedBranch = Pick<ProviderBranch, "id" | "locationType">;

/** The public preview of a branch, in the page's language. */
export function readPreview(
  branch: PreviewedBranch,
  locale: Locale,
  guard: CallGuard,
): Promise<BranchOutcome<BranchPreview>> {
  return attempt(async () => {
    const query = new URLSearchParams({ lang: locale });
    const path = `${branchPath(branch.id)}/public-preview?${query}`;
    const body: unknown = await (await getWithSession(path, guard)).json();
    return previewOf(shaped(body, (value) => isPublicBody(value, branch.locationType)));
  });
}

/**
 * The private keys found in a body, by path: none for a body the preview may show. The rule for a
 * point follows the branch's own location type (the page's read), not the body's (S-66): a
 * service-area branch's body holds no point and no public location at all.
 */
export function privateFieldsOf(body: unknown, locationType: string): string[] {
  const isServiceArea = locationType === SERVICE_AREA_ONLY;
  const isPrivate = (key: string, at: string) =>
    PRIVATE_KEY.test(key) ||
    (POINT_KEY.test(key) && (isServiceArea || !PUBLIC_POINT_PATHS.has(at))) ||
    (isServiceArea && at === "publicLocation");
  const found: string[] = [];
  const walk = (value: unknown, path: string) => {
    if (!isObject(value)) return;
    for (const [key, child] of Object.entries(value)) {
      const at = path === "" ? key : `${path}.${key}`;
      if (isPrivate(key, at)) found.push(at);
      walk(child, at);
    }
  };
  walk(body, "");
  return found;
}

type PublicBody = BranchPreview & Record<string, unknown>;

function isPublicBody(value: unknown, locationType: string): value is PublicBody {
  if (!isObject(value)) return false;
  const leaks = privateFieldsOf(value, locationType);
  // Only the paths: the values may be the very address that must not reach a log.
  if (leaks.length > 0) console.warn("Branch preview held private fields", leaks);
  // S-66: a body labelled with another type would be drawn by that type's rules.
  const isSameType = value.locationType === locationType;
  if (!isSameType) console.warn("Branch preview named another location type");
  return (
    leaks.length === 0 &&
    isSameType &&
    ["id", "name", "businessName", "operationalStatus"].every((key) => isText(value[key])) &&
    isTextOrNull(value.nameKn) &&
    isTextOrNull(value.businessNameKn) &&
    (value.publicLocation === undefined || isPublicLocation(value.publicLocation)) &&
    (value.serviceArea === undefined || isPublicArea(value.serviceArea)) &&
    Array.isArray(value.contacts) &&
    value.contacts.every(isPublicContact) &&
    isHours(value.hours) &&
    (value.liveStatus === undefined || isLiveStatus(value.liveStatus))
  );
}

/** A copy of the allowlisted fields only: nothing else in the body reaches the page. */
function previewOf(body: PublicBody): BranchPreview {
  const { publicLocation, serviceArea, hours, liveStatus } = body;
  return {
    id: body.id,
    name: body.name,
    nameKn: body.nameKn,
    businessName: body.businessName,
    businessNameKn: body.businessNameKn,
    locationType: body.locationType,
    // A PG that shows only its area is to be called for the address, never "Serves" (DEC-112).
    isStay: body.isStay === true,
    hasPhone: body.hasPhone !== false,
    publicLocation:
      publicLocation === undefined
        ? undefined
        : {
            lat: publicLocation.lat,
            lon: publicLocation.lon,
            addressText: publicLocation.addressText,
          },
    serviceArea:
      serviceArea === undefined
        ? undefined
        : {
            summary: serviceArea.summary,
            localityNames: [...serviceArea.localityNames],
            approxRadiusKm: serviceArea.approxRadiusKm,
          },
    contacts: body.contacts.map(({ kind, value, isPrimary }) => ({ kind, value, isPrimary })),
    hours: {
      regular: hours.regular.map(({ scheduleKind, dayOfWeek, opensAt, closesAt }) => ({
        scheduleKind,
        dayOfWeek,
        opensAt,
        closesAt,
      })),
      special: hours.special.map(({ dateFrom, dateTo, kind, opensAt, closesAt, note }) => ({
        dateFrom,
        dateTo,
        kind,
        opensAt,
        closesAt,
        note,
      })),
      openNow: hours.openNow,
      nextChange: hours.nextChange === null ? null : { ...hours.nextChange },
    },
    liveStatus: liveStatus === undefined ? undefined : { ...liveStatus },
    operationalStatus: body.operationalStatus,
  };
}

function isPublicLocation(value: unknown): boolean {
  return (
    isObject(value) && isNumber(value.lat) && isNumber(value.lon) && isTextOrNull(value.addressText)
  );
}

function isPublicArea(value: unknown): boolean {
  return (
    isObject(value) &&
    isText(value.summary) &&
    Array.isArray(value.localityNames) &&
    value.localityNames.every(isText) &&
    (value.approxRadiusKm === undefined || isNumber(value.approxRadiusKm))
  );
}

const CONTACT_KINDS = ["PHONE", "WHATSAPP", "EMAIL"];

function isPublicContact(value: unknown): boolean {
  return (
    isObject(value) &&
    CONTACT_KINDS.includes(value.kind as string) &&
    isText(value.value) &&
    typeof value.isPrimary === "boolean"
  );
}

function isHours(value: unknown): boolean {
  return (
    isObject(value) &&
    Array.isArray(value.regular) &&
    value.regular.every(isWeeklyRow) &&
    Array.isArray(value.special) &&
    value.special.every(isSpecialRow) &&
    (value.openNow === null || typeof value.openNow === "boolean") &&
    (value.nextChange === null || isNextChange(value.nextChange))
  );
}

function isWeeklyRow(value: unknown): boolean {
  return (
    isObject(value) &&
    isText(value.scheduleKind) &&
    isNumber(value.dayOfWeek) &&
    isText(value.opensAt) &&
    isText(value.closesAt)
  );
}

function isSpecialRow(value: unknown): boolean {
  return (
    isObject(value) &&
    ["dateFrom", "dateTo", "kind"].every((key) => isText(value[key])) &&
    ["opensAt", "closesAt", "note"].every((key) => isTextOrNull(value[key]))
  );
}

function isNextChange(value: unknown): boolean {
  return isObject(value) && isText(value.at) && typeof value.isOpenAfter === "boolean";
}

function isLiveStatus(value: unknown): boolean {
  return (
    isObject(value) &&
    isText(value.status) &&
    typeof value.isCurrent === "boolean" &&
    isText(value.setAt) &&
    isText(value.expiresAt)
  );
}
