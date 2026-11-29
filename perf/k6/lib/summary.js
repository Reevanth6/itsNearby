// Writes the raw k6 summary to /perf/out/<scenario>.json for perf/record.mjs,
// plus a short console report.

function line(name, values) {
  const [p50, p95, p99] = ["p(50)", "p(95)", "p(99)"].map((stat) => values[stat].toFixed(1));
  return `${name}: p50 ${p50} ms, p95 ${p95} ms, p99 ${p99} ms`;
}

export function summaryWriter(scenario) {
  return function handleSummary(data) {
    const report = Object.entries(data.metrics)
      .filter(([name]) => name.startsWith("http_req_duration"))
      .map(([name, metric]) => line(name, metric.values));
    const failedRate = data.metrics.http_req_failed.values.rate;
    const requestsPerSecond = data.metrics.http_reqs.values.rate.toFixed(1);
    report.push(`requests/s: ${requestsPerSecond}, failed: ${(failedRate * 100).toFixed(2)}%`);
    return {
      stdout: `\n${scenario}\n  ${report.join("\n  ")}\n`,
      [`/perf/out/${scenario}.json`]: JSON.stringify(data, null, 2),
    };
  };
}
