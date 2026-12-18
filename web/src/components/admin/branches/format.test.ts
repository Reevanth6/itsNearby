import { describe, expect, it } from "vitest";
import { aLocation } from "./fixtures";
import { coordinatesOf, distanceOf, osmHrefOf, sourceOf, when } from "./format";
import { labelOf, REASON_LABELS, variantOf } from "./labels";

// ST-051 slice 5 (UX §29, security S-20): how the branch pages write points, distances and dates.

describe("distances (§29)", () => {
  it.each([
    [0, "0 m"],
    [250.4, "250 m"],
    [999.4, "999 m"],
    [999.6, "1.0 km"],
    [1000, "1.0 km"],
    [1260, "1.3 km"],
    [5160, "5.2 km"],
  ])("%d m reads %s", (metres, text) => {
    expect(distanceOf(metres)).toBe(text);
  });
});

describe("points", () => {
  it("writes coordinates with five decimals", () => {
    expect(coordinatesOf(aLocation().current!)).toBe("12.92500, 77.59380");
  });

  // S-20: the two numbers only, no address text or query.
  it("builds the OpenStreetMap link from the numbers only", () => {
    expect(osmHrefOf(aLocation().proposed!)).toBe(
      "https://www.openstreetmap.org/?mlat=12.97161&mlon=77.59456#map=18/12.97161/77.59456",
    );
  });

  it("names the source, with the GPS accuracy when it is known", () => {
    const proposed = aLocation().proposed!;
    expect(sourceOf(proposed)).toBe("Owner's phone GPS (±12 m)");
    expect(sourceOf({ ...proposed, accuracyM: null })).toBe("Owner's phone GPS");
    expect(sourceOf({ ...proposed, source: "GEOCODED_ADDRESS" })).toBe(
      "Looked up from the address",
    );
    expect(sourceOf(aLocation().current!)).toBe("Looked up from the address");
    expect(sourceOf({ ...aLocation().current!, source: "OWNER_GPS" })).toBe("Owner's phone GPS");
    expect(sourceOf({ ...proposed, source: "SOMETHING_NEW" })).toBe("SOMETHING_NEW");
    expect(sourceOf({ ...proposed, source: null })).toBe("Not recorded");
  });

  it("writes dates in Indian time", () => {
    expect(when("2026-12-16T18:45:00Z")).toBe(
      new Intl.DateTimeFormat("en-IN", {
        timeZone: "Asia/Kolkata",
        dateStyle: "medium",
        timeStyle: "short",
      }).format(new Date("2026-12-17T00:15:00+05:30")),
    );
    expect(when("2026-12-16T18:45:00Z")).toContain("17");
  });
});

describe("labels", () => {
  it("shows a code with no label as itself", () => {
    expect(labelOf(REASON_LABELS, "GPS_UNCHECKED")).toBe(
      "Phone GPS not checked (address lookup was down)",
    );
    expect(labelOf(REASON_LABELS, "NEW_RULE")).toBe("NEW_RULE");
  });

  it("reads a branch's status as published, draft, or not shown", () => {
    expect(variantOf("PUBLISHED")).toBe("published");
    expect(variantOf("DRAFT")).toBe("draft");
    expect(variantOf("HIDDEN")).toBe("unlisted");
    expect(variantOf("SUSPENDED")).toBe("unlisted");
  });
});
