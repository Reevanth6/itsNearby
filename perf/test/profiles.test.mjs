// The k6 options of each load profile (perf/k6/lib/profiles.js imports nothing of k6's, so Node can
// run it).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { maxVusOf, optionsFor } from "../k6/lib/profiles.js";
import { gate } from "./fixtures.mjs";

describe("optionsFor", () => {
  it("sets its thresholds on the profile's own requests, never those of setup() (ST-034)", () =>
    assert.deepEqual(optionsFor("smoke", gate, "search", ["en", "kn"]).thresholds, {
      "http_reqs{scenario:default}": ["count>0"],
      "http_req_duration{scenario:default}": ["p(95)<500"],
      "http_req_failed{scenario:default}": ["rate<0.01"],
      "http_req_duration{kind:en}": ["p(95)<500"],
      "http_req_duration{kind:kn}": ["p(95)<500"],
    }));

  it("judges each filter set's p95 and reports its two metrics without judging them (DEC-026 item 5)", () => {
    const { thresholds } = optionsFor("smoke", gate, "search", [], ["stock"]);
    assert.deepEqual(thresholds["http_req_duration{filterSet:stock}"], ["p(95)<500"]);
    // k6 writes a submetric only for a threshold: these always hold.
    assert.deepEqual(thresholds["search_no_results{filterSet:stock}"], ["rate>=0"]);
    assert.deepEqual(thresholds["search_radius_km{filterSet:stock}"], ["p(95)>=0"]);
  });

  it("names every profile's k6 scenario default, which those metrics are read by", () => {
    for (const profile of ["baseline", "steady-30"])
      assert.deepEqual(
        Object.keys(optionsFor(profile, gate, "search", []).scenarios),
        ["default"],
        profile,
      );
    // k6 gives a profile of virtual users that name itself.
    for (const profile of ["smoke", "warmup", "plans"])
      assert.equal(optionsFor(profile, gate, "search", []).scenarios, undefined, profile);
  });

  it("holds a steady profile's rate from start to end (run.sh --rates)", () => {
    const { executor, rate, timeUnit, duration } = optionsFor("steady-30", gate, "search", [])
      .scenarios.default;
    assert.deepEqual(
      { executor, rate, timeUnit, duration },
      { executor: "constant-arrival-rate", rate: 30, timeUnit: "1s", duration: "45s" },
    );
  });

  it("refuses an unknown profile, naming those there are", () =>
    assert.throws(
      () => optionsFor("steady-fast", gate, "search", []),
      /Unknown PERF_PROFILE "steady-fast"; use one of: smoke, .*baseline, steady-<rate>/,
    ));
});

describe("maxVusOf", () => {
  it("is the most virtual users a profile runs at once, each needing a signed-in user", () =>
    assert.deepEqual(["smoke", "baseline", "steady-30"].map(maxVusOf), [5, 100, 100]));

  it("refuses an unknown profile", () =>
    assert.throws(() => maxVusOf("peak"), /Unknown PERF_PROFILE "peak"/));
});
