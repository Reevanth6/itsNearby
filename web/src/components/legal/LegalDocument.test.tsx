import { describe, expect, it } from "vitest";
import { formatEffectiveDate } from "./LegalDocument";

describe("effective date (LEG-04)", () => {
  it("shows the date as written, with no time zone shift", () => {
    expect(formatEffectiveDate("2026-01-01")).toBe("1 January 2026");
    expect(formatEffectiveDate("2026-12-31")).toBe("31 December 2026");
  });
});
