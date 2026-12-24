import { describe, expect, it } from "vitest";
import { storefront } from "@/test/profile";
import { liveStatusNow, openStateNow } from "./profile-state";

// ST-042 (design §2, DEC-041, 01 §4.6-4.7): the profile's "now" from an answer up to 5 minutes old.
describe("open now on the profile", () => {
  it("keeps the API's state until its next change", () => {
    const branch = storefront();

    expect(openStateNow(branch, new Date("2026-12-14T17:59:00+05:30"), false)).toEqual({
      openNow: true,
      nextChange: { at: new Date("2026-12-14T18:00:00+05:30"), isOpenAfter: false },
    });
  });

  it("trusts the API before the change: yesterday's holiday isn't in the answer", () => {
    // Fetched at 00:30 on Saturday after a Friday holiday: Friday's overnight hours are closed, and
    // the answer no longer lists Friday's holiday. Recounting from the hours alone would say open.
    const branch = storefront({
      hours: {
        regular: [{ scheduleKind: "OPENING", dayOfWeek: 5, opensAt: "20:00", closesAt: "02:00" }],
        special: [],
        openNow: false,
        nextChange: { at: "2026-12-25T20:00:00+05:30", isOpenAfter: true },
      },
    });

    expect(openStateNow(branch, new Date("2026-12-19T00:35:00+05:30"), false).openNow).toBe(false);
  });

  it("works the state out from the hours once the change has passed", () => {
    const branch = storefront();

    expect(openStateNow(branch, new Date("2026-12-14T18:05:00+05:30"), false)).toEqual({
      openNow: false,
      nextChange: { at: new Date("2026-12-15T09:00:00+05:30"), isOpenAfter: true },
    });
  });

  it("keeps hours not provided and a state that never changes", () => {
    const unknown = storefront({
      hours: { regular: [], special: [], openNow: null, nextChange: null },
    });
    const closed = storefront({
      operationalStatus: "TEMPORARILY_CLOSED",
      hours: { ...storefront().hours, openNow: false, nextChange: null },
    });
    const now = new Date("2026-12-14T10:00:00+05:30");

    expect(openStateNow(unknown, now, false)).toEqual({ openNow: null, nextChange: null });
    expect(openStateNow(closed, now, true)).toEqual({ openNow: false, nextChange: null });
  });
});

describe("live status on the profile", () => {
  const live = {
    status: "AVAILABLE" as const,
    isCurrent: true,
    setAt: "2026-12-14T09:00:00+05:30",
    expiresAt: "2026-12-14T11:00:00+05:30",
  };

  it("is the provider's status until it expires", () => {
    expect(liveStatusNow({ liveStatus: live }, new Date("2026-12-14T10:59:00+05:30"))).toEqual({
      kind: "current",
      status: "AVAILABLE",
      setAt: live.setAt,
    });
  });

  it("is expired from its expiry on, never the status it was (PROV-06.1)", () => {
    expect(liveStatusNow({ liveStatus: live }, new Date("2026-12-14T11:00:00+05:30"))).toEqual({
      kind: "expired",
    });
  });

  it("is none without one", () => {
    expect(liveStatusNow({}, new Date())).toBeNull();
  });
});
