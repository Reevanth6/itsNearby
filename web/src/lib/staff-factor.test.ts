import { beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError } from "@/lib/auth";
import { AUTHENTICATOR_ENTRY } from "./brand";
import {
  authenticatorHref,
  confirm,
  enrol,
  safeAdminReturn,
  verify,
  type FactorRefusal,
} from "./staff-factor";

// ST-091 (DEC-040): the staff authenticator calls, and what each API answer means.

const auth = vi.hoisted(() => ({
  sendWithSession:
    vi.fn<
      (
        path: string,
        method: string,
        body?: unknown,
        headers?: Record<string, string>,
      ) => Promise<Response>
    >(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  sendWithSession: auth.sendWithSession,
}));

const enrolment = {
  secret: "JBSWY3DPEHPK3PXP",
  otpauthUri: `otpauth://totp/${AUTHENTICATOR_ENTRY}:staff?x`,
};

beforeEach(() => {
  auth.sendWithSession.mockReset();
  vi.spyOn(console, "warn").mockImplementation(() => undefined);
});

describe("set-up (API-90.22)", () => {
  it("sends the set-up code with the step-up token and returns the key", async () => {
    auth.sendWithSession.mockResolvedValueOnce(Response.json(enrolment, { status: 201 }));

    expect(await enrol("ABCD EFGH", "step-token")).toEqual({ status: "started", enrolment });
    expect(auth.sendWithSession).toHaveBeenCalledWith(
      "/v1/admin/auth/totp/enrolment",
      "POST",
      { enrolmentCode: "ABCD EFGH" },
      { "X-Step-Up-Token": "step-token" },
    );
  });

  it.each([null, { secret: "x" }, "text"])(
    "calls an answer of another shape unavailable",
    async (body) => {
      auth.sendWithSession.mockResolvedValueOnce(Response.json(body));

      expect(await enrol("code", "token")).toEqual({ status: "unavailable" });
    },
  );
});

describe("codes (API-90.23 and 90.24)", () => {
  it("confirms the set-up and verifies the session", async () => {
    auth.sendWithSession.mockResolvedValue(new Response(null, { status: 204 }));

    expect(await confirm("123456")).toEqual({ status: "verified" });
    expect(await verify("654321")).toEqual({ status: "verified" });
    expect(auth.sendWithSession.mock.calls.map((call) => call.slice(0, 3))).toEqual([
      ["/v1/admin/auth/totp/enrolment/confirm", "POST", { code: "123456" }],
      ["/v1/admin/auth/totp/verify", "POST", { code: "654321" }],
    ]);
  });

  it.each<[number, string, FactorRefusal]>([
    [401, "unauthenticated", "signed-out"],
    [403, "step_up_required", "step-up-required"],
    [403, "enrolment_code_invalid", "enrolment-code-invalid"],
    [409, "staff_factor_active", "already-enrolled"],
    [409, "staff_factor_not_enrolled", "not-enrolled"],
    [404, "not_found", "set-up-expired"],
    [401, "totp_invalid", "code-invalid"],
    [429, "totp_locked", "locked"],
    [500, "internal", "unavailable"],
    [0, "network", "unavailable"],
  ])("reads %i %s as %s", async (status, code, refusal) => {
    auth.sendWithSession.mockRejectedValue(new ApiError(status, code, null));

    expect(await verify("123456")).toEqual({ status: refusal });
    expect(await enrol("code", "token")).toEqual({ status: refusal });
  });

  it("calls an error that isn't the API's unavailable", async () => {
    auth.sendWithSession.mockRejectedValue(new TypeError("boom"));

    expect(await confirm("123456")).toEqual({ status: "unavailable" });
  });
});

describe("the way back", () => {
  it("links to the authenticator page with the admin page to return to", () => {
    expect(authenticatorHref("/admin/zero-results")).toBe(
      "/admin/authenticator?returnTo=%2Fadmin%2Fzero-results",
    );
  });

  it.each([
    ["/admin/zero-results", "/admin/zero-results"],
    ["/admin", "/admin"],
    [null, "/admin"],
    ["//evil.example", "/admin"],
    ["https://evil.example/admin", "/admin"],
    ["/admin/../en", "/admin"],
    ["/en/search", "/admin"],
    ["/admin/x?y=1", "/admin"],
  ])("returns %s to %s", (value, expected) => {
    expect(safeAdminReturn(value)).toBe(expected);
  });
});
