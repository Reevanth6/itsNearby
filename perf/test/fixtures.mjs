// Shared test data for the perf harness tests.

export const gate = {
  p95TargetMs: { search: 500, suggestions: 150, default: 300 },
  regressionFailPercent: 10,
  regressionWarnPercent: 5,
  improvementPercent: 10,
  errorRateWarn: 0.005,
  errorRateFail: 0.01,
  droppedIterationRateFail: 0.01,
  probeFallbackRateFail: 0.01,
  probeFallbackScenarios: ["search"],
  skippedWorkRateFail: 0.01,
  skippedWorkScenarios: ["suggestions-signed-in"],
  comparableRunCount: 5,
};

/** A run record; override any field. */
export function runRecord(overrides = {}) {
  return {
    scenario: "localities",
    profile: "smoke",
    environment: "local",
    searchEngine: "postgres",
    date: "2026-12-10T02:00:00.000Z",
    gitSha: "abc1234",
    dataset: { searchDocuments: 0 },
    latencyMs: { p50: 4, p95: 100, p99: 150 },
    rps: 50,
    errorRate: 0,
    byQueryKind: {},
    ...overrides,
  };
}

/** Earlier comparable runs with the given p95 values, one day apart, oldest first. */
export function historyWithP95(p95Values) {
  return p95Values.map((p95, index) =>
    runRecord({
      date: `2026-12-0${index + 1}T02:00:00.000Z`,
      gitSha: `sha${index}`,
      latencyMs: { p50: 4, p95, p99: 150 },
    }),
  );
}

/**
 * Minimal summary of a k6 run as perf/k6/lib/summary.js writes it, with the metrics the harness
 * reads: 68,899 requests of the profile's own in 60 s, with this p95. setup() took 10 s before them
 * and its 1,200 requests (sign-ins and searches, some refused) are in the untagged metrics only, as
 * in a signed-in scenario, so a test that reads those sees other numbers (ST-034).
 */
export function k6Summary({ p95 = 6.8957 } = {}) {
  const trend = (trendP95) => ({
    type: "trend",
    values: { "p(50)": 3.64, "p(95)": trendP95, "p(99)": 9.81 },
  });
  return {
    state: { testRunDurationMs: 70_000 },
    setupMs: 10_000,
    metrics: {
      http_req_duration: trend(51.5),
      "http_req_duration{scenario:default}": trend(p95),
      "http_req_duration{kind:en}": trend(6.9),
      "http_req_duration{kind:kn}": trend(7.04),
      "http_req_duration{expected_response:true}": trend(51.4),
      http_reqs: { type: "counter", values: { rate: 1001.4143, count: 70_099 } },
      "http_reqs{scenario:default}": { type: "counter", values: { rate: 984.2714, count: 68_899 } },
      http_req_failed: { type: "rate", values: { rate: 0.0001, passes: 7, fails: 70_092 } },
      "http_req_failed{scenario:default}": {
        type: "rate",
        values: { rate: 0, passes: 0, fails: 68_899 },
      },
      iterations: { type: "counter", values: { rate: 984.2714, count: 68_899 } },
    },
  };
}

/** The summary of a run whose setup() threw: k6 gives the profile's own metrics as zeros. */
export function k6SummaryOfFailedSetup() {
  const summary = k6Summary({ p95: 0 });
  summary.metrics["http_reqs{scenario:default}"].values = { rate: 0, count: 0 };
  delete summary.metrics.iterations;
  return summary;
}
