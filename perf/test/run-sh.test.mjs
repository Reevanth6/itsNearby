// perf/run.sh's run lock (ST-034, CS-46/CS-48): both paths end before the stack starts, so these
// need bash and git but no Docker. PERF_RUN_LOCK points the lock at a temporary directory, never at
// a real run's lock. Each run names a --control ref that doesn't exist, so even a broken lock check
// stops at `git rev-parse` before touching the stack.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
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
const realGit = spawnSync("bash", ["-c", "command -v git"], { encoding: "utf8" }).stdout.trim();

// Stands in for git on PATH: when run.sh looks up the missing control ref (after taking the lock),
// it copies the lock's process id to a side file and fails as git would; anything else goes to git.
const gitShim = `#!/usr/bin/env bash
if [[ "$*" == *${missingControlRef}* ]]; then
  cat "$PERF_RUN_LOCK/pid" >"$LOCK_SEEN_FILE" 2>/dev/null
  echo "fatal: Needed a single revision" >&2
  exit 128
fi
exec "$REAL_GIT" "$@"
`;

let workDirectory;
let runLock;
let lockSeenFile;
let shimDirectory;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-run-lock-"));
  runLock = path.join(workDirectory, "itsnearby-perf-run.lock");
  lockSeenFile = path.join(workDirectory, "lock-seen");
  shimDirectory = path.join(workDirectory, "bin");
  await mkdir(shimDirectory);
  await writeFile(path.join(shimDirectory, "git"), gitShim);
  await chmod(path.join(shimDirectory, "git"), 0o755);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/**
 * The environment without the developer's PERF_* settings, which could stop run.sh early, and with
 * PATH replaced whatever its case (Windows passes `Path`), so the shim comes first on every system.
 */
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
    LOCK_SEEN_FILE: toShellPath(lockSeenFile),
    REAL_GIT: realGit,
  };
}

function runPerfScript() {
  return spawnSync("bash", [runScript, "localities", "--control", missingControlRef], {
    env: runEnvironment(),
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("perf/run.sh lock", () => {
  it("refuses to start while another run holds the lock, and leaves that lock alone", async () => {
    await mkdir(runLock);
    await writeFile(path.join(runLock, "pid"), "4242\n");

    const result = runPerfScript();

    assert.equal(result.status, 2, result.stderr);
    assert.match(
      result.stderr,
      /Another perf run \(process 4242\) holds .*itsnearby-perf-run\.lock/,
    );
    assert.equal(await readFile(path.join(runLock, "pid"), "utf8"), "4242\n");
    assert.equal(existsSync(lockSeenFile), false);
  });

  it("takes the lock with its process id, then releases it when the run stops early", async () => {
    const result = runPerfScript();

    // The shim ran while the lock was held (its process id was in it); then git's fatal exit (128)
    // stopped run.sh under set -e, and the EXIT trap released the lock.
    assert.equal(result.status, 128, result.stderr);
    assert.match(await readFile(lockSeenFile, "utf8"), /^\d+\n$/);
    assert.equal(existsSync(runLock), false);
  });
});
