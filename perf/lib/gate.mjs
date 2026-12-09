// Performance regression gate (NFR-01/02/13; developer performance-testing reference).
// Pure functions: no file or process access, so every rule is unit-tested.
// Also imported by k6 (perf/k6/lib/profiles.js): plain ECMAScript only, so no node: imports and
// no process, fs or other Node-only APIs. Only k6 would break, and unit tests would not notice.

/** @typedef {Record<string, number>} Dataset row counts by table (perf/run.sh: searchDocuments,
 *   offers, categories, localities) */
/** @typedef {{ scenario: string, profile: string, environment: string, searchEngine: string,
 *   date: string, gitSha: string, dataset: Dataset,
 *   latencyMs: { p50: number, p95: number, p99: number },
 *   rps: number, errorRate: number, probeFallbackRate?: number, skippedWorkRate?: number }} RunRecord
 *   probeFallbackRate: search only (perf/run.sh), the share of requests that fell back to 10 km
 *   after a slow probe (07 SR-7). skippedWorkRate: the share of requests whose best-effort work
 *   failed or was cut off by its timeout (ST-033). */

/**
 * Shares of requests counted in the API log by perf/run.sh, each failing the gate above its limit:
 * they make an answer fast by doing less, so p95 alone would pass them. A run or a gate file
 * without the numbers must not switch a check off.
 */
const loggedShares = [
  {
    // ST-032: a search that fell back after a slow probe is fast and wrong.
    rate: "probeFallbackRate",
    limit: "probeFallbackRateFail",
    scenarios: "probeFallbackScenarios",
    counted: "probe fallbacks",
    option: "--probe-fallbacks",
    happened: "fell back after a slow probe",
  },
  {
    // ST-033: recents left out of suggestions, a search not kept in the history or not counted
    // as a zero-result search, each failed or cut off by its timeout.
    rate: "skippedWorkRate",
    limit: "skippedWorkRateFail",
    scenarios: "skippedWorkScenarios",
    counted: "skipped work",
    option: "--skipped-work",
    happened: "skipped best-effort work",
  },
];

export const Verdict = Object.freeze({
  fail: "fail",
  warn: "warn",
  ok: "ok",
  improved: "improved",
});

/** The failure for one of {@link loggedShares}, or null when the run is within its limit. */
function loggedShareFailure(run, gate, share) {
  const rate = run[share.rate];
  const limit = gate[share.limit];
  if (rate !== undefined && typeof limit !== "number")
    throw new Error(`The gate has no ${share.limit} for a run with ${share.counted}`);
  if (!Array.isArray(gate[share.scenarios]))
    throw new Error(
      `The gate's ${share.scenarios} must list the scenarios that count ${share.counted}`,
    );
  if (rate === undefined && gate[share.scenarios].includes(run.scenario))
    throw new Error(`A ${run.scenario} run must carry its ${share.counted} (${share.option})`);
  if (!(rate > limit)) return null;
  return `${(rate * 100).toFixed(2)}% of requests ${share.happened} (over ${limit * 100}%)`;
}

/** Median of a non-empty list of numbers. */
export function median(values) {
  const sorted = [...values].sort((first, second) => first - second);
  const middle = Math.floor(sorted.length / 2);
  return sorted.length % 2 === 1 ? sorted[middle] : (sorted[middle - 1] + sorted[middle]) / 2;
}

/** Order-of-magnitude band of a row count, so 20 000 and 2 crore documents are never compared. */
export function sizeBand(rowCount) {
  return rowCount > 0 ? Math.floor(Math.log10(rowCount)) + 1 : 0;
}

/**
 * Two datasets are the same size when every counted table is in the same band. A scenario is as
 * fast as the tables it reads: seeding the launch catalog took categories from 9 to 379 while
 * search documents stayed at 0 (ST-023). A table an older record didn't count is taken as empty.
 */
export function haveSameSizeDatasets(dataset, previousDataset) {
  const tables = new Set([...Object.keys(dataset), ...Object.keys(previousDataset)]);
  return [...tables].every(
    (table) => sizeBand(dataset[table] ?? 0) === sizeBand(previousDataset[table] ?? 0),
  );
}

/** Runs are comparable only with the same profile, environment, engine and dataset size. */
export function isComparable(run, previousRun) {
  return (
    run.scenario === previousRun.scenario &&
    run.profile === previousRun.profile &&
    run.environment === previousRun.environment &&
    run.searchEngine === previousRun.searchEngine &&
    haveSameSizeDatasets(run.dataset, previousRun.dataset)
  );
}

