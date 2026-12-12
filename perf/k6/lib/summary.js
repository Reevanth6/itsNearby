// Writes the k6 summary to /perf/out/<scenario>.json for perf/record.mjs, plus a short console report.
import { ownRequestsPerSecond, ownRequestsTag } from "../../lib/run-record.mjs";

/**
 * setup() for a script that prepares its requests first: what `prepare` returns, and how long it took, which
 * summaryWriter keeps so the run's requests a second leave it out (ST-034).
 */
export function timedSetup(prepare) {
  return function setup() {
    const startedAt = Date.now();
    return { ...prepare(), setupMs: Date.now() - startedAt };
  };
}

/** None for a script without setup(), or whose setup() threw: k6 then has no data from it. */
function setupMsOf(setupData) {
  if (setupData === undefined) return 0;
  if (setupData.setupMs === undefined)
    throw new Error(
      "setup() must say how long it took: wrap it in timedSetup (perf/k6/lib/summary.js)",
    );
  return setupData.setupMs;
}

function line(name, values) {
  const [p50, p95, p99] = ["p(50)", "p(95)", "p(99)"].map((stat) => values[stat].toFixed(1));
  return `${name}: p50 ${p50} ms, p95 ${p95} ms, p99 ${p99} ms`;
}

function isReported(metricName) {
  return (
    metricName === `http_req_duration${ownRequestsTag}` ||
    metricName.startsWith("http_req_duration{kind:") ||
    metricName.startsWith("http_req_duration{filterSet:")
  );
}

export function summaryWriter(scenario) {
  return function handleSummary(data) {
    // setup()'s data stays out: a signed-in scenario's holds its users' access tokens, and CI uploads perf/out.
    const { setup_data: setupData, ...measured } = data;
    const summary = { ...measured, setupMs: setupMsOf(setupData) };
    const report = Object.entries(summary.metrics)
      .filter(([name]) => isReported(name))
      .map(([name, metric]) => line(name, metric.values));
    const failedRate = summary.metrics[`http_req_failed${ownRequestsTag}`].values.rate;
    const requestsPerSecond = ownRequestsPerSecond(summary).toFixed(1);
    report.push(`requests/s: ${requestsPerSecond}, failed: ${(failedRate * 100).toFixed(2)}%`);
    return {
      stdout: `\n${scenario}\n  ${report.join("\n  ")}\n`,
      [`/perf/out/${scenario}.json`]: JSON.stringify(summary, null, 2),
    };
  };
}
