import { describe, expect, it } from "vitest";
import { attentionOf, branchName, confirmLocationOf, recentlyEndedOf, timeAgo } from "./attention";
import { aBranch } from "./fixtures";

// ST-053 slice b (§12 SCR-WP-01, N6, §20 U4, §26 U15; AC-b3, AC-b4): what needs attention on each
// branch, and a live status that ended lately.

const NOW = new Date("2026-12-19T12:00:00Z");

function ended(status: string, expiresAt: string) {
  return aBranch({ liveStatus: { status, expiresAt, isCurrent: false } });
}

describe("attentionOf", () => {
  it("AC-b3: a ready branch with hours needs nothing", () => {
    expect(attentionOf(aBranch(), "en")).toEqual([]);
  });

  it("AC-b3: lists the rows in a fixed order, with the count of what is missing", () => {
    const branch = aBranch({
      publishBlockers: ["NO_PHONE", "NO_PHOTO"],
      locationReview: { reason: "MOVED_FAR" },
      hasHours: false,
      liveStatus: { status: "BUSY", expiresAt: "2026-12-19T09:00:00Z", isCurrent: false },
    });
    expect(attentionOf(branch, "en")).toEqual([
      "Jayanagar: not ready to publish – 2 items missing",
      "Jayanagar: waiting for our team to check the location",
      "Jayanagar: add opening hours",
    ]);
  });

  it("counts one missing item in the singular", () => {
    expect(attentionOf(aBranch({ publishBlockers: ["NO_PHONE"] }), "en")).toEqual([
      "Jayanagar: not ready to publish – 1 item missing",
    ]);
  });

  it("AC-b10: a Kannada page names the branch in Kannada", () => {
    const branch = aBranch({ nameKn: "ಜಯನಗರ", hasHours: false });
    expect(attentionOf(branch, "kn")).toEqual(["ಜಯನಗರ: ತೆರೆಯುವ ಸಮಯ ಸೇರಿಸಿ"]);
  });
});

describe("confirmLocationOf (ADR-13 safeguard 3, ST-119 slice 5)", () => {
  it("asks for a published shop whose place came from its typed address", () => {
    expect(confirmLocationOf(aBranch({ isLocationApproximate: true }), "en")).toBe(
      "Jayanagar: confirm your shop location. Tap once when you're at the shop, so distances are " +
        "exact",
    );
  });

  it.each([
    ["its place was taken at the shop", { isLocationApproximate: false }],
    ["the API is the one before", {}],
    ["customers don't see it yet", { isLocationApproximate: true, status: "DRAFT" }],
    ["it is suspended", { isLocationApproximate: true, status: "SUSPENDED" }],
    [
      "our staff check its new place",
      { isLocationApproximate: true, locationReview: { reason: "MOVED_FAR" } },
    ],
  ])("asks nothing when %s", (_case, branch) => {
    expect(confirmLocationOf(aBranch(branch), "en")).toBeNull();
  });
});

describe("recentlyEndedOf", () => {
  it("AC-b4: a status that ended reads as not recently confirmed, with when", () => {
    expect(recentlyEndedOf(ended("BUSY", "2026-12-19T09:00:00Z"), NOW, "en")).toBe(
      "Jayanagar: Not recently confirmed (last: Busy, 3 hours ago)",
    );
  });

  it("shows a status code it doesn't know as sent", () => {
    expect(recentlyEndedOf(ended("ON_BREAK", "2026-12-19T11:55:00Z"), NOW, "en")).toBe(
      "Jayanagar: Not recently confirmed (last: ON_BREAK, 5 minutes ago)",
    );
  });

  it("U15: says nothing of a status that ended more than a day ago, or of none", () => {
    expect(recentlyEndedOf(ended("BUSY", "2026-12-18T12:00:00Z"), NOW, "en")).not.toBeNull();
    expect(recentlyEndedOf(ended("BUSY", "2026-12-18T11:00:00Z"), NOW, "en")).toBeNull();
    expect(recentlyEndedOf(aBranch(), NOW, "en")).toBeNull();
  });

  it("says nothing of a current status", () => {
    const live = { status: "AVAILABLE", expiresAt: "2026-12-19T13:00:00Z", isCurrent: true };
    expect(recentlyEndedOf(aBranch({ liveStatus: live }), NOW, "en")).toBeNull();
  });
});

describe("branchName", () => {
  it("falls back to English on a Kannada page, and keeps English on an English one", () => {
    expect(branchName(aBranch(), "kn")).toBe("Jayanagar");
    expect(branchName(aBranch({ nameKn: "ಜಯನಗರ" }), "en")).toBe("Jayanagar");
  });
});

describe("timeAgo", () => {
  it.each([
    ["2026-12-19T12:00:00Z", "this minute"],
    ["2026-12-19T12:05:00Z", "this minute"],
    ["2026-12-19T11:01:00Z", "59 minutes ago"],
    ["2026-12-19T11:00:00Z", "1 hour ago"],
    ["2026-12-18T12:31:00Z", "23 hours ago"],
    ["2026-12-18T12:00:00Z", "yesterday"],
    ["2026-12-15T12:00:00Z", "4 days ago"],
  ])("reads %s as %s", (timestamp, expected) => {
    expect(timeAgo(timestamp, NOW, "en")).toBe(expected);
  });

  it("speaks the page's language", () => {
    expect(timeAgo("2026-12-19T11:00:00Z", NOW, "kn")).toBe(
      new Intl.RelativeTimeFormat("kn-IN", { numeric: "auto" }).format(-1, "hour"),
    );
  });
});
