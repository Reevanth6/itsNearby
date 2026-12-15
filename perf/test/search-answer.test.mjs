import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { searchAnswerOf } from "../k6/lib/search-answer.js";

/** A k6 response stand-in whose json() gives the body, or throws as k6's does on a body that isn't JSON. */
function responseWith(body) {
  return {
    json() {
      if (body instanceof Error) throw body;
      return body;
    },
  };
}

describe("searchAnswerOf (DEC-026 item 5)", () => {
  it("gives a search answer back as it came", () => {
    const answer = { results: [], location: { radiusKm: 50 } };
    assert.equal(searchAnswerOf(responseWith(answer)), answer);
  });

  it("gives null for a body that isn't JSON, so the iteration doesn't throw", () =>
    assert.equal(searchAnswerOf(responseWith(new SyntaxError("not JSON"))), null));

  it("gives null for an answer without results, a location or a radius", () => {
    for (const body of [
      null,
      { location: { radiusKm: 5 } },
      { results: [] },
      { results: [], location: {} },
      { results: [], location: { radiusKm: "5" } },
    ]) {
      assert.equal(searchAnswerOf(responseWith(body)), null, JSON.stringify(body));
    }
  });
});
