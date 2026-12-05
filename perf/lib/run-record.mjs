// Turns a k6 handleSummary() export into a run record (perf/history/<scenario>/<date>_<sha>.json).

const durationMetric = "http_req_duration";
const queryKindSubmetricPattern = /^http_req_duration\{kind:([a-z_]+)\}$/;

function roundToTenth(value) {
  return Math.round(value * 10) / 10;
}

function requireMetric(summary, metricName) {
  const metric = summary.metrics?.[metricName];
  if (!metric) throw new Error(`k6 summary has no "${metricName}" metric; did any request run?`);
  return metric.values;
}

function latencyFrom(values) {
  return {
    p50: roundToTenth(values["p(50)"]),
    p95: roundToTenth(values["p(95)"]),
    p99: roundToTenth(values["p(99)"]),
  };
}

/**
 * p95 per query kind, from submetrics tagged `kind` (a script must set a threshold on each), in kind
 * order: k6 lists metrics in no fixed order, and a stable order keeps reruns' diffs to the numbers.
 * Kinds compare by code unit, not by the host's collation, so every machine writes the same order.
 */
export function latencyByQueryKind(summary) {
  const p95EntriesByKind = [];
  for (const [metricName, metric] of Object.entries(summary.metrics)) {
    const match = queryKindSubmetricPattern.exec(metricName);
    if (match) p95EntriesByKind.push([match[1], { p95: roundToTenth(metric.values["p(95)"]) }]);
  }
  // No 0 case: each kind is its own submetric, so the sort never compares two equal kinds.
  const kindOrder = ([firstKind], [secondKind]) => (firstKind < secondKind ? -1 : 1);
  return Object.fromEntries(p95EntriesByKind.sort(kindOrder));
}

/**
 * @param summary k6 summary data (`handleSummary(data)` argument, saved as JSON)
 * @param metadata { scenario, profile, environment, searchEngine, gitSha, date, dataset }
 */
export function toRunRecord(summary, metadata) {
  const durationValues = requireMetric(summary, durationMetric);
  return {
    scenario: metadata.scenario,
    profile: metadata.profile,
    date: metadata.date,
    gitSha: metadata.gitSha,
    environment: metadata.environment,
    searchEngine: metadata.searchEngine,
    dataset: metadata.dataset,
    latencyMs: latencyFrom(durationValues),
    rps: roundToTenth(requireMetric(summary, "http_reqs").rate),
    errorRate: requireMetric(summary, "http_req_failed").rate,
    byQueryKind: latencyByQueryKind(summary),
  };
}

/** History file name: <YYYY-MM-DD>_<sha>.json (date in UTC). */
export function recordFileName(run) {
  return `${run.date.slice(0, 10)}_${run.gitSha}.json`;
}
