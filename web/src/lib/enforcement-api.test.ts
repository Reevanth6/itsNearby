import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  aStaffBranch,
  aStaffBusiness,
  aStaffUser,
  aSuspendedBusiness,
} from "@/components/admin/enforcement/fixtures";
import { ApiError } from "@/lib/api-problem";
import {
  buyGrant,
  enforce,
  enforcementRefusalOf,
  findBusinesses,
  findUser,
  isPhoneLike,
  mayActAsPlatformAdmin,
  readStaffBusiness,
  readStaffUser,
} from "./enforcement-api";

// ST-081 slice 3 (API-90.14, 90.15, 90.25, 90.26): the calls, their answers and their refusals.

const auth = vi.hoisted(() => ({ getWithSession: vi.fn(), sendWithSession: vi.fn() }));
vi.mock("@/lib/auth", async () => ({ ...(await import("@/lib/api-problem")), ...auth }));

const answer = (body: unknown) => Promise.resolve(new Response(JSON.stringify(body)));

beforeEach(() => {
  auth.getWithSession.mockReset();
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => {});
});

describe("reading", () => {
  it("finds businesses by the text, encoded", async () => {
    const { id, name, statuses } = aStaffBusiness();
    const found = { id, name, statuses, localityName: null };
    auth.getWithSession.mockReturnValue(answer({ items: [found] }));
    expect(await findBusinesses("A & B")).toEqual({ status: "done", value: [found] });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/businesses?q=A+%26+B");
  });

  it("reads a business, with its reasons, earlier name and history", async () => {
    const business = {
      ...aSuspendedBusiness(),
      previousNames: { displayName: "Meera Stores", replacedAt: "2026-11-01T06:00:00Z" },
      branches: [aStaffBranch({ openFlags: ["CHANGE_LIMIT"], localityName: null })],
      history: [
        {
          dimension: "OPERATIONAL",
          from: null,
          to: "SUSPENDED",
          reasonCode: "FRAUD",
          at: "2026-12-23T06:00:00Z",
        },
      ],
    };
    auth.getWithSession.mockReturnValue(answer(business));
    expect(await readStaffBusiness("a/b")).toEqual({ status: "done", value: business });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/businesses/a%2Fb");
  });

  it("sends a phone number in the body, never in the address", async () => {
    auth.sendWithSession.mockReturnValue(answer({ user: aStaffUser() }));
    expect(await findUser("+919876543210")).toEqual({ status: "done", value: aStaffUser() });
    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/admin/users/search", "POST", {
      phone: "+919876543210",
    });
    auth.sendWithSession.mockReturnValue(answer({ user: null }));
    expect(await findUser("+919876543210")).toEqual({ status: "done", value: null });
  });

  it("reads a person", async () => {
    auth.getWithSession.mockReturnValue(answer(aStaffUser()));
    expect(await readStaffUser("user-9")).toEqual({ status: "done", value: aStaffUser() });
    expect(auth.getWithSession).toHaveBeenCalledWith("/v1/admin/users/user-9");
  });

  it.each([
    ["businesses", () => findBusinesses("abc"), { items: [{ id: 1 }] }],
    ["a business", () => readStaffBusiness("b"), { ...aStaffBusiness(), suspension: "FRAUD" }],
    ["a website", () => readStaffBusiness("b"), { ...aStaffBusiness(), website: null }],
    ["a branch", () => readStaffBusiness("b"), { ...aStaffBusiness(), branches: [{}] }],
    ["a person", () => readStaffUser("u"), { ...aStaffUser(), lock: { at: 1 } }],
    ["nobody", () => readStaffUser("u"), null],
  ])("says unavailable, and warns, when it can't read %s", async (_what, read, body) => {
    auth.getWithSession.mockReturnValue(answer(body));
    expect(await read()).toEqual({ status: "refused", refusal: "unavailable" });
    expect(console.warn).toHaveBeenCalledTimes(1);
  });
});

