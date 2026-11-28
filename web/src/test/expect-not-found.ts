import { expect } from "vitest";

// Next.js signals notFound() with an internal error digest. Keep that detail in one place so a
// Next upgrade that changes it breaks a single helper, not every test (CS-15).
const NOT_FOUND_DIGEST = "NEXT_HTTP_ERROR_FALLBACK;404";

export async function expectNotFound(rendering: Promise<unknown>): Promise<void> {
  await expect(rendering).rejects.toThrow(NOT_FOUND_DIGEST);
}
