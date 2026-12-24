import { ApiError, sendWithSession } from "@/lib/auth";
import { reportUnreadable } from "@/lib/faults/unreadable";

// ST-091 (01 §1.3–1.4, DEC-040): staff set up an authenticator app and type its code on each
// session. The API decides everything; these calls only say what its answer means.

/** API-90.22: the key, shown once. `otpauthUri` is what the QR code carries. */
export type Enrolment = { secret: string; otpauthUri: string };

/** Why the API said no, or that it couldn't be reached. */
export type FactorRefusal =
  | "signed-out"
  | "step-up-required"
  | "enrolment-code-invalid"
  | "already-enrolled"
  | "not-enrolled"
  | "set-up-expired"
  | "code-invalid"
  | "locked"
  | "unavailable";

export type EnrolOutcome = { status: "started"; enrolment: Enrolment } | { status: FactorRefusal };

export type CodeOutcome = { status: "verified" } | { status: FactorRefusal };

/** The code an admin endpoint answers until this session is verified (403). */
export const FACTOR_REQUIRED = "staff_factor_required";

/** The authenticator page, coming back to `returnTo` (an admin page) once the code is typed. */
export function authenticatorHref(returnTo: string): string {
  return `/admin/authenticator?returnTo=${encodeURIComponent(returnTo)}`;
}

/** Where to go once verified: an admin page on this site only, else the console's home. */
export function safeAdminReturn(value: string | null): string {
  if (value === null || !/^\/admin(\/[A-Za-z0-9-]+)*$/.test(value)) return "/admin";
  return value;
}

/** API-90.22: start a set-up with the one-time code from an admin and a fresh step-up token. */
export async function enrol(enrolmentCode: string, stepUpToken: string): Promise<EnrolOutcome> {
  try {
    const response = await sendWithSession(
      "/v1/admin/auth/totp/enrolment",
      "POST",
      { enrolmentCode },
      { "X-Step-Up-Token": stepUpToken },
    );
    const body: unknown = await response.json();
    if (isEnrolment(body)) return { status: "started", enrolment: body };
    console.warn("Authenticator set-up answer could not be read");
    reportUnreadable("admin");
    return { status: "unavailable" };
  } catch (error) {
    return { status: refusalOf(error) };
  }
}

/** API-90.23: the first code from the app finishes the set-up and verifies this session. */
export function confirm(code: string): Promise<CodeOutcome> {
  return sendCode("/v1/admin/auth/totp/enrolment/confirm", code);
}

/** API-90.24: a code from the app verifies this session for staff pages. */
export function verify(code: string): Promise<CodeOutcome> {
  return sendCode("/v1/admin/auth/totp/verify", code);
}

async function sendCode(path: string, code: string): Promise<CodeOutcome> {
  try {
    await sendWithSession(path, "POST", { code });
    return { status: "verified" };
  } catch (error) {
    return { status: refusalOf(error) };
  }
}

function isEnrolment(value: unknown): value is Enrolment {
  const enrolment = value as Partial<Record<keyof Enrolment, unknown>> | null;
  return (
    typeof enrolment === "object" &&
    enrolment !== null &&
    typeof enrolment.secret === "string" &&
    typeof enrolment.otpauthUri === "string"
  );
}

const REFUSALS: Readonly<Record<string, FactorRefusal>> = {
  unauthenticated: "signed-out",
  step_up_required: "step-up-required",
  enrolment_code_invalid: "enrolment-code-invalid",
  staff_factor_active: "already-enrolled",
  staff_factor_not_enrolled: "not-enrolled",
  not_found: "set-up-expired",
  totp_invalid: "code-invalid",
  totp_locked: "locked",
};

function refusalOf(error: unknown): FactorRefusal {
  if (!(error instanceof ApiError)) return "unavailable";
  return REFUSALS[error.code] ?? "unavailable";
}
