// perf/record.mjs behaviour: record, gate, trends row and exit code (ST-003; NFR-01/02/13).
import assert from "node:assert/strict";
import { mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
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

/** Command-line arguments from a { name: value } map, in the form `--name value`. */
function toArguments(optionValues) {
  return Object.entries(optionValues).flatMap(([name, value]) => [`--${name}`, value]);
}

function requiredOptions() {
  return {
    summary: summaryPath,
    scenario: "localities",
    profile: "smoke",
    environment: "local",
    "git-sha": "abc1234",
    dataset: '{"searchDocuments":0}',
  };
}

/** Required options plus a fixed date and the test's own history directory and gate file. */
function recordArguments(extraOptions = {}) {
  return toArguments({
    ...requiredOptions(),
    date: "2026-12-10T02:00:00.000Z",
    "history-dir": historyDirectory,
    gate: gatePath,
    ...extraOptions,
  });
}

async function readRecord(fileName) {
  return JSON.parse(await readFile(path.join(historyDirectory, "localities", fileName), "utf8"));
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
    const options = parseRecordArguments(toArguments(requiredOptions()));
    assert.equal(options["search-engine"], "postgres");
    assert.equal(options.note, "");
    assert.equal(options.date, undefined);
    assert.equal(options["history-dir"], path.join("perf", "history"));
    assert.equal(options.gate, path.join("perf", "gate.json"));
  });
});

describe("main", () => {
  it("records the run with its verdict, adds a trends row and exits 0 when it passes", async () => {
    const logLines = [];
    const exitCode = await main(recordArguments({ note: "first run" }), (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 0);
    assert.deepEqual(await readdir(path.join(historyDirectory, "localities")), [
      "2026-12-10_abc1234.json",
    ]);
    assert.equal((await readRecord("2026-12-10_abc1234.json")).verdict, "ok");
    const trends = await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8");
    const expectedRow =
      "| 2026-12-10 | abc1234 | localities | smoke @ local | postgres " +
      "| p95 6.9 (no baseline) | ok | first run |";
    assert.ok(trends.includes(expectedRow), trends);
    assert.match(logLines[0], /localities: p95 6\.9 ms \(target 300 ms\) → ok/);
    assert.match(logLines.at(-1), /recorded .*2026-12-10_abc1234\.json/);
  });

  it("logs the reasons, stores the fail verdict and exits 1 when the gate fails", async () => {
    const slowSummary = k6Summary();
    slowSummary.metrics.http_req_duration.values["p(95)"] = 450;
    await writeFile(summaryPath, JSON.stringify(slowSummary));
    const logLines = [];

    const exitCode = await main(recordArguments(), (line) => logLines.push(line));

    assert.equal(exitCode, 1);
    assert.match(logLines[0], /→ fail/);
    assert.match(logLines[1], /p95 450 ms is over the 300 ms target/);
    assert.equal((await readRecord("2026-12-10_abc1234.json")).verdict, "fail");
  });

  it("does not let a failed run become the next run's baseline", async () => {
    const slowSummary = k6Summary();
    slowSummary.metrics.http_req_duration.values["p(95)"] = 450;
    await writeFile(summaryPath, JSON.stringify(slowSummary));
    await main(recordArguments(), () => {});
    await writeFile(summaryPath, JSON.stringify(k6Summary()));

    const exitCode = await main(recordArguments({ date: "2026-12-11T02:00:00.000Z" }), () => {});

    assert.equal(exitCode, 0);
    const trends = await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8");
    const nextRunRow = trends.split("\n").find((row) => row.startsWith("| 2026-12-11 |"));
    assert.match(nextRunRow, /\(no baseline\)/);
  });

  it("fails and stores a search run whose requests fell back after a slow probe", async () => {
    // ST-032: perf/run.sh passes the fallbacks it counted in the API log during the measured run.
    const logLines = [];

    const exitCode = await main(recordArguments({ "probe-fallbacks": "6890" }), (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 1);
    assert.match(logLines[1], /10\.00% of requests fell back after a slow probe/);
    const record = await readRecord("2026-12-10_abc1234.json");
    assert.deepEqual([record.verdict, record.probeFallbackRate], ["fail", 6890 / 68899]);
  });

  it("stores the share of requests that skipped best-effort work (ST-033)", async () => {
    const exitCode = await main(recordArguments({ "skipped-work": "68" }), () => {});

    assert.equal(exitCode, 0);
    const record = await readRecord("2026-12-10_abc1234.json");
    assert.equal(record.skippedWorkRate, 68 / 68899);
  });

  it("refuses a count from the API log that is not a whole number", () => {
    for (const option of ["probe-fallbacks", "skipped-work"]) {
      assert.throws(
        () => parseRecordArguments(toArguments({ ...requiredOptions(), [option]: "some" })),
        new RegExp(`--${option} must be a whole number, not "some"`),
      );
    }
  });

  it("explains a missing k6 summary instead of a bare ENOENT", async () => {
    await rm(summaryPath);
    await assert.rejects(
      main(recordArguments(), () => {}),
      /k6 wrote no summary for "localities"/,
    );
  });

  it("rethrows other errors reading the summary", async () => {
    await writeFile(summaryPath, "not json");
    await assert.rejects(
      main(recordArguments(), () => {}),
      SyntaxError,
    );
  });

  it("stamps the current time and logs to the console by default", async (context) => {
    const consoleLog = context.mock.method(console, "log", () => {});
    const argumentsWithoutDate = toArguments({
      ...requiredOptions(),
      "history-dir": historyDirectory,
      gate: gatePath,
    });

    const exitCode = await main(argumentsWithoutDate);

    assert.equal(exitCode, 0);
    const [recordFile] = await readdir(path.join(historyDirectory, "localities"));
    assert.match(recordFile, /^\d{4}-\d{2}-\d{2}_abc1234\.json$/);
    assert.ok(consoleLog.mock.callCount() >= 2);
  });
});
