// perf/record.mjs: record a k6 run in the history, gate it, and add a TRENDS.md row.
import { readFile } from "node:fs/promises";
import path from "node:path";
import { parseArgs } from "node:util";
import { evaluateRun, RunRole, trendsRow, Verdict } from "./gate.mjs";
import { prependTrendsRow, readHistory, writeRunRecord } from "./history.mjs";
import { parsePlanLog, summarisePlans } from "./plans.mjs";
import { toRunRecord } from "./run-record.mjs";

export const usage = `Usage: node perf/record.mjs --summary <k6 summary.json> --scenario <name>
  --profile <name> --environment <name> --git-sha <sha> --dataset '<json>'
  [--search-engine postgres] [--note <text>] [--date <ISO>] [--probe-fallbacks <count>]
  [--skipped-work <count>] [--cpu-usec '{"postgres":<microseconds>,"api":<microseconds>}']
  [--role control|change|step --session <id>]
  [--accept-regression '<DEC-nnn: reason>'] [--decision-log Docs/decision-log.md]
  [--plans-log <auto_explain log>]
  [--history-dir perf/history] [--gate perf/gate.json]`;

/** Counts perf/run.sh takes from the API log, each a whole number of requests. */
const countOptions = ["probe-fallbacks", "skipped-work"];

const requiredOptions = ["summary", "scenario", "profile", "environment", "git-sha", "dataset"];

const decisionIdPattern = /\bDEC-\d{3}\b/;

/** Lowercase words joined by hyphens: safe in a file path and a Markdown code span. */
const scenarioNamePattern = /^[a-z]+(-[a-z]+)*$/;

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
      "cpu-usec": { type: "string" },
      role: { type: "string" },
      session: { type: "string" },
      "accept-regression": { type: "string" },
      "decision-log": { type: "string", default: path.join("Docs", "decision-log.md") },
      "plans-log": { type: "string" },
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
  if (!scenarioNamePattern.test(values.scenario))
    throw new Error(
      `--scenario must be lowercase words joined by hyphens, not "${values.scenario}"\n${usage}`,
    );
  requireValidSession(values);
  requireOwnerDecision(values["accept-regression"]);
  // A --control session judges its change against the controls, and a --rates step isn't judged on
  // the change, so neither has a baseline to move; an accepted change run would also start the
  // plain runs' series from a session's run.
  if (values.role !== undefined && values["accept-regression"] !== undefined)
    throw new Error(`--accept-regression doesn't go with --role\n${usage}`);
  return values;
}

/** A session's run names its role and session together (perf/run.sh --control or --rates). */
function requireValidSession({ role, session }) {
  if (role !== undefined && !Object.values(RunRole).includes(role))
    throw new Error(`--role must be control, change or step, not "${role}"\n${usage}`);
  if ((role === undefined) !== (session === undefined))
    throw new Error(`--role and --session go together\n${usage}`);
}

/**
 * Accepting a slowdown is the owner's call (perf/README.md), so it must name the decision that
 * records it, e.g. "DEC-021: host noise" (DEC-022).
 */
function requireOwnerDecision(acceptedRegression) {
  if (acceptedRegression !== undefined && !decisionIdPattern.test(acceptedRegression))
    throw new Error(
      "--accept-regression must name the owner's decision (DEC-nnn), " +
        `not "${acceptedRegression}"\n${usage}`,
    );
}

/**
 * The decision a slowdown is accepted under must be in the decision log, approved, and carry an
 * "Accepts perf slowdown:" line naming the scenario as code (`search`; Skill/product-owner's
 * format): a mistyped or unrelated decision, or a proposal still waiting for the owner, would
 * otherwise move the baseline (DEC-022). Scenario names are everyday words in other decisions, so
 * only that line counts.
 */
async function requireApprovedDecision(acceptedRegression, decisionLogPath, scenario) {
  if (acceptedRegression === undefined) return;
  const decisionId = acceptedRegression.match(decisionIdPattern)[0];
  const decisionLog = await readFile(decisionLogPath, "utf8");
  const entry = decisionLog
    .split(/^## /m)
    .find((section) => new RegExp(`^${decisionId}\\b`).test(section));
  if (entry === undefined)
    throw new Error(`--accept-regression names ${decisionId}, which isn't in ${decisionLogPath}`);
  if (!/^Status: APPROVED\b/m.test(entry))
    throw new Error(`--accept-regression names ${decisionId}, which the owner hasn't approved`);
  const acceptedScenarios = entry.match(/^Accepts perf slowdown: (.*)$/m)?.[1] ?? "";
  if (!acceptedScenarios.includes(`\`${scenario}\``))
    throw new Error(
      `--accept-regression names ${decisionId}, ` +
        `which has no "Accepts perf slowdown:" line naming \`${scenario}\``,
    );
}

function countOf(option) {
  return option === undefined ? undefined : Number(option);
}

function jsonOf(option) {
  return option === undefined ? undefined : JSON.parse(option);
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

/** The plan summary (07 SR-3) from run.sh's plan pass log, or nothing when it had none. */
async function readPlans(plansLogPath) {
  if (plansLogPath === undefined) return {};
  return { plans: summarisePlans(parsePlanLog(await readFile(plansLogPath, "utf8"))) };
}

/** Returns the process exit code: 1 when the gate fails, otherwise 0. */
export async function main(argv, log = console.log) {
  const options = parseRecordArguments(argv);
  await requireApprovedDecision(
    options["accept-regression"],
    options["decision-log"],
    options.scenario,
  );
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
    cpuUsec: jsonOf(options["cpu-usec"]),
    role: options.role,
    session: options.session,
    acceptedRegression: options["accept-regression"],
  });

  const history = await readHistory(options["history-dir"], run.scenario);
  const evaluation = evaluateRun(run, history, gate);
  // The verdict is stored so later baselines can leave failed runs out; the baseline and reasons so
  // the record explains its verdict on its own.
  const recordPath = await writeRunRecord(options["history-dir"], {
    ...run,
    verdict: evaluation.verdict,
    baseline: evaluation.baseline,
    reasons: evaluation.reasons,
    ...(await readPlans(options["plans-log"])),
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
