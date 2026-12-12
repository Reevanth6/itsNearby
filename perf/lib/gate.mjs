// Performance regression gate (NFR-01/02/13; developer performance-testing reference).
// Pure functions: no file or process access, so every rule is unit-tested.
// Also imported by k6 (perf/k6/lib/profiles.js): plain ECMAScript only, so no node: imports and
// no process, fs or other Node-only APIs. Only k6 would break, and unit tests would not notice.

/** @typedef {Record<string, number | string>} Dataset row counts by table (perf/run.sh:
 *   searchDocuments, offers, categories, localities), and `version`: the shape of
 *   perf/data/search-documents.sql, with "-stale-stock" after it for PERF_STALE_STOCK's variant */
/** @typedef {{ scenario: string, profile: string, environment: string, searchEngine: string,
 *   date: string, gitSha: string, dataset: Dataset,
 *   latencyMs: { p50: number, p95: number, p99: number },
 *   rps: number, errorRate: number, droppedIterationRate?: number, probeFallbackRate?: number,
 *   skippedWorkRate?: number, cpuMsPerRequest?: Record<string, number>, role?: string,
 *   session?: string, acceptedRegression?: string,
 *   byQueryKind: Record<string, { p95: number }>,
 *   byFilterSet?: Record<string, { p95: number, noResultRate: number,
 *     radiusKm: { p50: number, p95: number } }> }} RunRecord
 *   droppedIterationRate: the share of the profile's iterations k6 dropped for want of virtual
 *   users (ST-034; records from before it was kept carry none).
 *   probeFallbackRate: search only (perf/run.sh), the share of requests that fell back to 10 km
 *   after a slow probe (07 SR-7). skippedWorkRate: the share of requests whose best-effort work
 *   failed or was cut off by its timeout (ST-033). cpuMsPerRequest: the CPU time a request took in
 *   the `postgres` and `api` containers, not gated (ST-034). role and session: a run of
 *   `perf/run.sh --control` or `--rates` (see {@link RunRole}). acceptedRegression: the owner's
 *   decision accepting a slowdown (DEC-022). */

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
  // A relative regression the owner accepted (--accept-regression): later runs compare from here.
  accepted: "accepted",
  // A run of the parent sha in a `perf/run.sh --control` session: recorded, never gated.
  control: "control",
});

/**
 * The part a run plays in a session; it carries the session's id too.
 * - control, change: local runs drift about 30 % between days, so `perf/run.sh --control <sha>`
 *   runs the parent sha before and after the change on one stack (DEC-022). The change is judged
 *   against the session's control runs, not the history.
 * - step: one rate of a `perf/run.sh --rates` session, which looks for the rate a scenario gives
 *   out at (ST-034). Judged on the limits alone: near that rate p95 swings far more than the
 *   relative limits (365 ms to 3.1 s in three steps at one rate, DEC-024).
 */
export const RunRole = Object.freeze({ control: "control", change: "change", step: "step" });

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

/** The dataset key naming the generator's version rather than a table. */
const datasetVersionKey = "version";

/**
 * Two datasets are the same size when every counted table is in the same band. A scenario is as
 * fast as the tables it reads: seeding the launch catalog took categories from 9 to 379 while
 * search documents stayed at 0 (ST-023). A table an older record didn't count is taken as empty.
 */
export function haveSameSizeDatasets(dataset, previousDataset) {
  const tables = new Set([...Object.keys(dataset), ...Object.keys(previousDataset)]);
  tables.delete(datasetVersionKey);
  return [...tables].every(
    (table) => sizeBand(dataset[table] ?? 0) === sizeBand(previousDataset[table] ?? 0),
  );
}

/**
 * The version of the synthetic documents' shape; records from before it was counted are version 1
 * (ST-034 made it 2: hybrid shops, all price types, expired offers).
 */
export function datasetVersionOf(dataset) {
  return dataset[datasetVersionKey] ?? 1;
}

/**
 * Runs are comparable only with the same profile, environment, engine, dataset size and dataset
 * version: the same number of documents in another shape is another workload.
 */
