import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { offerIdOf, offerPageOf, offerVersionOf } from "../k6/lib/offer-answer.js";

/** A k6 response stand-in whose json() gives the body, or throws as k6's does on a body that isn't JSON. */
function responseWith(body) {
  return {
    json() {
      if (body instanceof Error) throw body;
      return body;
    },
  };
}

const notJson = new SyntaxError("not JSON");

describe("offerVersionOf (ST-060 slice 2)", () => {
  it("gives an offer's version", () =>
    assert.equal(offerVersionOf(responseWith({ id: "01a2", version: 3 })), 3));

  it("gives null for a body that isn't JSON, so the iteration doesn't throw", () =>
    assert.equal(offerVersionOf(responseWith(notJson)), null));

  it("gives null for an answer that isn't an offer or whose version can't be an ETag", () => {
    for (const body of [
      null,
      { version: 3 },
      { id: "01a2" },
      { id: "01a2", version: "3" },
      { id: "01a2", version: 0 },
      { id: "01a2", version: 1.5 },
      { id: 7, version: 3 },
    ]) {
      assert.equal(offerVersionOf(responseWith(body)), null, JSON.stringify(body));
    }
  });
});

describe("offerIdOf (API-21.3)", () => {
  it("gives the offer's id", () =>
    assert.equal(offerIdOf(responseWith({ id: "01a2", title: "Fan" })), "01a2"));

  it("gives null for a body that isn't JSON or has no id", () => {
    for (const body of [notJson, null, {}, { id: 4 }])
      assert.equal(offerIdOf(responseWith(body)), null, String(body));
  });
});

describe("offerPageOf (API-21.2)", () => {
  it("counts a page's offers and says whether more follow", () => {
    const offers = [{ id: "01a2" }, { id: "01a3" }];
    assert.deepEqual(offerPageOf(responseWith({ items: offers, nextCursor: "eyJ0" })), {
      offerCount: 2,
      hasMore: true,
    });
    for (const last of [{ items: [], nextCursor: null }, { items: [] }])
      assert.deepEqual(offerPageOf(responseWith(last)), { offerCount: 0, hasMore: false });
  });

  it("gives null for a body that isn't JSON or a page", () => {
    for (const body of [notJson, null, {}, { items: 3 }])
      assert.equal(offerPageOf(responseWith(body)), null, String(body));
  });
});
