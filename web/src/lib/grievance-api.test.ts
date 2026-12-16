import { beforeEach, describe, expect, it, vi } from "vitest";
import { checkGrievance, raiseGrievance } from "./grievance-api";

// ST-080 slice 3: the grievance calls, through the guest-or-user POST.
const postAsGuestOrUser = vi.hoisted(() => vi.fn());
vi.mock("@/lib/auth", () => ({ postAsGuestOrUser }));

beforeEach(() => postAsGuestOrUser.mockReset());

describe("grievance API (API-70.12)", () => {
  it("raises a grievance with its Idempotency-Key and returns the receipt", async () => {
    postAsGuestOrUser.mockResolvedValue(
      new Response(JSON.stringify({ ticketNumber: "GRV-ABCD2345" })),
    );
    const grievance = { category: "OTHER" as const, description: "x".repeat(20) };

    await expect(raiseGrievance(grievance, "key-1")).resolves.toEqual({
      ticketNumber: "GRV-ABCD2345",
    });
    expect(postAsGuestOrUser).toHaveBeenCalledWith("/v1/grievances", grievance, {
      "Idempotency-Key": "key-1",
    });
  });

  it("checks a ticket with the number and contact in the body, trimmed", async () => {
    postAsGuestOrUser.mockResolvedValue(new Response(JSON.stringify({ status: "RECEIVED" })));

    await expect(checkGrievance(" GRV-ABCD2345 ", " me@example.com ")).resolves.toEqual({
      status: "RECEIVED",
    });
    expect(postAsGuestOrUser).toHaveBeenCalledWith("/v1/grievances/status", {
      ticketNumber: "GRV-ABCD2345",
      contact: "me@example.com",
    });
  });
});
