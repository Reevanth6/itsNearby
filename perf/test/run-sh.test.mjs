// perf/run.sh's one-run-per-host lock (ST-034, CS-46/CS-48): both paths end before the stack starts,
// so these need bash and git but no Docker. PERF_RUN_LOCK points the lock at a temporary directory,
// never at a real run's lock. Each run also names a --control ref that doesn't exist, so even a
// broken lock check stops at `git rev-parse` before touching the stack.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";

// Git Bash on Windows takes D:/... paths; backslashes would reach dirname inside run.sh.
function toShellPath(filePath) {
  return filePath.replaceAll("\\", "/");
}

const runScript = toShellPath(fileURLToPath(new URL("../run.sh", import.meta.url)));
const missingControlRef = "perf-test-no-such-ref";
const runTimeoutMs = 60_000;

let lockParent;
let runLock;

beforeEach(async () => {
  lockParent = await mkdtemp(path.join(tmpdir(), "perf-run-lock-"));
  runLock = path.join(lockParent, "itsnearby-perf-run.lock");
});
afterEach(async () => {
  await rm(lockParent, { recursive: true, force: true });
});

function runPerfScript() {
  return spawnSync("bash", [runScript, "localities", "--control", missingControlRef], {
    env: { ...process.env, PERF_RUN_LOCK: toShellPath(runLock) },
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("perf/run.sh lock", () => {
  it("refuses to start while another run holds the lock, and leaves that lock alone", async () => {
    await mkdir(runLock);
    await writeFile(path.join(runLock, "pid"), "4242\n");

    const result = runPerfScript();

    assert.equal(result.status, 2);
    assert.match(
      result.stderr,
      /Another perf run \(process 4242\) holds .*itsnearby-perf-run\.lock/,
    );
    assert.equal(await readFile(path.join(runLock, "pid"), "utf8"), "4242\n");
  });

  it("takes the lock and releases it when the run stops early", () => {
    const result = runPerfScript();

    // Past the lock, `git rev-parse` of the missing ref fails (git's fatal exit, 128) under set -e,
    // and the EXIT trap releases the lock.
    assert.equal(result.status, 128, result.stderr);
    assert.match(result.stderr, /^fatal: /m);
    assert.doesNotMatch(result.stderr, /Another perf run/);
    assert.equal(existsSync(runLock), false);
  });
});
