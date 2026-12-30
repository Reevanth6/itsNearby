import { describe, it } from "node:test";
import assert from "node:assert/strict";
import { lookedAgainAsExpected, searchAnswerOf, startsWithModel } from "../k6/lib/search-answer.js";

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

describe("lookedAgainAsExpected (DEC-110)", () => {
  const answerOf = (resultCount, searchedFor) =>
    responseWith({
      results: Array.from({ length: resultCount }, () => ({})),
      location: { radiusKm: 5 },
      query: searchedFor ? { searchedFor } : {},
    });
  const corrected = { q: "carpentar", searchedFor: "carpenter" };
  const nothing = { q: "best plumber shop" };

  it("is true when the answer names the words searched instead, or nothing was found at all", () => {
    assert.equal(lookedAgainAsExpected(corrected, answerOf(3, "carpenter")), true);
    assert.equal(lookedAgainAsExpected(nothing, answerOf(0)), true);
  });

  it("is false for a search that was answered at the first look, or with other words", () => {
    assert.equal(lookedAgainAsExpected(corrected, answerOf(3)), false);
    assert.equal(lookedAgainAsExpected(corrected, answerOf(0)), false);
    assert.equal(lookedAgainAsExpected(corrected, answerOf(3, "carpet")), false);
    assert.equal(lookedAgainAsExpected(nothing, answerOf(3)), false);
    assert.equal(lookedAgainAsExpected(nothing, answerOf(3, "plumber shop")), false);
  });

  it("is false for anything that isn't a search answer", () => {
    assert.equal(
      lookedAgainAsExpected(corrected, responseWith(new SyntaxError("not JSON"))),
      false,
    );
    assert.equal(
      lookedAgainAsExpected(corrected, responseWith({ results: [{}], location: { radiusKm: 5 } })),
      false,
    );
  });
});

describe("startsWithModel (ST-060)", () => {
  const fan = { brand: "Havells", model: "HS-1200" };
  const answerWith = (...results) => responseWith({ results, location: { radiusKm: 5 } });
  const fanOffer = { resultKind: "EXACT_OFFER", ...fan };

  it("is true when the first card is an offer of the model", () =>
    assert.equal(startsWithModel(fan, answerWith(fanOffer, { resultKind: "PROVIDER" })), true));

  it("is false when another card comes first, or it is another brand's or model's", () => {
    for (const first of [
      { resultKind: "PROVIDER" },
      { ...fanOffer, resultKind: "POTENTIAL_SELLER" },
      { ...fanOffer, brand: "Usha" },
      { ...fanOffer, model: "HS-12000" },
    ])
      assert.equal(startsWithModel(fan, answerWith(first, fanOffer)), false, JSON.stringify(first));
  });

  it("is false for no result, and for anything that isn't a search answer", () => {
    assert.equal(startsWithModel(fan, answerWith()), false);
    assert.equal(startsWithModel(fan, responseWith(new SyntaxError("not JSON"))), false);
  });
});
