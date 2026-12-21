import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  addSpecialHours,
  type NewSpecialHours,
  type SpecialHoursRow,
} from "@/lib/branch-hours-api";
import type { BranchOutcome } from "@/lib/branches-api";
import {
  addResultOf,
  addToBranches,
  isRetryable,
  MAX_OTHER_BRANCHES,
  otherTargets,
  specialKeys,
  type Target,
} from "./special-add";

// ST-053 slice d (design §36.3, §36.8 items 5 and 6; AC-d7, AC-d8; architect D-A4, D-A5;
// security S-67, S-68, S-70): adding a holiday to this branch and others, one at a time.

vi.mock("@/lib/branch-hours-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-hours-api")>()),
  addSpecialHours: vi.fn(),
}));
let keyCount = 0;
vi.mock("@/lib/random-id", () => ({ randomId: () => `key-${++keyCount}` }));

const add = vi.mocked(addSpecialHours);
const row: NewSpecialHours = {
  dateFrom: "2026-12-25",
  dateTo: "2026-12-25",
  kind: "CLOSED",
  opensAt: null,
  closesAt: null,
  note: null,
};
const added: BranchOutcome<SpecialHoursRow> = { status: "found", value: { id: "row-1", ...row } };
const refused = (code: string): BranchOutcome<SpecialHoursRow> => ({ status: "refused", code });
const targets: Target[] = [
  { id: "b1", name: "Jayanagar" },
  { id: "b2", name: "Indiranagar" },
  { id: "b3", name: "Malleshwaram" },
];
const guardOf = (controller = new AbortController()) => ({
  signal: controller.signal,
  userId: "user-1",
});

beforeEach(() => {
  add.mockReset();
  keyCount = 0;
});

describe("specialKeys (S-68)", () => {
  it("keeps a branch's key for the same body, and takes another for another body", () => {
    const keys = specialKeys();
    const first = keys.keyFor("b1", row);
    expect(keys.keyFor("b1", { ...row })).toBe(first);
    expect(keys.keyFor("b2", row)).not.toBe(first);
    const other = keys.keyFor("b1", { ...row, note: "Diwali" });
    expect(other).not.toBe(first);
  });

  it.each<BranchOutcome<SpecialHoursRow>>([
    { status: "offline" },
    { status: "unavailable" },
    { status: "rate-limited", retryAfterSeconds: 60 },
    refused("idempotency_in_progress"),
  ])("keeps the key after an unanswered %o", (outcome) => {
    const keys = specialKeys();
    const key = keys.keyFor("b1", row);
    keys.settle("b1", outcome);
    expect(keys.keyFor("b1", row)).toBe(key);
  });

  it.each<BranchOutcome<SpecialHoursRow>>([added, refused("conflict"), { status: "not-found" }])(
    "drops the key after a definite %o",
    (outcome) => {
      const keys = specialKeys();
      const key = keys.keyFor("b1", row);
      keys.settle("b1", outcome);
      expect(keys.keyFor("b1", row)).not.toBe(key);
    },
  );

  it("drops every key on clear", () => {
    const keys = specialKeys();
    const key = keys.keyFor("b1", row);
    keys.clear();
    expect(keys.keyFor("b1", row)).not.toBe(key);
  });
});

describe("addResultOf (S-67)", () => {
  it.each<[BranchOutcome<SpecialHoursRow>, string]>([
    [added, "added"],
    [{ status: "not-found" }, "noAccess"],
    [{ status: "invalid", fields: [] }, "invalid"],
    [{ status: "offline" }, "unreached"],
    [{ status: "unavailable" }, "unreached"],
    [{ status: "rate-limited", retryAfterSeconds: null }, "notSent"],
    [{ status: "signed-out" }, "notSent"],
    [refused("conflict"), "overlap"],
    [refused("special_hours_limit_reached"), "limit"],
    [refused("idempotency_in_progress"), "unreached"],
    [refused("idempotency_key_reused"), "refused"],
    [{ status: "conflict" }, "refused"],
    [{ status: "lookup-down" }, "refused"],
  ])("says %o as %s", (outcome, result) => {
    expect(addResultOf(outcome)).toBe(result);
  });
});

describe("isRetryable (AC-d7)", () => {
  it("offers Try again only where a retry may go through", () => {
    expect(
      ["unreached", "notSent", "overlap"].every((result) => isRetryable(result as never)),
    ).toBe(true);
    expect(
      ["added", "limit", "noAccess", "invalid", "refused"].some((r) => isRetryable(r as never)),
    ).toBe(false);
  });
});

