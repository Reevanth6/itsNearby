// Turns a k6 summary (perf/k6/lib/summary.js) into a run record
// (perf/history/<scenario>/<time>_<sha>.json).
// Also imported by k6 (profiles.js, summary.js), like gate.mjs: no node: imports.

/**
 * k6's tag on the requests a profile sends, which those of setup() don't carry: a signed-in
 * scenario's sign-ins and searches are no part of what it measures (ST-034). k6 names the scenario
 * of a profile of virtual users `default`, and profiles.js gives every other profile's that name. A
 * summary holds a tagged metric only when the script set a threshold on it, as profiles.js does.
 */
export const ownRequestsTag = "{scenario:default}";

const queryKindSubmetricPattern = /^http_req_duration\{kind:([a-z_]+)\}$/;
const filterSetSubmetricPattern =
  /^(http_req_duration|search_no_results|search_radius_km)\{filterSet:([a-z_]+)\}$/;

export function roundToTenth(value) {
  return Math.round(value * 10) / 10;
}

/** The values of a k6 metric over the profile's own requests. */
function ownRequestsMetric(summary, metricName) {
  const taggedName = `${metricName}${ownRequestsTag}`;
  const metric = summary.metrics[taggedName];
  if (!metric)
    throw new Error(
      `k6 summary has no "${taggedName}" metric; did the script set a threshold on it?`,
    );
  return metric.values;
}

/** The profile's own requests a second, over the part of the run after setup(). */
export function ownRequestsPerSecond(summary) {
  const profileMs = summary.state.testRunDurationMs - summary.setupMs;
  return ownRequestsMetric(summary, "http_reqs").count / (profileMs / 1000);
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
  return Object.fromEntries(kindP95Entries.sort(byName));
}

/** Orders [name, value] entries by name, by code unit, so every machine writes the same order. */
function byName([firstName], [secondName]) {
  return Number(firstName > secondName) - Number(firstName < secondName);
}

/** What each of a filter set's three submetrics gives its record entry. */
const filterSetFields = {
  http_req_duration: (values) => ({ p95: roundToTenth(values["p(95)"]) }),
  search_no_results: (values) => ({ noResultRate: values.rate }),
  search_radius_km: (values) => ({
    radiusKm: { p50: roundToTenth(values["p(50)"]), p95: roundToTenth(values["p(95)"]) },
  }),
};

/**
 * Per filter set of search-filters.js (DEC-026 item 5): its p95, its share of answers with no
 * results and the radius the answers used, in set order; empty for a scenario without the tag.
 */
export function measuresByFilterSet(summary) {
  const measures = {};
  for (const [metricName, metric] of Object.entries(summary.metrics)) {
    const match = filterSetSubmetricPattern.exec(metricName);
    if (!match) continue;
    const [, baseMetric, filterSet] = match;
    measures[filterSet] = { ...measures[filterSet], ...filterSetFields[baseMetric](metric.values) };
  }
  return Object.fromEntries(Object.entries(measures).sort(byName));
}

/**
 * How many iterations the run finished (k6 doesn't count those cut off at its end). None when
 * setup() stopped the run: k6 then gives the profile's own latency as 0, which must never be
 * recorded (ST-034).
 */
function finishedIterationCountOf(summary) {
  const finishedCount = summary.metrics.iterations?.values.count ?? 0;
  if (finishedCount === 0)
    throw new Error("k6 finished no iteration, so the run measured nothing; did its setup fail?");
  return finishedCount;
}

/**
 * The share of an arrival-rate profile's iterations (`baseline`, `steady-<rate>`) that k6 dropped
 * because every virtual user was busy: the run then sent less than its rate, so its latency
 * measured a lighter load than the profile names (ST-034: the first 5-lakh search baseline sent
 * 13.8 of 50 req/s). k6 reports the metric only once it drops one; a profile of fixed users (smoke)
 * never does.
 */
function droppedIterationRateOf(summary) {
  const droppedCount = summary.metrics.dropped_iterations?.values.count ?? 0;
  return droppedCount / (droppedCount + finishedIterationCountOf(summary));
}

/** The milliseconds of CPU time a request took in each container, from its total over the run. */
function cpuMsPerRequestOf(cpuUsec, requestCount) {
  return Object.fromEntries(
    Object.entries(cpuUsec).map(([container, usec]) => [
      container,
      roundToTenth(usec / 1000 / requestCount),
    ]),
  );
}

/**
 * @param summary the k6 summary perf/k6/lib/summary.js wrote
 * @param metadata { scenario, profile, environment, searchEngine, gitSha, date, dataset,
 *   probeFallbacks?, skippedWork?, cpuUsec?, role?, session?, acceptedRegression? } probeFallbacks:
 *   search only, the requests that fell back after a slow probe; skippedWork: the requests whose
 *   best-effort work its timeout cut off (ST-033); cpuUsec: the CPU time each container used over
 *   the run, in microseconds (ST-034); role and session: a `perf/run.sh --control` or `--rates`
 *   run; acceptedRegression: the owner's decision accepting a slowdown (DEC-022)
 */
export function toRunRecord(summary, metadata) {
  const droppedIterationRate = droppedIterationRateOf(summary);
  const requestCount = ownRequestsMetric(summary, "http_reqs").count;
  const probeFallbacks =
    metadata.probeFallbacks === undefined
      ? {}
      : { probeFallbackRate: metadata.probeFallbacks / requestCount };
  const skippedWork =
    metadata.skippedWork === undefined
      ? {}
      : { skippedWorkRate: metadata.skippedWork / requestCount };
  const cpuTime =
    metadata.cpuUsec === undefined
      ? {}
      : { cpuMsPerRequest: cpuMsPerRequestOf(metadata.cpuUsec, requestCount) };
  const optionalFields = Object.fromEntries(
    ["role", "session", "acceptedRegression"]
      .filter((field) => metadata[field] !== undefined)
      .map((field) => [field, metadata[field]]),
  );
  const filterSets = measuresByFilterSet(summary);
  const byFilterSet = Object.keys(filterSets).length === 0 ? {} : { byFilterSet: filterSets };
  return {
    scenario: metadata.scenario,
    profile: metadata.profile,
    date: metadata.date,
    gitSha: metadata.gitSha,
    environment: metadata.environment,
    searchEngine: metadata.searchEngine,
    dataset: metadata.dataset,
    latencyMs: latencyFrom(ownRequestsMetric(summary, "http_req_duration")),
    rps: roundToTenth(ownRequestsPerSecond(summary)),
    errorRate: ownRequestsMetric(summary, "http_req_failed").rate,
    droppedIterationRate,
    ...probeFallbacks,
    ...skippedWork,
    ...cpuTime,
    ...optionalFields,
    byQueryKind: latencyByQueryKind(summary),
    ...byFilterSet,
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
