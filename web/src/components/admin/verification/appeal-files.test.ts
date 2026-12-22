import { describe, expect, it } from "vitest";
import { appealMarksOf } from "./appeal-files";

// ST-093 design §4.5 (API-90.2): each file is marked with the appeal that sent it; only the open
// appeal's are new for the reviewer.

describe("appealMarksOf", () => {
  it("marks the open appeal's files as open and an earlier appeal's with its date", () => {
    const marks = appealMarksOf([
      { reason: "First", status: "DENIED", at: "2026-12-01T05:00:00Z", evidenceIds: ["e-1"] },
      { reason: "Again", status: "OPEN", at: "2026-12-20T05:00:00Z", evidenceIds: ["e-2", "e-3"] },
    ]);
    expect([...marks]).toEqual([
      ["e-1", { isOpen: false, at: "2026-12-01T05:00:00Z" }],
      ["e-2", { isOpen: true, at: "2026-12-20T05:00:00Z" }],
      ["e-3", { isOpen: true, at: "2026-12-20T05:00:00Z" }],
    ]);
  });

  it("reads an appeal with no ids (a replica older than ST-093) as sending none", () => {
    expect(
      appealMarksOf([{ reason: "Old", status: "OPEN", at: "2026-12-20T05:00:00Z" }]).size,
    ).toBe(0);
  });

  it("skips ids that aren't strings, as the answer is only cast", () => {
    const evidenceIds = ["e-1", 7, null] as unknown as string[];
    const marks = appealMarksOf([
      { reason: "R", status: "OPEN", at: "2026-12-20T05:00:00Z", evidenceIds },
    ]);
    expect([...marks.keys()]).toEqual(["e-1"]);
  });

  it("reads ids that aren't a list as none", () => {
    const evidenceIds = "e-1" as unknown as string[];
    expect(
      appealMarksOf([{ reason: "R", status: "OPEN", at: "2026-12-20T05:00:00Z", evidenceIds }])
        .size,
    ).toBe(0);
  });
});
