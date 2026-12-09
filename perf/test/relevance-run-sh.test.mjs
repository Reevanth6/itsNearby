// perf/relevance/run.sh (ST-034, CS-46/CS-48): its options, the run lock it shares with
// perf/run.sh, and what it removes when seed.sql refuses to load. Stand-ins for docker (and curl) on
// PATH keep every test off the real stack: one stops each run at its first compose call, the others
// (stack-shims.mjs) take it to the load. PERF_RUN_LOCK points the lock at a temporary directory.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { writeStackShims } from "./stack-shims.mjs";

// Git Bash on Windows takes D:/... paths; backslashes would reach dirname inside run.sh.
function toShellPath(filePath) {
  return filePath.replaceAll("\\", "/");
}

const runScript = toShellPath(fileURLToPath(new URL("../relevance/run.sh", import.meta.url)));
const runTimeoutMs = 60_000;
const dockerExitCode = 7;

// Stands in for docker: adds a line with the lock's process id and its own $PPID (run.sh's $$) to a
// side file, one per call, then fails, so run.sh stops at "compose up" under set -e.
const dockerShim = `#!/usr/bin/env bash
echo "$(cat "$PERF_RUN_LOCK/pid" 2>/dev/null) $PPID" >>"$DOCKER_SEEN_FILE"
exit ${dockerExitCode}
`;

let workDirectory;
let runLock;
let dockerSeenFile;
let shimDirectory;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-relevance-run-"));
  runLock = path.join(workDirectory, "itsnearby-perf-run.lock");
  dockerSeenFile = path.join(workDirectory, "docker-seen");
  shimDirectory = path.join(workDirectory, "bin");
  await mkdir(shimDirectory);
  await writeFile(path.join(shimDirectory, "docker"), dockerShim);
  await chmod(path.join(shimDirectory, "docker"), 0o755);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/** The environment without the developer's PERF_* settings, with the shim first on PATH. */
function runEnvironment() {
  const environment = Object.fromEntries(
    Object.entries(process.env).filter(
      ([name]) => !name.startsWith("PERF_") && name.toUpperCase() !== "PATH",
    ),
  );
  return {
    ...environment,
    PATH: `${shimDirectory}${path.delimiter}${process.env.PATH}`,
    PERF_RUN_LOCK: toShellPath(runLock),
    DOCKER_SEEN_FILE: toShellPath(dockerSeenFile),
  };
}

function runRelevanceScript(argumentList = []) {
  return spawnSync("bash", [runScript, ...argumentList], {
    env: runEnvironment(),
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("perf/relevance/run.sh", () => {
  for (const [name, argumentList] of [
    ["an unknown option", ["--profile", "baseline"]],
    ["a note with no text", ["--require-reference", "--note"]],
  ]) {
    it(`refuses ${name} before taking the lock`, () => {
      const result = runRelevanceScript(argumentList);

      assert.equal(result.status, 2, result.stderr);
      assert.match(
        result.stderr,
        /^Usage: perf\/relevance\/run\.sh \[--note "text"\] \[--require-reference\]\n$/,
      );
      assert.equal(existsSync(runLock), false);
      assert.equal(existsSync(dockerSeenFile), false);
    });
  }

  it("refuses to start while another run holds the lock, and leaves that lock alone", async () => {
    await mkdir(runLock);
    await writeFile(path.join(runLock, "pid"), "4242\n");

    const result = runRelevanceScript(["--note", "held"]);

    assert.equal(result.status, 2, result.stderr);
    assert.match(
      result.stderr,
      /Another perf run \(process 4242\) holds .*itsnearby-perf-run\.lock/,
    );
    assert.equal(await readFile(path.join(runLock, "pid"), "utf8"), "4242\n");
    assert.equal(existsSync(dockerSeenFile), false);
  });

  it("starts the stack holding the lock, then releases it when the start fails", async () => {
    const result = runRelevanceScript();

    // docker ran once, while the lock held run.sh's process id; its failure stopped run.sh under
    // set -e, and the EXIT trap released the lock without calling docker again to remove documents
    // from a stack it never started.
    assert.equal(result.status, dockerExitCode, result.stderr);
    const dockerCalls = (await readFile(dockerSeenFile, "utf8")).trim().split("\n");
    assert.equal(dockerCalls.length, 1, dockerCalls.join("\n"));
    const [lockProcessId, dockerParentProcessId] = dockerCalls[0].split(" ");
    assert.match(lockProcessId, /^\d+$/);
    assert.equal(lockProcessId, dockerParentProcessId);
    assert.equal(existsSync(runLock), false);
  });
});

describe("perf/relevance/run.sh when seed.sql refuses to load", () => {
  it("exits with psql's code and removes only the seed's own ids, before loading and on exit", async () => {
    const stackShimDirectory = path.join(workDirectory, "stack-bin");
    const dockerCallsFile = path.join(workDirectory, "docker-calls");
    await writeStackShims(stackShimDirectory);

    const result = spawnSync("bash", [runScript], {
      env: {
        ...runEnvironment(),
        PATH: `${stackShimDirectory}${path.delimiter}${process.env.PATH}`,
        DOCKER_CALLS_FILE: toShellPath(dockerCallsFile),
        DOCKER_STDIN_PSQL_EXIT: "3",
      },
      encoding: "utf8",
      timeout: runTimeoutMs,
    });

    assert.equal(result.status, 3, result.stderr);
    const deletes = (await readFile(dockerCallsFile, "utf8"))
      .split("\n")
      .filter((call) => call.includes("DELETE"));
    assert.equal(deletes.length, 2, deletes.join("\n"));
    for (const call of deletes) {
      assert.match(
        call,
        /BETWEEN '00000000-0000-7000-9100-000000000000' AND '00000000-0000-7000-9100-/,
      );
      assert.doesNotMatch(call, /7000-9000-/);
    }
    assert.equal(existsSync(runLock), false);
  });
});
