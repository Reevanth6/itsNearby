import { beforeEach, describe, expect, it, vi } from "vitest";
import { consents } from "@/test/consents";
import { hasRequiredConsents, recordRequiredConsents } from "./required-consents";

// ID-02.0, API-10.9: the consents an account needs, for the policy versions in force.

const auth = vi.hoisted(() => ({ getWithSession: vi.fn(), sendWithSession: vi.fn() }));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));

const guard = { signal: new AbortController().signal, userId: "u1" };

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset().mockResolvedValue(new Response("{}"));
});

describe("recording them", () => {
  it("records only the required types that are missing, for the current versions", async () => {
    auth.getWithSession.mockResolvedValue(consents("TERMS", "AGE_18_PLUS", "MARKETING"));

    await recordRequiredConsents(guard);

    expect(auth.getWithSession).toHaveBeenCalledExactlyOnceWith("/v1/me/consents", guard);
    expect(auth.sendWithSession).toHaveBeenCalledExactlyOnceWith(
      "/v1/me/consents",
      "PUT",
      {
        consents: [
          { type: "TERMS", granted: true, policyVersion: "2027-01" },
          { type: "AGE_18_PLUS", granted: true, policyVersion: "2026-11" },
        ],
      },
      undefined,
      guard,
    );
  });

  it("adds nothing for a returning user who already accepted the current versions", async () => {
    auth.getWithSession.mockResolvedValue(consents("MARKETING"));

    await recordRequiredConsents();

    expect(auth.sendWithSession).not.toHaveBeenCalled();
  });

  it("passes on why they couldn't be recorded", async () => {
    auth.getWithSession.mockResolvedValue(consents("TERMS"));
    auth.sendWithSession.mockRejectedValue(new Error("refused"));

    await expect(recordRequiredConsents()).rejects.toThrow("refused");
  });
});

describe("whether they are all there", () => {
  it.each([
    [[], true],
    [["MARKETING"], true],
    [["PRIVACY"], false],
  ])("missing %j: %s", async (missing, isComplete) => {
    auth.getWithSession.mockResolvedValue(consents(...missing));

    expect(await hasRequiredConsents(guard)).toBe(isComplete);
    expect(auth.getWithSession).toHaveBeenCalledExactlyOnceWith("/v1/me/consents", guard);
  });
});
