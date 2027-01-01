import { beforeEach, describe, expect, it, vi } from "vitest";
import { getLegalPolicies, policyOf, within, type LegalPolicies } from "./legal";

// ST-080 slice 3: GET /v1/legal/policies, read through the shared guest cache.
const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));

const legal: LegalPolicies = {
  policies: [{ type: "TERMS", version: "1", effectiveDate: "2026-12-01" }],
  grievanceOfficer: { name: "Officer", email: "officer@example.invalid" },
  grievancePeriods: { acknowledgeWithinHours: 24, resolveWithinDays: 7 },
};

beforeEach(() => guestRead.mockReset());

describe("legal policies (LEG-01, LEG-04)", () => {
  it("reads the policies once for all legal pages, by their tag", async () => {
    guestRead.mockResolvedValue({ status: "found", value: legal });

    await expect(getLegalPolicies()).resolves.toEqual({ status: "found", value: legal });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/legal/policies",
      tags: ["legal"],
      isNotFoundAnAnswer: false,
    });
  });

  it("BUG-097: takes an answer without the periods, from an older API", async () => {
    const older = { policies: legal.policies, grievanceOfficer: legal.grievanceOfficer };
    guestRead.mockResolvedValue({ status: "found", value: older });

    await expect(getLegalPolicies()).resolves.toEqual({ status: "found", value: older });
  });

  it("BUG-097: says a period, and nothing for one it wasn't given", () => {
    expect(within(24, "hour")).toBe(" within 24 hours");
    expect(within(1, "day")).toBe(" within 1 day");
    expect(within(undefined, "day")).toBe("");
  });

  it.each([
    ["no answer", { status: "unavailable" }],
    ["not an object", { status: "found", value: "policies" }],
    ["null", { status: "found", value: null }],
    ["policies not a list", { status: "found", value: { ...legal, policies: {} } }],
    [
      "an unknown type",
      {
        status: "found",
        value: { ...legal, policies: [{ ...legal.policies[0], type: "COOKIES" }] },
      },
    ],
    ["a policy not an object", { status: "found", value: { ...legal, policies: [null] } }],
    [
      "a number for a version",
      { status: "found", value: { ...legal, policies: [{ ...legal.policies[0], version: 1 }] } },
    ],
    [
      "a number for a date",
      {
        status: "found",
        value: { ...legal, policies: [{ ...legal.policies[0], effectiveDate: 1 }] },
      },
    ],
    ["no officer", { status: "found", value: { policies: [] } }],
    [
      "an officer with no email",
      { status: "found", value: { ...legal, grievanceOfficer: { name: "Officer" } } },
    ],
    ["periods not an object", { status: "found", value: { ...legal, grievancePeriods: null } }],
    [
      "a period missing",
      {
        status: "found",
        value: { ...legal, grievancePeriods: { acknowledgeWithinHours: 24 } },
      },
    ],
  ])("is unavailable for an answer with %s", async (_, answer) => {
    guestRead.mockResolvedValue(answer);

    await expect(getLegalPolicies()).resolves.toEqual({ status: "unavailable" });
  });

  it("finds a policy by type", () => {
    expect(policyOf(legal, "TERMS")?.version).toBe("1");
    expect(policyOf(legal, "PRIVACY")).toBeUndefined();
  });
});
