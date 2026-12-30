// perf/run.sh (ST-034, CS-46/CS-48): its run lock, whose tests end before the stack starts, so
// they need bash and git but no Docker; and its refusal to run next to the relevance seed, taken
// past the stack start by stand-ins for docker and curl (stack-shims.mjs). PERF_RUN_LOCK points
// the lock at a temporary directory, never at a real run's lock. Each lock test names a --control
// ref that doesn't exist, so even a broken lock check stops at `git rev-parse` before touching the
// stack. And what it refuses about the stocked shops and a stack's own port (ST-060 design §23.16).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import {
  environmentWithoutPerfSettings,
  stackShimEnvironment,
  writeStackShims,
} from "./stack-shims.mjs";
import { toShellPath } from "./shell-paths.mjs";

const runScript = toShellPath(fileURLToPath(new URL("../run.sh", import.meta.url)));
const missingControlRef = "perf-test-no-such-ref";
const runTimeoutMs = 60_000;
const realGit = spawnSync("bash", ["-c", "command -v git"], { encoding: "utf8" }).stdout.trim();

// Stands in for git on PATH. With CLAIM_LOCK_AS_RUN set, run.sh's first git call (its sha, before
// the lock) makes the lock hold run.sh's own process id ($PPID here is run.sh's $$), as a pid
// reused or shared across shell environments would. When run.sh looks up the missing control ref
// (after taking the lock), it writes the lock's process id and its own $PPID to a side file and
// fails as git would. With GIT_GREP_EXIT set, a search of a commit's files for API_HOST_PORT ends
// with it. Anything else goes to git.
const gitShim = `#!/usr/bin/env bash
if [[ -n "$CLAIM_LOCK_AS_RUN" && "$*" == *"rev-parse --short HEAD"* ]]; then
  mkdir -p "$PERF_RUN_LOCK" && echo "$PPID" >"$PERF_RUN_LOCK/pid"
fi
if [[ "$*" == *${missingControlRef}* ]]; then
  echo "$(cat "$PERF_RUN_LOCK/pid" 2>/dev/null) $PPID" >"$LOCK_SEEN_FILE"
  echo "fatal: Needed a single revision" >&2
  exit 128
fi
if [[ -n "$GIT_GREP_EXIT" && "$*" == *"grep --quiet API_HOST_PORT "* ]]; then exit "$GIT_GREP_EXIT"; fi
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
  return {
    ...environmentWithoutPerfSettings(),
    PATH: `${shimDirectory}${path.delimiter}${process.env.PATH}`,
    PERF_RUN_LOCK: toShellPath(runLock),
    LOCK_SEEN_FILE: toShellPath(lockSeenFile),
    REAL_GIT: realGit,
  };
}

function runPerfScript(extraEnvironment = {}) {
  return spawnSync("bash", [runScript, "localities", "--control", missingControlRef], {
    env: { ...runEnvironment(), ...extraEnvironment },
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

  it("leaves a lock it was refused alone, even one holding its own process id", async () => {
    const result = runPerfScript({ CLAIM_LOCK_AS_RUN: "1" });

    assert.equal(result.status, 2, result.stderr);
    assert.match(result.stderr, /Another perf run \(process \d+\) holds/);
    assert.match(await readFile(path.join(runLock, "pid"), "utf8"), /^\d+\n$/);
  });

  it("takes the lock with its process id, then releases it when the run stops early", async () => {
    const result = runPerfScript();

    // The shim ran while the lock was held with run.sh's process id (its own $PPID, which also
    // shows the previous test's claim really names run.sh); then git's fatal exit (128) stopped
    // run.sh under set -e, and the EXIT trap released the lock.
    assert.equal(result.status, 128, result.stderr);
    const [lockProcessId, shimParentProcessId] = (await readFile(lockSeenFile, "utf8"))
      .trim()
      .split(" ");
    assert.match(lockProcessId, /^\d+$/);
    assert.equal(lockProcessId, shimParentProcessId);
    assert.equal(existsSync(runLock), false);
  });
});

describe("perf/run.sh's stack", () => {
  // k6 finds the API by its name on the stack's own network.
  for (const [settings, network] of [
    [{}, "itsnearby_default"],
    [{ COMPOSE_PROJECT_NAME: "itsnearby-perf" }, "itsnearby-perf_default"],
  ]) {
    it(`runs k6 on the network ${network}`, async () => {
      const stackShimDirectory = path.join(workDirectory, "stack-bin");
      const dockerCallsFile = path.join(workDirectory, "docker-calls");
      await writeStackShims(stackShimDirectory);
      const { COMPOSE_PROJECT_NAME: _, ...environment } = runEnvironment();

      spawnSync("bash", [runScript, "localities"], {
        env: stackShimEnvironment(environment, stackShimDirectory, dockerCallsFile, settings),
        encoding: "utf8",
        timeout: runTimeoutMs,
      });

      const k6Calls = (await readFile(dockerCallsFile, "utf8"))
        .split("\n")
        .filter((call) => call.startsWith("run --rm"));
      assert.notEqual(k6Calls.length, 0);
      for (const call of k6Calls) assert.match(call, new RegExp(`^run --rm --network ${network} `));
    });
  }
});

describe("perf/run.sh next to the relevance seed", () => {
  it("refuses to run while the seed is in the database, deleting and loading nothing", async () => {
    const stackShimDirectory = path.join(workDirectory, "stack-bin");
    const dockerCallsFile = path.join(workDirectory, "docker-calls");
    await writeStackShims(stackShimDirectory);

    const result = spawnSync("bash", [runScript, "localities"], {
      env: stackShimEnvironment(runEnvironment(), stackShimDirectory, dockerCallsFile, {
        DOCKER_RELEVANCE_SEED_COUNT: "168",
      }),
      encoding: "utf8",
      timeout: runTimeoutMs,
    });

    assert.equal(result.status, 2, result.stderr);
    assert.match(result.stderr, /holds 168 relevance seed documents \(perf\/relevance\/run\.sh\)/);
    const dockerCalls = await readFile(dockerCallsFile, "utf8");
    assert.match(dockerCalls, / up -d --build /);
    assert.doesNotMatch(dockerCalls, /DELETE|document_count/);
    assert.equal(existsSync(runLock), false);
  });
});

describe("perf/run.sh's refusals before the stack starts (ST-060 design §23.16)", () => {
  /** Runs run.sh with stand-ins for the stack; a run that got past its refusals would call docker. */
  function runWithSettings(runArguments, settings) {
    const dockerCallsFile = path.join(workDirectory, "docker-calls");
    const environment = stackShimEnvironment(
      runEnvironment(),
      path.join(workDirectory, "stack-bin"),
      dockerCallsFile,
      settings,
    );
    // The stand-in for git goes before the stack's, which stackShimEnvironment puts first.
    environment.PATH = `${shimDirectory}${path.delimiter}${environment.PATH}`;
    const result = spawnSync("bash", [runScript, ...runArguments], {
      env: environment,
      encoding: "utf8",
      timeout: runTimeoutMs,
    });
    return { ...result, hasCalledDocker: existsSync(dockerCallsFile) };
  }

  beforeEach(() => writeStackShims(path.join(workDirectory, "stack-bin")));

  it("refuses a control that can't publish its API on this run's port", () => {
    const result = runWithSettings(["localities", "--control", "HEAD"], {
      API_HOST_PORT: "5460",
      GIT_GREP_EXIT: "1",
    });

    assert.equal(result.status, 2, result.stderr);
    assert.match(result.stderr, /--control HEAD publishes its API on port 5080 only, not on 5460/);
    assert.equal(result.hasCalledDocker, false);
  });

  it("refuses a scenario that needs the stocked shops without them", () => {
    for (const scenario of ["search-models", "offer-pages", "provider-offer-update"]) {
      const result = runWithSettings(["localities", scenario], {});

      assert.equal(result.status, 2, scenario);
      assert.match(
        result.stderr,
        new RegExp(`^${scenario} runs over the stocked shops only: set PERF_STOCKED_SHOPS=1`),
      );
      assert.equal(result.hasCalledDocker, false, scenario);
    }
  });

  it("refuses PERF_STOCKED_SHOPS other than 1, and documents that don't fill its blocks", () => {
    const refusals = [
      [{ PERF_STOCKED_SHOPS: "yes" }, /PERF_STOCKED_SHOPS is 1 or unset, not "yes"/],
      ...["0", "15000", "010000"].map((count) => [
        { PERF_STOCKED_SHOPS: "1", PERF_SEARCH_DOCUMENTS: count },
        new RegExp(`must be a multiple of 10000 with PERF_STOCKED_SHOPS, not "${count}"`),
      ]),
    ];
    for (const [settings, message] of refusals) {
      const result = runWithSettings(["localities"], settings);

      assert.equal(result.status, 2, JSON.stringify(settings));
      assert.match(result.stderr, message);
      assert.equal(result.hasCalledDocker, false, JSON.stringify(settings));
    }
  });
});
