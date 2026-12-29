import { postAsGuestOrUser } from "@/lib/auth";

// POST /v1/grievances and POST /v1/grievances/status (API-70.12, LEG-01; ST-080 design §3, §10).

export const GRIEVANCE_CATEGORIES = [
  "CONTENT",
  "PRIVACY",
  "ACCOUNT",
  "IMPERSONATION",
  "OTHER",
] as const;
export type GrievanceCategory = (typeof GRIEVANCE_CATEGORIES)[number];

/** The API's limits on the description (`GrievanceValidation`). */
export const MIN_DESCRIPTION_LENGTH = 20;
export const MAX_DESCRIPTION_LENGTH = 2000;

export type NewGrievance = {
  category: GrievanceCategory;
  description: string;
  contactEmail?: string;
  contactPhone?: string;
};

export type GrievanceReceipt = {
  ticketNumber: string;
  status: string;
  acknowledgeBy: string;
  resolveBy: string;
};

export type GrievanceStatus = {
  ticketNumber: string;
  status: string;
  category: string;
  acknowledgeBy: string;
  resolveBy: string;
  outcome: string | null;
};

/**
 * Raise a grievance. The same `idempotencyKey` for the same person's retry of one submission, so a
 * request that got through before the network failed doesn't make a second ticket (API-03).
 */
export async function raiseGrievance(
  grievance: NewGrievance,
  idempotencyKey: string,
): Promise<GrievanceReceipt> {
  const response = await postAsGuestOrUser("/v1/grievances", grievance, {
    "Idempotency-Key": idempotencyKey,
  });
  return (await response.json()) as GrievanceReceipt;
}

/** A ticket's status, by its number and the email or phone given with it (S-4: never in a URL). */
export async function checkGrievance(
  ticketNumber: string,
  contact: string,
): Promise<GrievanceStatus> {
  const response = await postAsGuestOrUser("/v1/grievances/status", {
    ticketNumber: ticketNumber.trim(),
    contact: contact.trim(),
  });
  return (await response.json()) as GrievanceStatus;
}
