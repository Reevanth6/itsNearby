// perf/record.mjs behaviour: record, gate, trends row and exit code.
import assert from "node:assert/strict";
import { mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it, mock } from "node:test";
import { main, parseRecordArguments } from "../lib/cli.mjs";
import { gate, k6Summary } from "./fixtures.mjs";

let workDirectory;
let summaryPath;
let gatePath;
let historyDirectory;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-cli-"));
  summaryPath = path.join(workDirectory, "localities.json");
  gatePath = path.join(workDirectory, "gate.json");
  historyDirectory = path.join(workDirectory, "history");
  await writeFile(summaryPath, JSON.stringify(k6Summary()));
  await writeFile(gatePath, JSON.stringify(gate));
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

function recordArguments(extraArguments = []) {
  return [
    ...[
      "--summary",
      summaryPath,
      "--scenario",
      "localities",
      "--profile",
      "smoke",
      "--environment",
      "local",
    ],
    ...[
      "--git-sha",
      "abc1234",
      "--dataset",
      '{"searchDocuments":0}',
      "--date",
      "2026-12-10T02:00:00.000Z",
    ],
    ...["--history-dir", historyDirectory, "--gate", gatePath],
    ...extraArguments,
  ];
}

describe("parseRecordArguments", () => {
  it("lists every missing required option with the usage", () => {
    assert.throws(
      () => parseRecordArguments(["--scenario", "localities"]),
      (error) => {
        assert.match(
          error.message,
          /Missing --summary, --profile, --environment, --git-sha, --dataset/,
        );
        assert.match(error.message, /Usage: node perf\/record\.mjs/);
        return true;
      },
    );
  });

  it("defaults the engine, note, date, history directory and gate file", () => {
    const options = parseRecordArguments(recordArguments().slice(0, 12));
    assert.equal(options["search-engine"], "postgres");
    assert.equal(options.note, "");
    assert.equal(options.date, undefined);
    assert.equal(options["history-dir"], path.join("perf", "history"));
    assert.equal(options.gate, path.join("perf", "gate.json"));
  });
});

describe("main", () => {
  it("records the run, adds a trends row and exits 0 when the gate passes", async () => {
    const logLines = [];
    const exitCode = await main(recordArguments(["--note", "first run"]), (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 0);
    assert.deepEqual(await readdir(path.join(historyDirectory, "localities")), [
      "2026-12-10_abc1234.json",
    ]);
    const trends = await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8");
    const expectedRow =
      "| 2026-12-10 | abc1234 | localities | smoke @ local | postgres " +
      "| p95 6.9 (no baseline) | ok | first run |";
    assert.ok(trends.includes(expectedRow), trends);
    assert.match(logLines[0], /localities: p95 6\.9 ms \(target 300 ms\) → ok/);
    assert.match(logLines.at(-1), /recorded .*2026-12-10_abc1234\.json/);
  });

  it("logs the reasons and exits 1 when the gate fails", async () => {
    const slowSummary = k6Summary();
    slowSummary.metrics.http_req_duration.values["p(95)"] = 450;
    await writeFile(summaryPath, JSON.stringify(slowSummary));
    const logLines = [];

    const exitCode = await main(recordArguments(), (line) => logLines.push(line));

    assert.equal(exitCode, 1);
    assert.match(logLines[0], /→ fail/);
    assert.match(logLines[1], /p95 450 ms is over the 300 ms target/);
  });

  it("stamps the current time and logs to the console by default", async (context) => {
    const consoleLog = context.mock.method(console, "log", () => {});
    const argumentsWithoutDate = recordArguments().filter(
      (_, index, all) => all[index - 1] !== "--date" && all[index] !== "--date",
    );

    const exitCode = await main(argumentsWithoutDate);

    assert.equal(exitCode, 0);
    const [recordFile] = await readdir(path.join(historyDirectory, "localities"));
    assert.match(recordFile, /^\d{4}-\d{2}-\d{2}_abc1234\.json$/);
    assert.ok(consoleLog.mock.callCount() >= 2);
    mock.restoreAll();
  });
});