export function isComparable(run, previousRun) {
  return (
    run.scenario === previousRun.scenario &&
    run.profile === previousRun.profile &&
    run.environment === previousRun.environment &&
    run.searchEngine === previousRun.searchEngine &&
    haveSameSizeDatasets(run.dataset, previousRun.dataset) &&
    datasetVersionOf(run.dataset) === datasetVersionOf(previousRun.dataset)
  );
}

export function p95TargetFor(scenario, gate) {
  return gate.p95TargetMs[scenario] ?? gate.p95TargetMs.default;
}

/** Marks a run of uncommitted code (perf/run.sh appends it to the sha). */
export const dirtyShaSuffix = "-dirty";

/**
 * Failed runs and runs of uncommitted code never join the baseline. Otherwise a regression
 * re-run on a few days would become the median and then pass the gate. Control runs don't either:
 * they measure an older sha, for one session's comparison only.
 */
export function isBaselineCandidate(previousRun) {
  return (
    previousRun.verdict !== Verdict.fail &&
    previousRun.role !== RunRole.control &&
    !previousRun.gitSha.endsWith(dirtyShaSuffix)
  );
}

function byDate(first, second) {
  return first.date.localeCompare(second.date);
}

/**
 * The usable control runs of a change run's session, oldest first; a change needs at least one. A
 * control that didn't measure the full work is left out: over the error-rate fail (failed requests
 * are fast: a parent missing an endpoint the script calls, or older code on a newer schema), over
 * a probe-fallback or skipped-work limit (fast answers that did less), or over the dropped
 * iteration limit (it sent less than its rate). Its p95 means nothing.
 */
export function controlRuns(run, history, gate) {
  const sessionControls = history
    .filter(
      (previousRun) =>
        previousRun.role === RunRole.control &&
        previousRun.session === run.session &&
        isComparable(run, previousRun),
    )
    .sort(byDate);
  const judgedControls = sessionControls.map((control) => ({
    control,
    failures: judgeMeasuredFullWork(control, gate).failures,
  }));
  const controls = judgedControls
    .filter(({ failures }) => failures.length === 0)
    .map(({ control }) => control);
  if (controls.length > 0) return controls;
  // Say why each one was left out: probe fallbacks near their 1 % limit make this a common case.
  const leftOut = judgedControls.map(
    ({ control, failures }) => `${control.date}: ${failures.join("; ")}`,
  );
  const leftOutText = leftOut.length > 0 ? `; left out: ${leftOut.join(", ")}` : "";
  throw new Error(
    `The ${run.scenario} change of session ${run.session} has no usable control runs${leftOutText}`,
  );
}

/**
 * The runs a run is judged against, oldest first. A change run: its session's control runs. Any
 * other run: the last `comparableRunCount` comparable baseline runs before it, starting no earlier
 * than the latest one that accepted a slowdown, so the runs before an accepted slowdown don't fail
 * it again.
 */
export function baselineRuns(run, history, gate) {
  if (run.role === RunRole.change) return controlRuns(run, history, gate);
  const candidates = history
    .filter((previousRun) => previousRun.date < run.date && isComparable(run, previousRun))
    .filter(isBaselineCandidate)
    .sort(byDate);
  // Only a run whose slowdown was actually accepted moves the start, not one that merely carried
  // the option.
  const latestAcceptance = candidates.findLastIndex(
    (previousRun) => previousRun.verdict === Verdict.accepted,
  );
  return candidates.slice(Math.max(latestAcceptance, 0)).slice(-gate.comparableRunCount);
}

/** What a run was compared with, stored in its record so the verdict explains itself. */
function baselineSummary(baseline, baselineMedianP95Ms, changePercent) {
  return {
    medianP95Ms: baselineMedianP95Ms,
    changePercent,
    runs: baseline.map((previousRun) => ({
      gitSha: previousRun.gitSha,
      date: previousRun.date,
      p95: previousRun.latencyMs.p95,
    })),
  };
}

/**
 * Evaluates a run against the NFR target and the median of its baseline runs (see
 * {@link baselineRuns}). A control run is never gated: its verdict is `control`.
 * @returns {{ verdict: string, p95TargetMs: number, baselineMedianP95Ms: number | null,
 *   changePercent: number | null, reasons: string[], baseline: object }}
 */
