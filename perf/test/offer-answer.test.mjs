import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { createdIdOf, firstItemIdOf, offerVersionOf } from "../k6/lib/offer-answer.js";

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

describe("createdIdOf", () => {
  it("gives a created resource's id", () =>
    assert.equal(createdIdOf(responseWith({ id: "01a2" })), "01a2"));

  it("gives null for a body that isn't JSON or has no id", () => {
    for (const body of [notJson, null, {}, { id: "" }, { id: 4 }]) {
      assert.equal(createdIdOf(responseWith(body)), null, String(body));
    }
  });
});

describe("firstItemIdOf", () => {
  it("gives the first item's id", () =>
    assert.equal(firstItemIdOf(responseWith({ items: [{ id: "c1" }, { id: "c2" }] })), "c1"));

  it("gives null for a body that isn't JSON, has no items, or whose first item has no id", () => {
    for (const body of [
      notJson,
      null,
      {},
      { items: [] },
      { items: [{}] },
      { items: [{ id: "" }] },
    ]) {
      assert.equal(firstItemIdOf(responseWith(body)), null, String(body));
    }
  });
});
