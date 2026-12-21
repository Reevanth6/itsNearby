import { describe, expect, it } from "vitest";
import { aProviderBranch } from "./branch-fixtures";
import { amended } from "./BranchPage";

// ST-053 slice c2 (architect hook review): a save that answers part of the branch changes only
// that part of the page's read, and never builds a branch out of a read that holds none.

const branch = aProviderBranch({ version: 3 });

describe("amended", () => {
  it("changes only the part a save answered", () => {
    const last = { key: "user-1:branch-1", outcome: { status: "found" as const, value: branch } };
    expect(amended(last, "user-1:branch-1", { version: 4, contacts: [] })).toEqual({
      key: "user-1:branch-1",
      outcome: { status: "found", value: { ...branch, version: 4, contacts: [] } },
    });
  });

  it.each([
    ["no read", undefined],
    ["a refused read", { key: "user-1:branch-1", outcome: { status: "offline" as const } }],
    [
      "another branch's read",
      { key: "user-1:branch-2", outcome: { status: "found" as const, value: branch } },
    ],
  ])("leaves %s as it is", (_, last) => {
    expect(amended(last, "user-1:branch-1", { version: 4 })).toBe(last);
  });
});
