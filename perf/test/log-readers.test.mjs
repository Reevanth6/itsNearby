// perf/lib/log-readers.sh (ST-032, ST-033, ST-034): run.sh's counts from the API log and its plan
// pass's slice of the Postgres log, run in bash against a stand-in docker that prints a log file.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";

// Git Bash on Windows takes D:/... paths.
function toShellPath(filePath) {
  return filePath.replaceAll("\\", "/");
}

const readersScript = toShellPath(fileURLToPath(new URL("../lib/log-readers.sh", import.meta.url)));
const runTimeoutMs = 30_000;

// Stands in for docker: keeps its arguments and prints the log file, as `docker compose logs` does,
// then exits with FAKE_DOCKER_EXIT (0 by default), as a logs call that broke off would.
const dockerShim = `#!/usr/bin/env bash
echo "$*" >"$DOCKER_ARGUMENTS_FILE"
cat "$FAKE_LOG"
exit "\${FAKE_DOCKER_EXIT:-0}"
`;

// Far more than a pipe holds (64 KB), so a reader that stopped early would leave docker writing
// into a closed pipe.
const longTail = Array.from(
  { length: 4000 },
  (_, index) => `later line ${index} ${"x".repeat(40)}`,
);

let workDirectory;
let shimDirectory;
let fakeLog;
let argumentsFile;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-log-readers-"));
  shimDirectory = path.join(workDirectory, "bin");
  fakeLog = path.join(workDirectory, "container.log");
  argumentsFile = path.join(workDirectory, "docker-arguments");
  await mkdir(shimDirectory);
  await writeFile(path.join(shimDirectory, "docker"), dockerShim);
  await chmod(path.join(shimDirectory, "docker"), 0o755);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/**
 * Runs a reader as run.sh does (errexit, pipefail, compose defined), with PATH replaced whatever
 * its case (Windows passes `Path`), so the stand-in comes first.
 */
async function runReader(logLines, call, dockerExitCode = 0) {
  await writeFile(fakeLog, `${logLines.join("\n")}\n`);
  const environment = Object.fromEntries(
    Object.entries(process.env).filter(([name]) => name.toUpperCase() !== "PATH"),
  );
  const script = `set -euo pipefail; compose=(docker compose); source "$1"; ${call}`;
  return spawnSync("bash", ["-c", script, "bash", readersScript], {
    env: {
      ...environment,
      PATH: `${shimDirectory}${path.delimiter}${process.env.PATH}`,
      FAKE_LOG: toShellPath(fakeLog),
      DOCKER_ARGUMENTS_FILE: toShellPath(argumentsFile),
      FAKE_DOCKER_EXIT: String(dockerExitCode),
    },
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("postgres_log_between (07 SR-3 plan pass)", () => {
  const passLines = [
    "LOG:  checkpoint starting: time",
    "LOG:  perf-plans search 1 start",
    "STATEMENT:  DO $$BEGIN RAISE LOG 'perf-plans search 1 start'; END$$",
    "LOG:  duration: 1.5 ms  plan:",
    '\t{"Query Text": "SELECT 1"}',
    "LOG:  perf-plans search 1 end",
  ];

  it("prints the lines between the markers, reading the log from the given time", async () => {
    const result = await runReader(
      passLines,
      'postgres_log_between 1765000000 "perf-plans search 1 start" "perf-plans search 1 end"',
    );

    assert.equal(result.status, 0, result.stderr);
    assert.deepEqual(result.stdout.trimEnd().split("\n"), passLines.slice(2, 5));
    assert.equal(
      (await readFile(argumentsFile, "utf8")).trim(),
      "compose logs --no-color --no-log-prefix --since 1765000000 postgres",
    );
  });

  it("reads to the end, so a long log after the end marker never breaks the pipe", async () => {
    const result = await runReader(
      [...passLines, ...longTail],
      'postgres_log_between 0 "perf-plans search 1 start" "perf-plans search 1 end"',
    );

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout.trimEnd().split("\n").length, 3);
  });

  it("fails when the log no longer holds both markers", async () => {
    const withoutEnd = await runReader(
      passLines.slice(0, 5),
      'postgres_log_between 0 "1 start" "1 end"',
    );
    const withoutStart = await runReader(
      passLines.slice(3),
      'postgres_log_between 0 "1 start" "1 end"',
    );

    assert.equal(withoutEnd.status, 3);
    assert.equal(withoutStart.status, 3);
  });

  it("fails when docker can't read the whole log, even with both markers in what it printed", async () => {
    const result = await runReader(passLines, 'postgres_log_between 0 "1 start" "1 end"', 1);

    assert.equal(result.status, 1);
  });
});

describe("count_api_log_lines_after (probe fallbacks and skipped work)", () => {
  const apiLines = [
    "warn: Search probe passed its timeout",
    "perf-run-mark run search 1",
    "warn: Search probe passed its timeout",
    "info: GET /v1/search 200",
    "warn: Could not keep a search in the history",
    "warn: Search probe passed its timeout",
    "warn: Could not count a search as zero-result",
    "warn: Checking the caller's consents timed out; suggestions answer without recents",
  ];

  it("counts fallbacks and skipped work only after the marker, reading to the end", async () => {
    const result = await runReader(
      [...apiLines, ...longTail],
      'count_api_log_lines_after "perf-run-mark run search 1"',
    );

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout.trim(), "2 3");
    assert.equal((await readFile(argumentsFile, "utf8")).trim(), "compose logs --no-color api");
  });

  it("fails when the log no longer holds the marker", async () => {
    const result = await runReader(
      apiLines.slice(2),
      'count_api_log_lines_after "perf-run-mark run search 1"',
    );

    assert.equal(result.status, 3);
  });

  it("fails when docker can't read the whole log, even with the marker in what it printed", async () => {
    const result = await runReader(
      apiLines,
      'count_api_log_lines_after "perf-run-mark run search 1"',
      1,
    );

    assert.equal(result.status, 1);
  });
});