export function evaluateRun(run, history, gate) {
  const p95TargetMs = p95TargetFor(run.scenario, gate);
  const baseline = run.role === RunRole.control ? [] : baselineRuns(run, history, gate);
  const baselineMedianP95Ms =
    baseline.length > 0 ? median(baseline.map((previousRun) => previousRun.latencyMs.p95)) : null;
  const changePercent =
    baselineMedianP95Ms === null
      ? null
      : ((run.latencyMs.p95 - baselineMedianP95Ms) / baselineMedianP95Ms) * 100;
  const change = judgeChange(run, { baselineRunCount: baseline.length, changePercent }, gate);
  const measurement = judgeMeasuredFullWork(run, gate);
  const failures = [...judgeTarget(run, p95TargetMs), ...change.failures, ...measurement.failures];
  const warnings = [...change.warnings, ...measurement.warnings];

  const verdict =
    run.role === RunRole.control ? Verdict.control : chooseVerdict(failures, warnings, change);
  return {
    verdict,
    p95TargetMs,
    baselineMedianP95Ms,
    changePercent,
    reasons: [...failures, ...warnings],
    baseline: baselineSummary(baseline, baselineMedianP95Ms, changePercent),
  };
}

/**
 * Fails a run whose p95 is over the NFR target. When the run is within it, fails it for the query
 * kinds, and the filter sets of search-filters (DEC-026 item 5), that aren't, as the rest of the mix
 * can hide one slow part. k6 fails such a run too (the thresholds of profiles.js), but only the
 * gate's reasons stay in the record, and a step of --rates is judged by its record alone (ST-034).
 * @returns {string[]}
 */
function judgeTarget(run, p95TargetMs) {
  if (run.latencyMs.p95 > p95TargetMs)
    return [`p95 ${run.latencyMs.p95} ms is over the ${p95TargetMs} ms target`];
  return [
    ...slowPartsReason("query kinds", run.byQueryKind, p95TargetMs),
    ...slowPartsReason("filter sets", run.byFilterSet ?? {}, p95TargetMs),
  ];
}

/** The reason naming the parts of the mix (`partName`) whose p95 is over the target, if any. */
function slowPartsReason(partName, latencyByPart, p95TargetMs) {
  const slowParts = Object.entries(latencyByPart)
    .filter(([, latency]) => latency.p95 > p95TargetMs)
    .map(([part, latency]) => `${part} ${latency.p95} ms`);
  if (slowParts.length === 0) return [];
  return [`p95 is over the ${p95TargetMs} ms target for some ${partName}: ${slowParts.join(", ")}`];
}

/**
 * The relative change's failure or warning against the baseline, whether it is an improvement, and
 * whether a failing regression was accepted by the owner's decision (--accept-regression), which
 * makes it a warning instead. Nothing for a step, which is judged on the limits alone.
 * @returns {{ failures: string[], warnings: string[], isImprovement: boolean,
 *   isAcceptedRegression: boolean }}
 */
function judgeChange(run, { baselineRunCount, changePercent }, gate) {
  const noFinding = {
    failures: [],
    warnings: [],
    isImprovement: false,
    isAcceptedRegression: false,
  };
  if (changePercent === null || run.role === RunRole.step) return noFinding;
  if (changePercent < -gate.improvementPercent) return { ...noFinding, isImprovement: true };
  const runKind = run.role === RunRole.change ? "control run" : "run";
  const baselineName =
    baselineRunCount === 1 ? `1 ${runKind}` : `the median of ${baselineRunCount} ${runKind}s`;
  if (changePercent > gate.regressionFailPercent) {
    const regression = `p95 regressed ${formatPercent(changePercent)} against ${baselineName}`;
    // record.mjs never sends a change run with an acceptance; the gate stays general.
    if (run.acceptedRegression === undefined) return { ...noFinding, failures: [regression] };
    return {
      ...noFinding,
      warnings: [`${regression}, accepted: ${run.acceptedRegression}`],
      isAcceptedRegression: true,
    };
  }
  if (changePercent > gate.regressionWarnPercent)
    return {
      ...noFinding,
      warnings: [`p95 is ${formatPercent(changePercent)} worse than ${baselineName}`],
    };
  return noFinding;
}

