// What a k6 run leaves for perf/record.mjs (perf/k6/lib/summary.js imports nothing of k6's, so Node
// can run it).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { summaryWriter, timedSetup } from "../k6/lib/summary.js";
import { k6Summary, k6SummaryOfFailedSetup } from "./fixtures.mjs";

/** What k6 hands to handleSummary: a summary with setup()'s data in place of its duration. */
function k6Data(summary, setupData) {
  const { setupMs, ...data } = summary;
  return { ...data, setup_data: setupData };
}

function writtenSummary(files) {
  return JSON.parse(files["/perf/out/search.json"]);
}

describe("summaryWriter", () => {
  it("keeps how long setup() took, never its data: access tokens, in files CI uploads", () => {
    const data = k6Data(k6Summary(), { tokens: ["access-token"], setupMs: 10_000 });

    const files = summaryWriter("search")(data);

    assert.deepEqual(writtenSummary(files), k6Summary());
    assert.doesNotMatch(files["/perf/out/search.json"], /access-token/);
  });

  it("reports the profile's own requests and each query kind", () => {
    const { stdout } = summaryWriter("search")(k6Data(k6Summary(), { setupMs: 10_000 }));

    assert.deepEqual(stdout.trim().split(/\n\s*/), [
      "search",
      "http_req_duration{scenario:default}: p50 3.6 ms, p95 6.9 ms, p99 9.8 ms",
      "http_req_duration{kind:en}: p50 3.6 ms, p95 6.9 ms, p99 9.8 ms",
      "http_req_duration{kind:kn}: p50 3.6 ms, p95 7.0 ms, p99 9.8 ms",
      "requests/s: 1148.3, failed: 0.00%",
    ]);
  });

  it("reports each filter set's latency too, but not its two reported-only metrics (DEC-026 item 5)", () => {
    const summary = k6Summary();
    const stockTrend = { type: "trend", values: { "p(50)": 40, "p(95)": 212.46, "p(99)": 300 } };
    summary.metrics["http_req_duration{filterSet:stock}"] = stockTrend;
    summary.metrics["search_radius_km{filterSet:stock}"] = stockTrend;

    const { stdout } = summaryWriter("search-filters")(k6Data(summary, { setupMs: 10_000 }));

    assert.match(stdout, /\n {2}http_req_duration\{filterSet:stock\}: p50 40\.0 ms, p95 212\.5 ms/);
    assert.doesNotMatch(stdout, /search_radius_km/);
  });

  it("takes a run without setup(), or one whose setup() threw, as having taken none", () => {
    for (const summary of [k6Summary(), k6SummaryOfFailedSetup()])
      assert.equal(writtenSummary(summaryWriter("search")(k6Data(summary, undefined))).setupMs, 0);
  });

  it("refuses data from a setup() that doesn't say how long it took", () =>
    assert.throws(
      () => summaryWriter("search")(k6Data(k6Summary(), { tokens: [] })),
      /setup\(\) must say how long it took: wrap it in timedSetup/,
    ));
});

describe("timedSetup", () => {
  it("adds how long the preparation took to what it returns", (context) => {
    context.mock.timers.enable({ apis: ["Date"], now: 1_000 });
    const setup = timedSetup(() => {
      context.mock.timers.tick(2_500);
      return { tokens: ["access-token"] };
    });

    assert.deepEqual(setup(), { tokens: ["access-token"], setupMs: 2_500 });
  });
});
