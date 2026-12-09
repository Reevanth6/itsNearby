// k6 summary → run record (developer performance-testing reference: Run record).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import { latencyByQueryKind, recordFileName, toRunRecord } from "../lib/run-record.mjs";
import { k6Summary, k6SummaryOfFailedSetup, runRecord } from "./fixtures.mjs";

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
  it("records the profile's own requests, never those of setup(), rounded to a tenth (ST-034)", () => {
    // The fixture's setup() took 10 of the run's 70 s, with slower requests, some of them refused.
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

  it("refuses a run that finished no iteration, so a failed setup() is never a fast run (ST-034)", () => {
    // The first signed-in baselines stopped at a 429 in setup(): k6 still wrote a summary, without
    // the iterations metric and with the profile's own p95 as 0.
    const stoppedInSetup = k6SummaryOfFailedSetup();
    // A threshold on iterations would make k6 report the metric even then, as 0.
    const countedNone = k6SummaryOfFailedSetup();
    countedNone.metrics.iterations = { type: "counter", values: { rate: 0, count: 0 } };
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

  it("records the CPU time a request took in each container when given (ST-034)", () => {
    const cpuUsec = { postgres: 68_899 * 89_960, api: 68_899 * 20_000 };
    const record = toRunRecord(k6Summary(), { ...metadata, cpuUsec });
    assert.deepEqual(record.cpuMsPerRequest, { postgres: 90, api: 20 });
    assert.equal("cpuUsec" in record, false);
    assert.equal("cpuMsPerRequest" in toRunRecord(k6Summary(), metadata), false);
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

  it("names a missing metric, such as one the script set no threshold on", () => {
    const summary = k6Summary();
    delete summary.metrics["http_req_failed{scenario:default}"];
    assert.throws(
      () => toRunRecord(summary, metadata),
      /no "http_req_failed\{scenario:default\}" metric; did the script set a threshold on it\?/,
    );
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