describe("changing", () => {
  const reason = { reasonCode: "FRAUD", note: "  Why it was done.  " };
  const sent = { grant: "grant-1", idempotencyKey: "key-1" };

  it("buys a grant with the code", async () => {
    auth.sendWithSession.mockReturnValue(answer({ stepUpToken: "grant-1", expiresAt: "x" }));
    expect(await buyGrant("123456")).toEqual({ status: "done", value: "grant-1" });
    expect(auth.sendWithSession).toHaveBeenCalledWith("/v1/admin/auth/totp/step-up", "POST", {
      code: "123456",
    });
  });

  it("names the version only when it lifts a suspension", async () => {
    auth.sendWithSession.mockImplementation(() => answer({ status: "ACTIVE" }));
    await enforce({ kind: "users", id: "u", action: "lock" }, reason, sent);
    await enforce({ kind: "branches", id: "b", action: "reinstate", version: 4 }, reason, sent);
    const body = { reasonCode: "FRAUD", note: "Why it was done." };
    const headers = { "Idempotency-Key": "key-1", "X-Step-Up-Token": "grant-1" };
    expect(auth.sendWithSession.mock.calls).toEqual([
      ["/v1/admin/users/u/lock", "POST", body, headers],
      ["/v1/admin/branches/b/reinstate", "POST", body, { ...headers, "If-Match": '"4"' }],
    ]);
  });
});

describe("enforcementRefusalOf", () => {
  it.each([
    [401, "unauthenticated", "signed-out"],
    [401, "totp_invalid", "code-invalid"],
    [403, "forbidden", "forbidden"],
    [403, "staff_factor_required", "factor-required"],
    [409, "staff_factor_not_enrolled", "factor-required"],
    [403, "consent_required", "consent-required"],
    [403, "conflict_of_interest", "conflict-of-interest"],
    [403, "step_up_required", "code-again"],
    [409, "proofs_required", "proofs-required"],
    [429, "totp_locked", "code-locked"],
    [429, "rate_limited", "rate-limited"],
    [400, "validation_failed", "invalid"],
    [404, "not_found", "not-found"],
    [412, "version_conflict", "changed"],
    [422, "invalid_state_transition", "changed"],
    [500, "internal", "unavailable"],
  ])("reads %i %s as %s", (status, code, refusal) => {
    expect(enforcementRefusalOf(new ApiError(status, code, null))).toBe(refusal);
  });

  it("says unavailable when nothing answered", () => {
    expect(enforcementRefusalOf(new TypeError("offline"))).toBe("unavailable");
  });
});

describe("mayActAsPlatformAdmin", () => {
  it.each([
    ["a Platform Admin", { roles: [{ role: "MODERATOR" }, { role: "PLATFORM_ADMIN" }] }, true],
    ["a Moderator", { roles: [{ role: "MODERATOR" }, null] }, false],
    ["an answer without roles", {}, true],
    ["no answer", null, true],
  ])("for %s", async (_who, body, expected) => {
    auth.getWithSession.mockReturnValue(answer(body));
    expect(await mayActAsPlatformAdmin()).toBe(expected);
  });

  it("lets the API decide when the roles can't be read", async () => {
    auth.getWithSession.mockRejectedValue(new TypeError("offline"));
    expect(await mayActAsPlatformAdmin()).toBe(true);
  });
});

describe("isPhoneLike", () => {
  it.each([
    ["98765 43210", true],
    ["+91-98765-43210", true],
    ["９８７６５４３２１０", true],
    ["080 2345 6789", true],
    ["Ravi 9876543210", true],
    ["Ravi (98765) 432.10", true],
    ["Store 24 7 365", false],
    // Refused with the numbers: a date is no name, and an id search takes ours alone.
    ["2026-12-24", true],
    ["Studio 11", false],
    ["2026", false],
    ["0194c040-0000-7000-8000-000000000005", false],
  ])("%s: %s", (text, expected) => {
    expect(isPhoneLike(text)).toBe(expected);
  });
});
