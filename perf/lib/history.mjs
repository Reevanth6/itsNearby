// Run history on disk: perf/history/<scenario>/<time>_<sha>.json and perf/history/TRENDS.md.
import { existsSync } from "node:fs";
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { recordFileName } from "./run-record.mjs";

export const trendsHeader = [
  "# Performance trends",
  "",
  "One row per recorded run, newest first. Written by `perf/record.mjs`; see `perf/README.md`.",
  "",
  "| Date | Git sha | Scenario | Profile @ environment | Engine " +
    "| p95 ms (baseline median, change) | Verdict | Note |",
  "|---|---|---|---|---|---|---|---|",
];

/** All recorded runs of a scenario (empty when none yet). */
export async function readHistory(historyDirectory, scenario) {
  const scenarioDirectory = path.join(historyDirectory, scenario);
  if (!existsSync(scenarioDirectory)) return [];
  const fileNames = (await readdir(scenarioDirectory)).filter((fileName) =>
    fileName.endsWith(".json"),
  );
  const contents = await Promise.all(
    fileNames.map((fileName) => readFile(path.join(scenarioDirectory, fileName), "utf8")),
  );
  return contents.map((content) => JSON.parse(content));
}

/** Writes the run record and returns its path; every run keeps its own file (time in the name). */
export async function writeRunRecord(historyDirectory, run) {
  const scenarioDirectory = path.join(historyDirectory, run.scenario);
  await mkdir(scenarioDirectory, { recursive: true });
  const recordPath = path.join(scenarioDirectory, recordFileName(run));
  await writeFile(recordPath, `${JSON.stringify(run, null, 2)}\n`);
  return recordPath;
}

/**
 * Inserts a row under the table header (newest first); creates the file with `header` (the perf
 * TRENDS.md's by default) when missing.
 */
export async function prependTrendsRow(trendsPath, row, header = trendsHeader) {
  // Copy the header: splice below must never change the shared constant.
  const existingLines = existsSync(trendsPath)
    ? (await readFile(trendsPath, "utf8")).trimEnd().split("\n")
    : [...header];
  const separatorIndex = existingLines.findIndex((line) => line.startsWith("|---"));
  if (separatorIndex === -1)
    throw new Error(`${trendsPath} has no table header; restore it from git`);
  existingLines.splice(separatorIndex + 1, 0, row);
  await writeFile(trendsPath, `${existingLines.join("\n")}\n`);
}