/**
 * Whether the run measured the full work: the failures and warnings of its error rate, its dropped
 * iterations and its {@link loggedShares} (probe fallbacks, skipped work).
 * @returns {{ failures: string[], warnings: string[] }}
 */
function judgeMeasuredFullWork(run, gate) {
  const failures = [];
  const warnings = [];
  // Failed requests are fast, so a high error rate makes the latency meaningless: fail, don't warn.
  const errorRateText = `error rate ${(run.errorRate * 100).toFixed(2)}%`;
  if (run.errorRate > gate.errorRateFail)
    failures.push(`${errorRateText} is over ${gate.errorRateFail * 100}%`);
  else if (run.errorRate > gate.errorRateWarn) warnings.push(`${errorRateText} is high`);
  const droppedFailure = droppedIterationFailure(run, gate);
  if (droppedFailure !== null) failures.push(droppedFailure);
  for (const share of loggedShares) {
    const failure = loggedShareFailure(run, gate, share);
    if (failure !== null) failures.push(failure);
  }
  return { failures, warnings };
}

/**
 * The failure for a run that sent less than its profile's rate, or null (ST-034): its latency
 * measured a lighter load, so it would pass a saturated system. A record from before the rate was
 * kept carries none and is judged as before; a gate without the limit can't judge one that has it.
 */
function droppedIterationFailure(run, gate) {
  const rate = run.droppedIterationRate;
  if (rate === undefined) return null;
  const limit = gate.droppedIterationRateFail;
  if (typeof limit !== "number")
    throw new Error("The gate has no droppedIterationRateFail for a run with dropped iterations");
  if (!(rate > limit)) return null;
  return (
    `${(rate * 100).toFixed(2)}% of the profile's iterations were dropped (over ${limit * 100}%):` +
    " k6 ran out of virtual users, so the run sent less than its rate"
  );
}

function chooseVerdict(failures, warnings, { isImprovement, isAcceptedRegression }) {
  if (failures.length > 0) return Verdict.fail;
  if (isAcceptedRegression) return Verdict.accepted;
  if (warnings.length > 0) return Verdict.warn;
  return isImprovement ? Verdict.improved : Verdict.ok;
}

export function formatPercent(changePercent) {
  const sign = changePercent > 0 ? "+" : "";
  return `${sign}${changePercent.toFixed(1)}%`;
}

/** The p95 cell's comparison: the baseline median and change, or what the run had instead. */
function comparisonText(run, evaluation) {
  if (run.role === RunRole.control) return "control";
  if (evaluation.baselineMedianP95Ms === null) return "no baseline";
  const medianName = run.role === RunRole.change ? "control median" : "median";
  const change = formatPercent(evaluation.changePercent);
  return `${medianName} ${evaluation.baselineMedianP95Ms}, ${change}`;
}

/** A verdict with its reasons, as the tables show it ("fail: error rate 2.00% is over 1%"). */
export function verdictText({ verdict, reasons }) {
  return [verdict, reasons.join("; ")].filter(Boolean).join(": ");
}

/** A Markdown table row; a | in a cell (a note, an accepted decision's reason) is escaped. */
export function tableRow(cells) {
  return `| ${cells.map((cell) => String(cell).replaceAll("|", "\\|")).join(" | ")} |`;
}

/**
 * One TRENDS.md row: date, sha, scenario, profile, engine, p95 (median, change), verdict and note.
 * The note stays a cell of its own, by which trends-summary.sh finds a run's rows.
 */
export function trendsRow(run, evaluation, note) {
  const comparison = comparisonText(run, evaluation);
  return tableRow([
    run.date.slice(0, 10),
    run.gitSha,
    run.scenario,
    `${run.profile} @ ${run.environment}`,
    run.searchEngine,
    `p95 ${run.latencyMs.p95} (${comparison})`,
    verdictText(evaluation),
    note,
  ]);
}