describe("addToBranches (S-70, AC-d8)", () => {
  it("sends to each branch in order with its own key, and reports each", async () => {
    add
      .mockResolvedValueOnce(added)
      .mockResolvedValueOnce(refused("conflict"))
      .mockResolvedValueOnce(added);
    const guard = guardOf();
    const { report, first } = await addToBranches(targets, row, specialKeys(), guard);
    expect(add.mock.calls.map((call) => [call[0], call[2]])).toEqual([
      ["b1", "key-1"],
      ["b2", "key-2"],
      ["b3", "key-3"],
    ]);
    expect(add).toHaveBeenCalledWith("b1", row, "key-1", guard);
    expect(report.map((entry) => entry.result)).toEqual(["added", "overlap", "added"]);
    expect(report[1]?.target).toEqual(targets[1]);
    expect(first).toEqual(added);
  });

  it("keeps an unanswered branch's key, so Try again replays it", async () => {
    const keys = specialKeys();
    add.mockResolvedValueOnce({ status: "offline" });
    await addToBranches(targets.slice(0, 1), row, keys, guardOf());
    add.mockResolvedValueOnce(added);
    await addToBranches(targets.slice(0, 1), row, keys, guardOf());
    expect(add.mock.calls.map((call) => call[2])).toEqual(["key-1", "key-1"]);
  });

  it("sends nothing more once the page's guard is aborted", async () => {
    const controller = new AbortController();
    add.mockImplementationOnce(async () => {
      controller.abort();
      return added;
    });
    const { report } = await addToBranches(targets, row, specialKeys(), guardOf(controller));
    expect(add).toHaveBeenCalledTimes(1);
    expect(report.map((entry) => entry.result)).toEqual(["added", "notSent", "notSent"]);
  });

  it("sends nothing at all under a guard already aborted", async () => {
    const controller = new AbortController();
    controller.abort();
    const { report, first } = await addToBranches(targets, row, specialKeys(), guardOf(controller));
    expect(add).not.toHaveBeenCalled();
    expect(first).toBeNull();
    expect(report.every((entry) => entry.result === "notSent")).toBe(true);
  });

  it.each<BranchOutcome<SpecialHoursRow>>([
    { status: "rate-limited", retryAfterSeconds: 3600 },
    { status: "signed-out" },
  ])("stops the loop on %o, at any branch", async (stop) => {
    add.mockResolvedValueOnce(added).mockResolvedValueOnce(stop);
    const { report } = await addToBranches(targets, row, specialKeys(), guardOf());
    expect(add).toHaveBeenCalledTimes(2);
    expect(report.map((entry) => entry.result)).toEqual(["added", "notSent", "notSent"]);
  });

  it.each<BranchOutcome<SpecialHoursRow>>([
    { status: "invalid", fields: [{ field: "note", code: "contact_details_not_allowed" }] },
    refused("idempotency_key_reused"),
    { status: "not-found" },
  ])("sends no more when this branch is refused for the row itself: %o", async (outcome) => {
    add.mockResolvedValueOnce(outcome);
    const { report, first } = await addToBranches(targets, row, specialKeys(), guardOf());
    expect(add).toHaveBeenCalledTimes(1);
    expect(first).toEqual(outcome);
    expect(report.slice(1).map((entry) => entry.result)).toEqual(["notSent", "notSent"]);
  });

  it("goes on after another branch's refusal, and after this branch's overlap", async () => {
    add
      .mockResolvedValueOnce(refused("conflict"))
      .mockResolvedValueOnce({ status: "not-found" })
      .mockResolvedValueOnce(added);
    const { report } = await addToBranches(targets, row, specialKeys(), guardOf());
    expect(add).toHaveBeenCalledTimes(3);
    expect(report.map((entry) => entry.result)).toEqual(["overlap", "noAccess", "added"]);
  });
});

describe("otherTargets (S-70)", () => {
  it("drops this branch and repeats, keeping the list's order", () => {
    const branches = [targets[0]!, targets[1]!, targets[1]!, targets[2]!];
    expect(otherTargets(branches, "b1")).toEqual([targets[1], targets[2]]);
  });

  it("holds at most 50 other branches", () => {
    const many = Array.from({ length: 60 }, (_, index) => ({ id: `b${index}`, name: `B${index}` }));
    const others = otherTargets(many, "b0");
    expect(others).toHaveLength(MAX_OTHER_BRANCHES);
    expect(others[0]?.id).toBe("b1");
  });
});
