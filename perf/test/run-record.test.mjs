// k6 summary → run record (developer performance-testing reference: Run record).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { latencyByQueryKind, recordFileName, toRunRecord } from "../lib/run-record.mjs";
import { k6Summary, runRecord } from "./fixtures.mjs";

const metadata = {
  scenario: "localities",
  profile: "smoke",
  environment: "local",
  searchEngine: "postgres",
  gitSha: "abc1234",
  date: "2026-12-10T02:00:00.000Z",
  dataset: { searchDocuments: 0, localities: 60 },
};

describe("toRunRecord", () => {
  it("copies the metadata and rounds latency, throughput and per-kind p95 to 0.1 ms", () => {
    assert.deepEqual(toRunRecord(k6Summary(), metadata), {
      ...metadata,
      latencyMs: { p50: 3.6, p95: 6.9, p99: 9.8 },
      rps: 1148.3,
      errorRate: 0,
      droppedIterationRate: 0,
      byQueryKind: { en: { p95: 6.9 }, kn: { p95: 7 } },
    });
  });

  it("records the share of iterations k6 dropped for want of virtual users (ST-034)", () => {
    // The first 5-lakh search baseline sent 13.8 of its 50 req/s; k6 adds the metric only then.
    const summary = k6Summary();
    summary.metrics.dropped_iterations = { type: "counter", values: { count: 300, rate: 0.4 } };
    summary.metrics.iterations = { type: "counter", values: { count: 700, rate: 1 } };
    assert.equal(toRunRecord(summary, metadata).droppedIterationRate, 0.3);
  });

  it("refuses a run that finished no iteration, so sign-ins are never recorded as searches (ST-034)", () => {
    // The first signed-in baselines stopped at a 429 in setup(): k6 still wrote a summary, of the
    // sign-in requests and without the iterations metric, recorded as p95 19.3 ms.
    const stoppedInSetup = k6Summary();
    delete stoppedInSetup.metrics.iterations;
    // A threshold on iterations would make k6 report the metric even then, as 0.
    const countedNone = k6Summary();
    countedNone.metrics.iterations.values.count = 0;
    for (const summary of [stoppedInSetup, countedNone])
      assert.throws(() => toRunRecord(summary, metadata), /finished no iteration.*setup/);
  });

  it("records the share of requests that fell back after a slow probe when given (search)", () => {
    const record = toRunRecord(k6Summary(), { ...metadata, probeFallbacks: 689 });
    assert.equal(record.probeFallbackRate, 689 / 68899);
    assert.equal("probeFallbacks" in record, false);
  });

  it("records the share of requests that skipped best-effort work when given (ST-033)", () => {
    const record = toRunRecord(k6Summary(), { ...metadata, skippedWork: 689 });
    assert.equal(record.skippedWorkRate, 689 / 68899);
    assert.equal("skippedWork" in record, false);
    assert.equal("skippedWorkRate" in toRunRecord(k6Summary(), metadata), false);
  });

  it("adds the role, session and accepted regression only when given (DEC-022)", () => {
    const plainRecord = toRunRecord(k6Summary(), metadata);
    for (const field of ["role", "session", "acceptedRegression"])
      assert.equal(Object.hasOwn(plainRecord, field), false, field);

    const controlRecord = toRunRecord(k6Summary(), {
      ...metadata,
      role: "control",
      session: "s1",
      acceptedRegression: "DEC-021: host noise",
    });
    assert.deepEqual(
      [controlRecord.role, controlRecord.session, controlRecord.acceptedRegression],
      ["control", "s1", "DEC-021: host noise"],
    );
  });

  it("explains a summary with no requests", () => {
    assert.throws(
      () => toRunRecord({}, metadata),
      /no "http_req_duration" metric; did any request run\?/,
    );
  });

  it("names the missing metric", () => {
    const summary = k6Summary();
    delete summary.metrics.http_req_failed;
    assert.throws(() => toRunRecord(summary, metadata), /no "http_req_failed" metric/);
  });
});

describe("latencyByQueryKind", () => {
  it("ignores submetrics that are not tagged with a query kind", () => {
    assert.deepEqual(Object.keys(latencyByQueryKind(k6Summary())), ["en", "kn"]);
  });

  it("lists the kinds in code-unit order without localeCompare, whatever k6's order", (t) => {
    // localeCompare follows the host's collation: two machines could write different orders.
    t.mock.method(String.prototype, "localeCompare", () => {
      throw new Error("host collation used");
    });
    const summary = k6Summary();
    const { "http_req_duration{kind:en}": english, ...otherMetrics } = summary.metrics;
    summary.metrics = {
      "http_req_duration{kind:typo}": english,
      "http_req_duration{kind:kn_typo}": english,
      ...otherMetrics,
      "http_req_duration{kind:en}": english,
    };

    assert.deepEqual(Object.keys(latencyByQueryKind(summary)), ["en", "kn", "kn_typo", "typo"]);
  });
});

describe("recordFileName", () => {
  it("is the UTC date and time and the git sha, so a rerun keeps its own file (ST-034)", () =>
    assert.equal(recordFileName(runRecord()), "2026-12-10T020000Z_abc1234.json"));
});
