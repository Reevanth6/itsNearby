// perf/steady-rates.mjs: prints the report of a perf/run.sh --rates session from its records.
import path from "node:path";
import { parseArgs } from "node:util";
import { readHistory } from "./history.mjs";
import { steadyRatesReport } from "./steady-rates.mjs";

export const usage = `Usage: node perf/steady-rates.mjs --scenario <name> --session <id>
  --rates <req/s>,<req/s>... [--history-dir perf/history]`;

const requiredOptions = ["scenario", "session", "rates"];

/** Returns the process exit code: 1 when a rate has no record, otherwise 0, whatever the verdicts. */
export async function main(argv, log = console.log) {
  const { values: options } = parseArgs({
    args: argv,
    options: {
      scenario: { type: "string" },
      session: { type: "string" },
      rates: { type: "string" },
      "history-dir": { type: "string", default: path.join("perf", "history") },
    },
  });
  const missingOptions = requiredOptions.filter((option) => options[option] === undefined);
  if (missingOptions.length > 0)
    throw new Error(`Missing --${missingOptions.join(", --")}\n${usage}`);
  const history = await readHistory(options["history-dir"], options.scenario);
  const { text, missingRates } = steadyRatesReport(
    options.scenario,
    options.rates.split(",").map(Number),
    history.filter((run) => run.session === options.session),
  );
  log(text);
  return missingRates.length > 0 ? 1 : 0;
}
