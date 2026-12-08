// API timestamps as the k6 sign-in reads them (ST-033): any number of decimal places the API writes becomes the 3
// that Date.parse is sure to read.
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { readableTimestamp } from "../lib/api-timestamp.mjs";

describe("readableTimestamp", () => {
  for (const [written, readable] of [
    ["2026-12-08T10:30:00Z", "2026-12-08T10:30:00Z"],
    ["2026-12-08T10:30:00.1Z", "2026-12-08T10:30:00.100Z"],
    ["2026-12-08T10:30:00.12Z", "2026-12-08T10:30:00.120Z"],
    ["2026-12-08T10:30:00.123Z", "2026-12-08T10:30:00.123Z"],
    ["2026-12-08T10:30:00.1234567Z", "2026-12-08T10:30:00.123Z"],
  ]) {
    it(`reads ${written} as ${readable}`, () => {
      assert.equal(readableTimestamp(written), readable);
      assert.ok(!Number.isNaN(Date.parse(readableTimestamp(written))));
    });
  }

  for (const missing of [undefined, null, "soon"]) {
    it(`leaves ${missing} unreadable, so the caller can refuse it`, () => {
      assert.ok(Number.isNaN(Date.parse(readableTimestamp(missing))));
    });
  }
});
