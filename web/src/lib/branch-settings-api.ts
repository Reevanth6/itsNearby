import { sendWithSession, type CallGuard } from "@/lib/auth";
import {
  attempt,
  branchPath,
  isContact,
  isNumber,
  isObject,
  isProviderBranch,
  isServiceAreaList,
  isText,
  shaped,
  CREATE_BRANCH_PERMISSION,
  type BranchContact,
  type BranchOutcome,
  type ProviderBranch,
  type ServiceArea,
} from "@/lib/branches-api";

// A branch's service area, contacts and publication for its page (ST-053 slice c2; design §33.3,
// §33.10 items 6 and 7; API-40.8, 40.9, 40.13, 40.14). Each write names the version the page read
// (If-Match), so someone else's save in between is a 412, and takes the page's guard (S-56).

export const RADIUS = "RADIUS";
export const LOCALITIES = "LOCALITIES";
export const POLYGON = "POLYGON";

export const PHONE = "PHONE";
export const WHATSAPP = "WHATSAPP";
export const EMAIL = "EMAIL";

/** DEC-051's reason codes; the API refuses any other (codes only, so the audit holds no text). */
export const UNPUBLISH_REASONS = ["TEMPORARILY_CLOSED", "UPDATING_DETAILS", "OTHER"] as const;
export const ARCHIVE_REASONS = ["CLOSED_PERMANENTLY", "MOVED", "DUPLICATE", "OTHER"] as const;

/** Publishing, hiding and archiving need the owner's permission, as adding does (S-57, m4). */
export const PUBLISH_PERMISSION = CREATE_BRANCH_PERMISSION;

/** An area the web can set: a radius or localities. A drawn POLYGON is kept only by not saving. */
export type AreaInput =
  { kind: typeof RADIUS; radiusKm: number } | { kind: typeof LOCALITIES; localityIds: string[] };

/** API-40.8's answer: the areas read back, whether Bengaluru's edge cut them, the new version. */
export type ServiceAreasAnswer = { areas: ServiceArea[]; isTrimmed: boolean; version: number };

/** A contact as the owner sends it; `isPublic` only for the email (S-59: a phone's is refused). */
export type ContactInput = { kind: string; value: string; isPrimary: boolean; isPublic?: boolean };

export type ContactsAnswer = { contacts: BranchContact[]; version: number };

/** API-40.13 and 40.14's answer: the branch, and the codes of what is still worth doing. */
export type Publication = { branch: ProviderBranch; warnings: string[] };

type VersionRead = Pick<ProviderBranch, "id" | "version">;

const ifMatch = (branch: VersionRead) => ({ "If-Match": `"${branch.version}"` });

/** API-40.8: the whole set, replacing the branch's (a drawn area too, §33.8 M1). */
export function setServiceAreas(
  branch: VersionRead,
  areas: AreaInput[],
  guard: CallGuard,
): Promise<BranchOutcome<ServiceAreasAnswer>> {
  return attempt(async () => {
    const path = `${branchPath(branch.id)}/service-areas`;
    const response = await sendWithSession(path, "PUT", { areas }, ifMatch(branch), guard);
    const body = shaped(await response.json(), isServiceAreasBody);
    return { areas: body.areas, isTrimmed: body.generalizedSummary.trimmed, version: body.version };
  });
}

/** API-40.9: the whole set of contacts, replacing the branch's. */
export function setContacts(
  branch: VersionRead,
  contacts: ContactInput[],
  guard: CallGuard,
): Promise<BranchOutcome<ContactsAnswer>> {
  return attempt(async () => {
    const path = `${branchPath(branch.id)}/contacts`;
    const response = await sendWithSession(path, "PUT", { contacts }, ifMatch(branch), guard);
    return shaped(await response.json(), isContactsBody);
  });
}

/** API-40.13: one Idempotency-Key per attempt, so a lost answer publishes nothing twice. */
export function publishBranch(
  branch: VersionRead,
  idempotencyKey: string,
  guard: CallGuard,
): Promise<BranchOutcome<Publication>> {
  const headers = { ...ifMatch(branch), "Idempotency-Key": idempotencyKey };
  return publication(`${branchPath(branch.id)}/publish`, undefined, headers, guard);
}

/** API-40.14 unpublish: the branch hidden from customers, with DEC-051's reason. */
export function unpublishBranch(
  branch: VersionRead,
  reason: string,
  guard: CallGuard,
): Promise<BranchOutcome<Publication>> {
  return publication(`${branchPath(branch.id)}/unpublish`, { reason }, ifMatch(branch), guard);
}

/** API-40.14 archive: 204, and the branch 404 everywhere after it (its private address deleted). */
export function archiveBranch(
  branch: VersionRead,
  reason: string,
  guard: CallGuard,
): Promise<BranchOutcome<null>> {
  return attempt(async () => {
    const path = `${branchPath(branch.id)}/archive`;
    await sendWithSession(path, "POST", { reason }, ifMatch(branch), guard);
    return null;
  });
}

function publication(
  path: string,
  body: unknown,
  headers: Record<string, string>,
  guard: CallGuard,
): Promise<BranchOutcome<Publication>> {
  return attempt(async () => {
    const response = await sendWithSession(path, "POST", body, headers, guard);
    const answer = shaped(await response.json(), isPublicationBody);
    return { branch: answer.branch, warnings: answer.warnings.map((warning) => warning.code) };
  });
}

function isServiceAreasBody(value: unknown): value is {
  areas: ServiceArea[];
  generalizedSummary: { trimmed: boolean };
  version: number;
} {
  return (
    isObject(value) &&
    isServiceAreaList(value.areas) &&
    isObject(value.generalizedSummary) &&
    typeof value.generalizedSummary.trimmed === "boolean" &&
    isNumber(value.version)
  );
}

function isContactsBody(value: unknown): value is ContactsAnswer {
  return (
    isObject(value) &&
    Array.isArray(value.contacts) &&
    value.contacts.every(isContact) &&
    isNumber(value.version)
  );
}

function isPublicationBody(
  value: unknown,
): value is { branch: ProviderBranch; warnings: { code: string }[] } {
  return (
    isObject(value) &&
    isProviderBranch(value.branch) &&
    Array.isArray(value.warnings) &&
    value.warnings.every((warning) => isObject(warning) && isText(warning.code))
  );
}
