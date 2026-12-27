import { getWithSession, sendWithSession, type CallGuard } from "@/lib/auth";
import { consentsGiven } from "@/lib/missing-consents";

/** The consents every account needs (ID-02.0, LEG-02, LEG-04), once the person ticked them. */
const REQUIRED_CONSENTS = ["TERMS", "PRIVACY", "AGE_18_PLUS"] as const;
const CONSENTS = "/v1/me/consents";

type Consents = { missing: string[]; currentVersions: Record<string, string> };

async function readConsents(guard?: CallGuard): Promise<Consents> {
  return (await (await getWithSession(CONSENTS, guard)).json()) as Consents;
}

const missingOf = ({ missing }: Consents) =>
  REQUIRED_CONSENTS.filter((type) => missing.includes(type));

/** Whether the account has them all for the policy versions in force. */
export async function hasRequiredConsents(guard: CallGuard): Promise<boolean> {
  return missingOf(await readConsents(guard)).length === 0;
}

/**
 * API-10.9: record the consents the user just ticked, for the policy versions in force, but only
 * those the account is missing (a returning user on the current versions adds no rows).
 */
export async function recordRequiredConsents(guard?: CallGuard): Promise<void> {
  const current = await readConsents(guard);
  const missing = missingOf(current);
  if (missing.length > 0) {
    const consents = missing.map((type) => ({
      type,
      granted: true,
      policyVersion: current.currentVersions[type],
    }));
    await sendWithSession(CONSENTS, "PUT", { consents }, undefined, guard);
  }
  consentsGiven();
}