export function p95TargetFor(scenario, gate) {
  return gate.p95TargetMs[scenario] ?? gate.p95TargetMs.default;
}

/** Marks a run of uncommitted code (perf/run.sh appends it to the sha). */
export const dirtyShaSuffix = "-dirty";

/**
 * Failed runs and runs of uncommitted code never join the baseline. Otherwise a regression
 * re-run on a few days would become the median and then pass the gate.
 */
export function isBaselineCandidate(previousRun) {
  return previousRun.verdict !== Verdict.fail && !previousRun.gitSha.endsWith(dirtyShaSuffix);
}

/** The last `comparableRunCount` comparable baseline runs before this one, oldest first. */
export function baselineRuns(run, history, gate) {
  return history
    .filter((previousRun) => previousRun.date < run.date && isComparable(run, previousRun))
    .filter(isBaselineCandidate)
    .sort((first, second) => first.date.localeCompare(second.date))
    .slice(-gate.comparableRunCount);
}

/**
 * Evaluates a run against the NFR target and the rolling median of comparable runs.
 * @returns {{ verdict: string, p95TargetMs: number, baselineMedianP95Ms: number | null,
 *   changePercent: number | null, reasons: string[] }}
 */
export function evaluateRun(run, history, gate) {
  const p95TargetMs = p95TargetFor(run.scenario, gate);
  const baseline = baselineRuns(run, history, gate);
  const baselineMedianP95Ms =
    baseline.length > 0 ? median(baseline.map((previousRun) => previousRun.latencyMs.p95)) : null;
  const changePercent =
    baselineMedianP95Ms === null
      ? null
      : ((run.latencyMs.p95 - baselineMedianP95Ms) / baselineMedianP95Ms) * 100;

  const failures = [];
  const warnings = [];
  if (run.latencyMs.p95 > p95TargetMs)
    failures.push(`p95 ${run.latencyMs.p95} ms is over the ${p95TargetMs} ms target`);
  if (changePercent !== null && changePercent > gate.regressionFailPercent) {
    failures.push(
      `p95 regressed ${formatPercent(changePercent)} against the median of ${baseline.length} runs`,
    );
  } else if (changePercent !== null && changePercent > gate.regressionWarnPercent) {
    warnings.push(
      `p95 is ${formatPercent(changePercent)} worse than the median of ${baseline.length} runs`,
    );
  }
  // Failed requests are fast, so a high error rate makes the latency meaningless: fail, don't warn.
  const errorRateText = `error rate ${(run.errorRate * 100).toFixed(2)}%`;
  if (run.errorRate > gate.errorRateFail)
    failures.push(`${errorRateText} is over ${gate.errorRateFail * 100}%`);
  else if (run.errorRate > gate.errorRateWarn) warnings.push(`${errorRateText} is high`);
  for (const share of loggedShares) {
    const failure = loggedShareFailure(run, gate, share);
    if (failure !== null) failures.push(failure);
  }

  const isImprovement = changePercent !== null && changePercent < -gate.improvementPercent;
  const verdict = chooseVerdict(failures, warnings, isImprovement);
  return {
    verdict,
    p95TargetMs,
    baselineMedianP95Ms,
    changePercent,
    reasons: [...failures, ...warnings],
  };
}

function chooseVerdict(failures, warnings, isImprovement) {
  if (failures.length > 0) return Verdict.fail;
  if (warnings.length > 0) return Verdict.warn;
  return isImprovement ? Verdict.improved : Verdict.ok;
}

export function formatPercent(changePercent) {
  const sign = changePercent > 0 ? "+" : "";
  return `${sign}${changePercent.toFixed(1)}%`;
}

/** One TRENDS.md row: date, sha, scenario, profile, engine, p95 (median, change), verdict, note. */
export function trendsRow(run, evaluation, note) {
  const comparison =
    evaluation.baselineMedianP95Ms === null
      ? "no baseline"
      : `median ${evaluation.baselineMedianP95Ms}, ${formatPercent(evaluation.changePercent)}`;
  const cells = [
    run.date.slice(0, 10),
    run.gitSha,
    run.scenario,
    `${run.profile} @ ${run.environment}`,
    run.searchEngine,
    `p95 ${run.latencyMs.p95} (${comparison})`,
    evaluation.verdict,
    note || evaluation.reasons.join("; "),
  ];
  return `| ${cells.join(" | ")} |`;
}
