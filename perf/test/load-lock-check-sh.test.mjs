// perf/load-lock-check.sh (ST-034, CS-44/CS-46/CS-48) on the paths that end it early: a held run
// lock, a table that isn't empty, and a gate session that ends before closing the gate. Each must
// leave the run lock released. Stand-ins for docker and curl (stack-shims.mjs) keep the tests off
// the real stack; CI job perf runs the check against Postgres. PERF_RUN_LOCK points the lock at a
// temporary directory.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { stackShimEnvironment, writeStackShims } from "./stack-shims.mjs";
import { toShellPath } from "./shell-paths.mjs";

const checkScript = toShellPath(fileURLToPath(new URL("../load-lock-check.sh", import.meta.url)));
const checkTimeoutMs = 60_000;

let workDirectory;
let runLock;
let shimDirectory;
let dockerCallsFile;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-load-lock-check-"));
  runLock = path.join(workDirectory, "itsnearby-perf-run.lock");
  shimDirectory = path.join(workDirectory, "bin");
  dockerCallsFile = path.join(workDirectory, "docker-calls");
  await writeStackShims(shimDirectory);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/** Runs the check without the developer's PERF_* settings, the stand-ins set by `shimSettings`. */
function runCheck(shimSettings = {}) {
  const environment = Object.fromEntries(
    Object.entries(process.env).filter(
      ([name]) => !name.startsWith("PERF_") && name.toUpperCase() !== "PATH",
    ),
  );
  return spawnSync("bash", [checkScript], {
    env: stackShimEnvironment(
      { ...environment, PERF_RUN_LOCK: toShellPath(runLock) },
      shimDirectory,
      dockerCallsFile,
      shimSettings,
    ),
    encoding: "utf8",
    timeout: checkTimeoutMs,
  });
}

/** docker's calls, one line of arguments each. */
async function dockerCalls() {
  return (await readFile(dockerCallsFile, "utf8")).trimEnd().split("\n");
}

describe("perf/load-lock-check.sh", () => {
  it("refuses to start while another run holds the lock, and leaves that lock alone", async () => {
    await mkdir(runLock);
    await writeFile(path.join(runLock, "pid"), "4242\n");

    const result = runCheck();

    assert.equal(result.status, 2, result.stderr);
    assert.match(result.stderr, /Another perf run \(process 4242\) holds /);
    assert.equal(await readFile(path.join(runLock, "pid"), "utf8"), "4242\n");
    assert.equal(existsSync(dockerCallsFile), false);
  });

  it("refuses a table that isn't empty, removes nothing and releases the lock", async () => {
    const result = runCheck({ DOCKER_DOCUMENT_COUNT: "7" });

    assert.equal(result.status, 2, result.stderr);
    assert.match(result.stderr, /needs search\.search_documents empty, and it holds 7 documents/);
    // The count was docker's only call: no gate, no load, no removal.
    const calls = await dockerCalls();
    assert.equal(calls.length, 1, calls.join("\n"));
    assert.match(calls[0], /SELECT count\(\*\) FROM search\.search_documents$/);
    assert.equal(existsSync(runLock), false);
  });

  it("fails with the output of a gate session that ends early, and cleans up", async () => {
    const result = runCheck({ DOCKER_STDIN_PSQL_FAILS_TO_CONNECT: "true" });

    // The gate's psql ended at once, so wait_until stopped with its output; the EXIT trap then
    // opened the gate that never closed, removed both id prefixes and released the lock. Whether
    // the statements met a closed pipe or a broken one (the SIGPIPE send_to_gate_session ignores)
    // depends on timing, which this test can't force.
    assert.equal(result.status, 1, result.stderr);
    assert.match(
      result.stderr,
      /waiting for the gate session to close the gate: psql: error: connection to server/,
    );
    const deletes = (await dockerCalls()).filter((call) => call.includes("DELETE"));
    assert.equal(deletes.length, 2, deletes.join("\n"));
    assert.match(deletes.join("\n"), /7000-9000-000000000000/);
    assert.match(deletes.join("\n"), /7000-9100-000000000000/);
    assert.equal(existsSync(runLock), false);
  });
});
