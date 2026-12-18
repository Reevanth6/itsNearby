import { createHash, timingSafeEqual } from "node:crypto";

// ST-051 slice 4c (design §22.4, §25; security S-8, S-12): the worker's call to refresh a
// branch's cached profile. Server-only: the route imports it, and nothing reaches the browser.

/** The shortest secret accepted, in bytes (S-8; the worker's `SecretRules.EnsureStrong`). */
export const MINIMUM_SECRET_BYTES = 32;

/** The most body read, in bytes, and only after the header check (S-12). */
export const MAXIMUM_BODY_BYTES = 1024;

const UUID_PATTERN = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

let hasLoggedMissingSecret = false;

/** The configured secret, or null when it is missing or too short (then every call is refused). */
export function configuredSecret(): string | null {
  const secret = process.env.REVALIDATE_SECRET ?? "";
  if (Buffer.byteLength(secret, "utf8") >= MINIMUM_SECRET_BYTES) return secret;
  if (!hasLoggedMissingSecret) {
    hasLoggedMissingSecret = true;
    // Once per process: the site keeps serving pages; ST-084's deploy check sets the secret.
    console.error(
      `REVALIDATE_SECRET is missing or shorter than ${MINIMUM_SECRET_BYTES} bytes; ` +
        "profile refreshes are refused",
    );
  }
  return null;
}

/** For tests: forget that the configuration error was logged. */
export function resetConfigurationLog(): void {
  hasLoggedMissingSecret = false;
}

/**
 * Whether the `Authorization` header is `Bearer <secret>`. Both sides are hashed first, so the
 * comparison takes the same time whatever the header's length or content.
 */
export function isAuthorised(authorization: string | null, secret: string): boolean {
  const expected = createHash("sha256").update(`Bearer ${secret}`, "utf8").digest();
  const given = createHash("sha256")
    .update(authorization ?? "", "utf8")
    .digest();
  return timingSafeEqual(expected, given);
}

/** The body as text, or null when it is longer than `MAXIMUM_BODY_BYTES` (read no further). */
export async function readBoundedBody(request: Request): Promise<string | null> {
  if (request.body === null) return "";
  const reader = request.body.getReader();
  const chunks: Uint8Array[] = [];
  let totalBytes = 0;
  for (;;) {
    const { done, value } = await reader.read();
    if (done) break;
    totalBytes += value.byteLength;
    if (totalBytes > MAXIMUM_BODY_BYTES) {
      await reader.cancel();
      return null;
    }
    chunks.push(value);
  }
  return Buffer.concat(chunks).toString("utf8");
}

/** The branch id of a body `{"branchId": "<uuid>"}`, lower-cased, or null for anything else. */
export function branchIdOf(body: string): string | null {
  let parsed: unknown;
  try {
    parsed = JSON.parse(body);
  } catch {
    return null;
  }
  if (typeof parsed !== "object" || parsed === null) return null;
  const branchId = (parsed as { branchId?: unknown }).branchId;
  if (typeof branchId !== "string" || !UUID_PATTERN.test(branchId)) return null;
  return branchId.toLowerCase();
}
