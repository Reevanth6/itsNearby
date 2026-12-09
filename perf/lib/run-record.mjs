// Turns a k6 handleSummary() export into a run record (perf/history/<scenario>/<time>_<sha>.json).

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
 * p95 per query kind, from submetrics tagged `kind` (a script must set a threshold on each), in
 * kind order: k6 lists metrics in no fixed order, and a stable order keeps reruns' diffs to the
 * numbers. Kinds compare by code unit, not by the host's collation, so every machine writes the
 * same order.
 */
export function latencyByQueryKind(summary) {
  const kindP95Entries = [];
  for (const [metricName, metric] of Object.entries(summary.metrics)) {
    const match = queryKindSubmetricPattern.exec(metricName);
    if (match) kindP95Entries.push([match[1], { p95: roundToTenth(metric.values["p(95)"]) }]);
  }
  const kindOrder = ([firstKind], [secondKind]) =>
    Number(firstKind > secondKind) - Number(firstKind < secondKind);
  return Object.fromEntries(kindP95Entries.sort(kindOrder));
}

/**
 * How many iterations the run finished (k6 doesn't count those cut off at its end). None when
 * setup() stopped the run: the summary is then of the setup's requests (the sign-ins of a signed-in
 * scenario), which must never be recorded as the scenario's (ST-034).
 */
function finishedIterationCountOf(summary) {
  const finishedCount = summary.metrics.iterations?.values.count ?? 0;
  if (finishedCount === 0)
    throw new Error("k6 finished no iteration, so the run measured nothing; did its setup fail?");
  return finishedCount;
}

/**
 * The share of an arrival-rate profile's iterations (`baseline`) that k6 dropped because every
 * virtual user was busy: the run then sent less than its rate, so its latency measured a lighter
 * load than the profile names (ST-034: the first 5-lakh search baseline sent 13.8 of 50 req/s).
 * k6 reports the metric only once it drops one; a profile of fixed users (smoke) never does.
 */
function droppedIterationRateOf(summary) {
  const droppedCount = summary.metrics.dropped_iterations?.values.count ?? 0;
  return droppedCount / (droppedCount + finishedIterationCountOf(summary));
}

/**
 * @param summary k6 summary data (`handleSummary(data)` argument, saved as JSON)
 * @param metadata { scenario, profile, environment, searchEngine, gitSha, date, dataset,
 *   probeFallbacks?, skippedWork?, role?, session?, acceptedRegression? } probeFallbacks: search
 *   only, the requests that fell back after a slow probe; skippedWork: the requests whose
 *   best-effort work its timeout cut off (ST-033); role and session: a `perf/run.sh --control` run;
 *   acceptedRegression: the owner's decision accepting a slowdown (DEC-022)
 */
export function toRunRecord(summary, metadata) {
  const durationValues = requireMetric(summary, durationMetric);
  const requests = requireMetric(summary, "http_reqs");
  const probeFallbacks =
    metadata.probeFallbacks === undefined
      ? {}
      : { probeFallbackRate: metadata.probeFallbacks / requests.count };
  const skippedWork =
    metadata.skippedWork === undefined
      ? {}
      : { skippedWorkRate: metadata.skippedWork / requests.count };
  const optionalFields = Object.fromEntries(
    ["role", "session", "acceptedRegression"]
      .filter((field) => metadata[field] !== undefined)
      .map((field) => [field, metadata[field]]),
  );
  return {
    scenario: metadata.scenario,
    profile: metadata.profile,
    date: metadata.date,
    gitSha: metadata.gitSha,
    environment: metadata.environment,
    searchEngine: metadata.searchEngine,
    dataset: metadata.dataset,
    latencyMs: latencyFrom(durationValues),
    rps: roundToTenth(requests.rate),
    errorRate: requireMetric(summary, "http_req_failed").rate,
    droppedIterationRate: droppedIterationRateOf(summary),
    ...probeFallbacks,
    ...skippedWork,
    ...optionalFields,
    byQueryKind: latencyByQueryKind(summary),
  };
}

/**
 * History file name: <YYYY-MM-DD>T<HHMMSS>Z_<sha>.json (UTC), so a rerun on the same day and sha
 * keeps both records (ST-034). Records named <YYYY-MM-DD>_<sha>.json before that are still read.
 */
export function recordFileName(run) {
  const time = run.date.slice(11, 19).replaceAll(":", "");
  return `${run.date.slice(0, 10)}T${time}Z_${run.gitSha}.json`;
}
