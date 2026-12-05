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
      byQueryKind: { en: { p95: 6.9 }, kn: { p95: 7 } },
    });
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

  it("lists the kinds in order, whatever order k6 wrote them in", () => {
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

  it("orders kinds by code unit, not by the host's collation", (t) => {
    t.mock.method(String.prototype, "localeCompare", () => {
      throw new Error("host collation used");
    });
    const summary = k6Summary();
    const { "http_req_duration{kind:en}": english, ...otherMetrics } = summary.metrics;
    summary.metrics = {
      "http_req_duration{kind:typo}": english,
      ...otherMetrics,
      "http_req_duration{kind:en}": english,
    };

    assert.deepEqual(Object.keys(latencyByQueryKind(summary)), ["en", "kn", "typo"]);
  });
});

describe("recordFileName", () => {
  it("is the UTC date and the git sha", () =>
    assert.equal(recordFileName(runRecord()), "2026-12-10_abc1234.json"));
});
