import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { nearbyCountOf } from "../k6/lib/home-answer.js";

/** A k6 response stand-in whose json() gives the body, or throws as k6's does on a body that isn't JSON. */
function responseWith(body) {
  return {
    json() {
      if (body instanceof Error) throw body;
      return body;
    },
  };
}

describe("nearbyCountOf (API-20.5, ENG-01)", () => {
  it("counts the home's shops, none included", () => {
    assert.equal(nearbyCountOf(responseWith({ nearby: [{}, {}] })), 2);
    assert.equal(nearbyCountOf(responseWith({ nearby: [] })), 0);
  });

  it("gives null for a body that isn't JSON, so the iteration doesn't throw", () =>
    assert.equal(nearbyCountOf(responseWith(new SyntaxError("not JSON"))), null));

  it("gives null for an answer that isn't a home", () => {
    for (const body of [null, {}, { results: [] }, { nearby: 3 }, { nearby: "none" }])
      assert.equal(nearbyCountOf(responseWith(body)), null, JSON.stringify(body));
  });
});
