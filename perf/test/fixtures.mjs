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

/** Minimal k6 handleSummary() data with the metrics the harness reads. */
export function k6Summary() {
  const trend = (p95) => ({
    type: "trend",
    values: { "p(50)": 3.64, "p(95)": p95, "p(99)": 9.81 },
  });
  return {
    metrics: {
      http_req_duration: trend(6.8957),
      "http_req_duration{kind:en}": trend(6.9),
      "http_req_duration{kind:kn}": trend(7.04),
      "http_req_duration{expected_response:true}": trend(6.8),
      http_reqs: { type: "counter", values: { rate: 1148.2567, count: 68899 } },
      http_req_failed: { type: "rate", values: { rate: 0, passes: 0, fails: 68899 } },
      iterations: { type: "counter", values: { rate: 1148.2567, count: 68899 } },
    },
  };
}
