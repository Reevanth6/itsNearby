import type { Lookup } from "@/lib/api";
import { guestRead } from "@/lib/server-api";

// GET /v1/legal/policies (LEG-01, LEG-04; ST-080 design §10): the one source of the versions the
// consent gate asks for, their effective dates and the Grievance Officer's contact. The legal
// pages show what the API says, so a page never shows a version users weren't asked to accept.

export type PolicyType = "TERMS" | "PRIVACY";

export type Policy = { type: PolicyType; version: string; effectiveDate: string | null };

export type GrievanceOfficer = { name: string; email: string };

export type LegalPolicies = { policies: Policy[]; grievanceOfficer: GrievanceOfficer };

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

function isLegalPolicies(value: unknown): value is LegalPolicies {
  if (typeof value !== "object" || value === null) return false;
  const { policies, grievanceOfficer } = value as Record<string, unknown>;
  return Array.isArray(policies) && policies.every(isPolicy) && isOfficer(grievanceOfficer);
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

function isOfficer(value: unknown): value is GrievanceOfficer {
  if (typeof value !== "object" || value === null) return false;
  const { name, email } = value as Record<string, unknown>;
  return typeof name === "string" && typeof email === "string";
}
