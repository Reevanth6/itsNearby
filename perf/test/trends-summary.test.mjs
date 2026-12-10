// perf/lib/trends-summary.sh: the nightly job summary reports the rows its run added to a TRENDS.md
// table (ST-034, DEC-022). Run in bash with GITHUB_STEP_SUMMARY pointing at a temporary file.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { toShellPath } from "./shell-paths.mjs";

const summaryScript = toShellPath(
  fileURLToPath(new URL("../lib/trends-summary.sh", import.meta.url)),
);

const trendsHeader = [
  "# Relevance trends",
  "",
  "One row per corpus run, newest first.",
  "",
  "| Date | Git sha | Pass rate | Verdict | Note |",
  "|---|---|---|---|---|",
];
const thisRunRow =
  "| 2026-12-10 | abc1234 | 87 % | fail: pass rate dropped 2.4 points | nightly run 123 |";
const otherRunRows = [
  "| 2026-12-09 | 0a1b2c3 | 90 % | ok | nightly run 1234 |",
  "| 2026-12-09 | 0a1b2c3 | 90 % | ok | nightly run 12 |",
  "| 2026-12-08 | def5678 | 89 % | warn | reference |",
];

let workDirectory;
let summaryFile;
let trendsFile;
beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-trends-summary-"));
  summaryFile = path.join(workDirectory, "summary.md");
  trendsFile = path.join(workDirectory, "TRENDS.md");
  await writeFile(summaryFile, "earlier step\n");
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

function runSummary(argumentList) {
  return spawnSync("bash", [summaryScript, ...argumentList], {
    env: { ...process.env, GITHUB_STEP_SUMMARY: toShellPath(summaryFile) },
    encoding: "utf8",
  });
}

describe("perf/lib/trends-summary.sh", () => {
  it("appends the header and the run's rows only, with their reasons, under the title", async () => {
    await writeFile(
      trendsFile,
      [...trendsHeader, otherRunRows[0], thisRunRow, ...otherRunRows.slice(1), ""].join("\n"),
    );

    const result = runSummary(["Relevance corpus", toShellPath(trendsFile), "nightly run 123"]);

    assert.equal(result.status, 0, result.stderr);
    const expectedLines = [
      "earlier step",
      "### Relevance corpus",
      "",
      ...trendsHeader.slice(4),
      thisRunRow,
      "",
    ];
    assert.equal(await readFile(summaryFile, "utf8"), expectedLines.join("\n"));
  });

  it("finds the rows of a note with a |, which the table escapes", async () => {
    const row = "| 2026-12-10 | abc1234 | 90 % | ok | tap\\|nalli |";
    await writeFile(trendsFile, [...trendsHeader, row, ...otherRunRows, ""].join("\n"));

    const result = runSummary(["Relevance corpus", toShellPath(trendsFile), "tap|nalli"]);

    assert.equal(result.status, 0, result.stderr);
    assert.equal((await readFile(summaryFile, "utf8")).split("\n").at(-2), row);
  });

  it("says no run was recorded when the table holds none of its rows or is missing", async () => {
    await writeFile(trendsFile, [...trendsHeader, ...otherRunRows, ""].join("\n"));
    const missingFile = toShellPath(path.join(workDirectory, "missing", "TRENDS.md"));

    for (const file of [toShellPath(trendsFile), missingFile]) {
      await writeFile(summaryFile, "");
      const result = runSummary(["Perf baseline", file, "nightly run 123"]);

      assert.equal(result.status, 0, result.stderr);
      assert.equal(
        await readFile(summaryFile, "utf8"),
        "### Perf baseline\n\nNo run recorded; see the job's log.\n",
      );
    }
  });

  it("refuses a call without the title, the file and the note", async () => {
    const result = runSummary(["Perf baseline", toShellPath(trendsFile)]);

    assert.equal(result.status, 2);
    assert.match(result.stderr, /^Usage: perf\/lib\/trends-summary\.sh <title>/);
    assert.equal(await readFile(summaryFile, "utf8"), "earlier step\n");
    assert.equal(existsSync(trendsFile), false);
  });
});
