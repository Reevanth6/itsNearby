import type { Lookup } from "@/lib/api";
import { guestRead } from "@/lib/server-api";

// GET /v1/legal/policies (LEG-01, LEG-04; ST-080 design §10): the one source of the versions the
// consent gate asks for, their effective dates and the Grievance Officer's contact. The legal
// pages show what the API says, so a page never shows a version users weren't asked to accept.

export type PolicyType = "TERMS" | "PRIVACY";

export type Policy = { type: PolicyType; version: string; effectiveDate: string | null };

export type GrievanceOfficer = {
  name: string;
  email: string;
  /** Absent from an API older than this page. */
  postalAddress?: string;
};

/** Who runs the service (BUG-098): the company's own details, from the API's deploy settings. */
export type Operator = {
  legalName: string;
  registeredOffice: string;
  companyNumber: string;
  customerCareEmail: string;
  customerCarePhone: string;
};

/** How soon a grievance is acknowledged and resolved: what a new ticket gets (BUG-097). */
export type GrievancePeriods = { acknowledgeWithinHours: number; resolveWithinDays: number };

export type LegalPolicies = {
  policies: Policy[];
  grievanceOfficer: GrievanceOfficer;
  /** Absent from an API older than this page. */
  grievancePeriods?: GrievancePeriods;
  /** Absent from an API older than this page. */
  operator?: Operator;
};

/** The policies and the officer; an answer of another shape is unavailable (CS-17). */
export async function getLegalPolicies(): Promise<Lookup<LegalPolicies>> {
  const answer = await guestRead<unknown>({
    path: "/v1/legal/policies",
    tags: ["legal"],
    isNotFoundAnAnswer: false,
  });
  if (answer.status !== "found" || !isLegalPolicies(answer.value)) return { status: "unavailable" };
  return { status: "found", value: answer.value };
}

/** The policy of a type, if the API gave it. */
export function policyOf(legal: LegalPolicies, type: PolicyType): Policy | undefined {
  return legal.policies.find((policy) => policy.type === type);
}

/**
 * " within 7 days", or nothing when the API didn't say: a page never promises a period of its own.
 */
export function within(count: number | undefined, unit: "hour" | "day"): string {
  return count === undefined ? "" : ` within ${count} ${unit}${count === 1 ? "" : "s"}`;
}

function isLegalPolicies(value: unknown): value is LegalPolicies {
  if (typeof value !== "object" || value === null) return false;
  const { policies, grievanceOfficer, grievancePeriods, operator } = value as Record<
    string,
    unknown
  >;
  return (
    Array.isArray(policies) &&
    policies.every(isPolicy) &&
    isOfficer(grievanceOfficer) &&
    (grievancePeriods === undefined || isPeriods(grievancePeriods)) &&
    (operator === undefined || isOperator(operator))
  );
}

function isPolicy(value: unknown): value is Policy {
  if (typeof value !== "object" || value === null) return false;
  const { type, version, effectiveDate } = value as Record<string, unknown>;
  return (
    (type === "TERMS" || type === "PRIVACY") &&
    typeof version === "string" &&
    (effectiveDate === null || typeof effectiveDate === "string")
  );
}

function isPeriods(value: unknown): value is GrievancePeriods {
  if (typeof value !== "object" || value === null) return false;
  const { acknowledgeWithinHours, resolveWithinDays } = value as Record<string, unknown>;
  return typeof acknowledgeWithinHours === "number" && typeof resolveWithinDays === "number";
}

function isOfficer(value: unknown): value is GrievanceOfficer {
  if (typeof value !== "object" || value === null) return false;
  const { name, email, postalAddress } = value as Record<string, unknown>;
  return (
    typeof name === "string" &&
    typeof email === "string" &&
    (postalAddress === undefined || typeof postalAddress === "string")
  );
}

function isOperator(value: unknown): value is Operator {
  if (typeof value !== "object" || value === null) return false;
  const details = value as Record<string, unknown>;
  return [
    details.legalName,
    details.registeredOffice,
    details.companyNumber,
    details.customerCareEmail,
    details.customerCarePhone,
  ].every((detail) => typeof detail === "string");
}
