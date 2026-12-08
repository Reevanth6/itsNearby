// perf/record.mjs: record a k6 run in the history, gate it, and add a TRENDS.md row.
import { readFile } from "node:fs/promises";
import path from "node:path";
import { parseArgs } from "node:util";
import { evaluateRun, trendsRow, Verdict } from "./gate.mjs";
import { prependTrendsRow, readHistory, writeRunRecord } from "./history.mjs";
import { toRunRecord } from "./run-record.mjs";

export const usage = `Usage: node perf/record.mjs --summary <k6 summary.json> --scenario <name>
  --profile <name> --environment <name> --git-sha <sha> --dataset '<json>'
  [--search-engine postgres] [--note <text>] [--date <ISO>] [--probe-fallbacks <count>]
  [--skipped-work <count>] [--history-dir perf/history] [--gate perf/gate.json]`;

/** Counts perf/run.sh takes from the API log, each a whole number of requests. */
const countOptions = ["probe-fallbacks", "skipped-work"];

const requiredOptions = ["summary", "scenario", "profile", "environment", "git-sha", "dataset"];

export function parseRecordArguments(argv) {
  const { values } = parseArgs({
    args: argv,
    options: {
      summary: { type: "string" },
      scenario: { type: "string" },
      profile: { type: "string" },
      environment: { type: "string" },
      "git-sha": { type: "string" },
      dataset: { type: "string" },
      "search-engine": { type: "string", default: "postgres" },
      note: { type: "string", default: "" },
      date: { type: "string" },
      "history-dir": { type: "string", default: path.join("perf", "history") },
      gate: { type: "string", default: path.join("perf", "gate.json") },
      "probe-fallbacks": { type: "string" },
      "skipped-work": { type: "string" },
    },
  });
  const missingOptions = requiredOptions.filter((option) => values[option] === undefined);
  if (missingOptions.length > 0)
    throw new Error(`Missing --${missingOptions.join(", --")}\n${usage}`);
  for (const option of countOptions) {
    const count = values[option];
    if (count !== undefined && !/^\d+$/.test(count))
      throw new Error(`--${option} must be a whole number, not "${count}"\n${usage}`);
  }
  return values;
}

function countOf(option) {
  return option === undefined ? undefined : Number(option);
}

async function readJson(filePath) {
  return JSON.parse(await readFile(filePath, "utf8"));
}

/** k6 writes no summary when the script fails to start, so say that instead of a bare ENOENT. */
async function readK6Summary(summaryPath, scenario) {
  try {
    return await readJson(summaryPath);
  } catch (error) {
    if (error.code !== "ENOENT") throw error;
    throw new Error(
      `k6 wrote no summary for "${scenario}" (${summaryPath}); see the k6 output above`,
    );
  }
}

/** Returns the process exit code: 1 when the gate fails, otherwise 0. */
export async function main(argv, log = console.log) {
  const options = parseRecordArguments(argv);
  const gate = await readJson(options.gate);
  const run = toRunRecord(await readK6Summary(options.summary, options.scenario), {
    scenario: options.scenario,
    profile: options.profile,
    environment: options.environment,
    searchEngine: options["search-engine"],
    gitSha: options["git-sha"],
    date: options.date ?? new Date().toISOString(),
    dataset: JSON.parse(options.dataset),
    probeFallbacks: countOf(options["probe-fallbacks"]),
    skippedWork: countOf(options["skipped-work"]),
  });

  const history = await readHistory(options["history-dir"], run.scenario);
  const evaluation = evaluateRun(run, history, gate);
  // The verdict is stored so later baselines can leave failed runs out.
  const recordPath = await writeRunRecord(options["history-dir"], {
    ...run,
    verdict: evaluation.verdict,
  });
  await prependTrendsRow(
    path.join(options["history-dir"], "TRENDS.md"),
    trendsRow(run, evaluation, options.note),
  );

  const targetText = `target ${evaluation.p95TargetMs} ms`;
  log(`${run.scenario}: p95 ${run.latencyMs.p95} ms (${targetText}) → ${evaluation.verdict}`);
  for (const reason of evaluation.reasons) log(`  - ${reason}`);
  log(`  recorded ${recordPath}`);
  return evaluation.verdict === Verdict.fail ? 1 : 0;
}
