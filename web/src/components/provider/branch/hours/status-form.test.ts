import { describe, expect, it, vi } from "vitest";
import type { LiveStatus } from "@/lib/branch-hours-api";
import { blockReasonOf, endOf, statusKeyKeeper, statusLineOf } from "./status-form";

// ST-053 slice d (design §36.4, §36.8 item 8; AC-d9 to AC-d13; UX M7, N11, q7; architect D-A8):
// the live-status page's rules.

let keyCount = 0;
vi.mock("@/lib/random-id", () => ({ randomId: () => `key-${++keyCount}` }));

const NOW = Date.parse("2026-12-21T10:00:00Z");
const status = (changes: Partial<LiveStatus> = {}): LiveStatus => ({
  status: "BUSY",
  setAt: "2026-12-21T09:00:00Z",
  expiresAt: "2026-12-21T11:00:00Z",
  isCurrent: true,
  ...changes,
});

describe("statusLineOf (M7, AC-d10)", () => {
  it("says none when there is no status", () => {
    expect(statusLineOf(null, NOW)).toBe("none");
  });

  it("is current until expiresAt, and expired from it", () => {
    expect(statusLineOf(status(), NOW)).toBe("current");
    expect(statusLineOf(status(), Date.parse("2026-12-21T11:00:00Z"))).toBe("expired");
  });

  it("is expired when the server said so, whatever the clock", () => {
    expect(statusLineOf(status({ isCurrent: false }), NOW)).toBe("expired");
  });

  it("times by the clock's end when it has one (D-A8)", () => {
    expect(statusLineOf(status(), NOW, NOW - 1)).toBe("expired");
    expect(statusLineOf(status({ expiresAt: "2026-12-21T09:30:00Z" }), NOW, NOW + 1)).toBe(
      "current",
    );
  });
});

describe("endOf (q7)", () => {
  it("is the length after now", () => {
    expect(endOf(NOW, 4).toISOString()).toBe("2026-12-21T14:00:00.000Z");
  });
});

describe("blockReasonOf (N11, AC-d12, AC-d13)", () => {
  const facts = {
    managementStatus: "MANAGED",
    operationalStatus: "ACTIVE",
    branchStatus: "PUBLISHED",
    isOnline: true,
  };

  it("lets a status be set for a managed, active, published branch online", () => {
    expect(blockReasonOf(facts)).toBeNull();
    expect(blockReasonOf({ ...facts, branchStatus: null })).toBeNull();
  });

  it("says the first reason, in the API's order", () => {
    const all = {
      managementStatus: "UNMANAGED",
      operationalStatus: "CLOSED",
      branchStatus: "DRAFT",
      isOnline: false,
    };
    expect(blockReasonOf(all)).toBe("wp.status.blocked.unmanaged");
    expect(blockReasonOf({ ...all, managementStatus: "MANAGED" })).toBe("wp.status.blocked.closed");
    expect(
      blockReasonOf({ ...all, managementStatus: "MANAGED", operationalStatus: "ACTIVE" }),
    ).toBe("wp.status.blocked.notPublished");
    expect(blockReasonOf({ ...facts, branchStatus: "HIDDEN" })).toBe(
      "wp.status.blocked.notPublished",
    );
    expect(blockReasonOf({ ...facts, isOnline: false })).toBe("wp.status.blocked.offline");
  });
});

describe("statusKeyKeeper (AC-d11)", () => {
  it("keeps the key for the same change at the same tag, until forgotten", () => {
    const keys = statusKeyKeeper();
    const key = keys.keyFor("t1", "BUSY|2");
    expect(keys.keyFor("t1", "BUSY|2")).toBe(key);
    keys.forget();
    expect(keys.keyFor("t1", "BUSY|2")).not.toBe(key);
  });

  it("takes a new key for another change, or the same at a new tag", () => {
    const keys = statusKeyKeeper();
    const key = keys.keyFor("t1", "BUSY|2");
    const other = keys.keyFor("t1", "AVAILABLE|2");
    expect(other).not.toBe(key);
    expect(keys.keyFor("t2", "AVAILABLE|2")).not.toBe(other);
  });
});
