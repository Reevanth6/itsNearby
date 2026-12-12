// perf/run.sh --rates (ST-034): holds a scenario at one rate after another to find where it gives
// out. The names of the k6 profiles that hold a rate, and the report over a run's steps.
// Also imported by k6 (perf/k6/lib/profiles.js), like gate.mjs: no node: imports.
import { tableRow, Verdict, verdictText } from "./gate.mjs";
import { roundToTenth } from "./run-record.mjs";

const steadyProfilePattern = /^steady-([1-9]\d*)$/;

/** The requests a second a steady profile holds ("steady-30": 30), or null for another profile. */
export function steadyRateOf(profileName) {
  const match = steadyProfilePattern.exec(profileName);
  return match === null ? null : Number(match[1]);
}

const notMeasured = "-";

function percentText(share) {
  return share === undefined ? notMeasured : `${roundToTenth(share * 100)} %`;
}

function cpuTimeText(cpuMs) {
  return cpuMs === undefined ? notMeasured : `${cpuMs} ms`;
}

/** How many CPUs a container kept busy: its CPU time per request times the requests a second. */
function cpusInUseText(cpuMs, requestsPerSecond) {
  return cpuMs === undefined ? notMeasured : `${roundToTenth((cpuMs * requestsPerSecond) / 1000)}`;
}

/** What went out of a step's rate: all of it but the iterations k6 dropped. */
function sentRateOf(step) {
  return roundToTenth(steadyRateOf(step.profile) * (1 - step.droppedIterationRate));
}

/** The report's columns: the heading and how it reads from a step's record. */
const columns = [
  ["Rate", (step) => `${steadyRateOf(step.profile)} req/s`],
  ["Sent", (step) => `${sentRateOf(step)} req/s`],
  ["p95", (step) => `${step.latencyMs.p95} ms`],
  ["Errors", (step) => percentText(step.errorRate)],
  ["Probe fallbacks", (step) => percentText(step.probeFallbackRate)],
  ["Skipped work", (step) => percentText(step.skippedWorkRate)],
  ["Postgres CPU per request", (step) => cpuTimeText(step.cpuMsPerRequest?.postgres)],
  ["Postgres CPUs in use", (step) => cpusInUseText(step.cpuMsPerRequest?.postgres, step.rps)],
  ["API CPU per request", (step) => cpuTimeText(step.cpuMsPerRequest?.api)],
  ["Verdict", verdictText],
];

/** The filter sets' columns (search-filters, DEC-026 item 5): the heading and how each reads. */
const filterSetColumns = [
  ["p95", (measures) => `${measures.p95} ms`],
  ["No results", (measures) => percentText(measures.noResultRate)],
  ["Radius p50", (measures) => `${measures.radiusKm.p50} km`],
  ["Radius p95", (measures) => `${measures.radiusKm.p95} km`],
];

/**
 * A second table for a scenario whose steps carry filter sets: a row per rate and set, as the
 * decision is per toggle and the first table mixes the sets. None for any other scenario.
 */
function filterSetLines(stepsByRate) {
  const stepsWithSets = stepsByRate.filter((step) => step.byFilterSet !== undefined);
  if (stepsWithSets.length === 0) return [];
  const headings = ["Rate", "Filter set", ...filterSetColumns.map(([heading]) => heading)];
  const rows = stepsWithSets.flatMap((step) =>
    Object.entries(step.byFilterSet).map(([filterSet, measures]) =>
      tableRow([
        `${steadyRateOf(step.profile)} req/s`,
        filterSet,
        ...filterSetColumns.map(([, cellOf]) => cellOf(measures)),
      ]),
    ),
  );
  return ["", tableRow(headings), `|${headings.map(() => "---").join("|")}|`, ...rows];
}

/**
 * The highest rate the scenario holds: the one before the first that failed, as a pass above a
 * failed rate is chance (DEC-024: at 30 req/s search passed or collapsed from step to step).
 */
function highestHeldRateText(scenario, steps) {
  const failedIndex = steps.findIndex((step) => step.verdict === Verdict.fail);
  if (failedIndex === -1)
    return `${scenario} holds every rate measured, up to ${steadyRateOf(steps.at(-1).profile)} req/s.`;
  const failedRate = steadyRateOf(steps[failedIndex].profile);
  if (failedIndex === 0)
    return `${scenario} fails at ${failedRate} req/s, the lowest rate measured.`;
  const heldRate = steadyRateOf(steps[failedIndex - 1].profile);
  return `${scenario} holds ${heldRate} req/s and fails at ${failedRate} req/s.`;
}

/**
 * The steps of a --rates session as a Markdown table, lowest rate first (with a second one per
 * filter set when the steps have them), and the highest rate held; with a rate missing from the
 * records, the missing rates instead.
 * @param {string} scenario
 * @param {number[]} rates the requests a second the run was to hold
 * @param {import("./gate.mjs").RunRecord[]} steps the session's records of the scenario
 * @returns {{ text: string, missingRates: number[] }}
 */
export function steadyRatesReport(scenario, rates, steps) {
  const stepsByRate = [...steps].sort(
    (first, second) => steadyRateOf(first.profile) - steadyRateOf(second.profile),
  );
  const missingRates = rates.filter(
    (rate) => !steps.some((step) => steadyRateOf(step.profile) === rate),
  );
  const conclusion =
    missingRates.length > 0
      ? `No record of ${scenario} at ${missingRates.join(", ")} req/s: see the run's output.`
      : highestHeldRateText(scenario, stepsByRate);
  const lines = [
    tableRow(columns.map(([heading]) => heading)),
    `|${columns.map(() => "---").join("|")}|`,
    ...stepsByRate.map((step) => tableRow(columns.map(([, cellOf]) => cellOf(step)))),
    ...filterSetLines(stepsByRate),
    "",
    conclusion,
  ];
  return { text: lines.join("\n"), missingRates };
}
