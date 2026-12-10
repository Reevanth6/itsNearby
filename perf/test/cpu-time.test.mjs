// perf/lib/cpu-time.sh (ST-034): the CPU time run.sh reads around a measured run, run in bash
// against a stand-in docker that prints each container's cpu.stat from a file (none: the exec
// fails, as for a stopped container).
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { existsSync } from "node:fs";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { toShellPath } from "./shell-paths.mjs";
import { environmentWithoutPerfSettings } from "./stack-shims.mjs";

const cpuTimeScript = toShellPath(fileURLToPath(new URL("../lib/cpu-time.sh", import.meta.url)));
const runTimeoutMs = 30_000;

// Called as `docker compose exec -T <service> sh -c 'cat /sys/fs/cgroup/cpu.stat'`.
const dockerShim = `#!/usr/bin/env bash
if [[ "$*" != "compose exec -T $4 sh -c cat /sys/fs/cgroup/cpu.stat" ]]; then exit 64; fi
exec cat "$CPU_STAT_DIRECTORY/$4"
`;

let workDirectory;
let shimDirectory;
let metaFile;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-cpu-time-"));
  shimDirectory = path.join(workDirectory, "bin");
  metaFile = path.join(workDirectory, "search.meta");
  await mkdir(shimDirectory);
  await writeFile(path.join(shimDirectory, "docker"), dockerShim);
  await chmod(path.join(shimDirectory, "docker"), 0o755);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

async function letContainersHaveUsed(usecByService) {
  for (const [service, usec] of Object.entries(usecByService))
    await writeFile(
      path.join(workDirectory, service),
      `usage_usec ${usec}\nuser_usec 5\nsystem_usec 2\n`,
    );
}

/** Runs a call of the script's functions as run.sh does (errexit, pipefail, compose defined). */
function runInBash(call) {
  const script = `set -euo pipefail; compose=(docker compose); source "$1"; ${call}`;
  return spawnSync("bash", ["-c", script, "bash", cpuTimeScript], {
    env: {
      ...environmentWithoutPerfSettings(),
      PATH: `${shimDirectory}${path.delimiter}${process.env.PATH}`,
      CPU_STAT_DIRECTORY: toShellPath(workDirectory),
      META_FILE: toShellPath(metaFile),
    },
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

/** Checks that a call fails without a word, called in a condition as run.sh does (errexit off). */
function assertRefused(call) {
  const result = runInBash(`${call} || echo refused`);
  assert.equal(result.status, 0, result.stderr);
  assert.equal(result.stdout, "refused\n");
}

describe("stack_cpu_usec", () => {
  it("prints what the Postgres and API containers have used, in microseconds", async () => {
    await letContainersHaveUsed({ postgres: 7_000_000, api: 900_000 });
    const result = runInBash("stack_cpu_usec");
    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stdout, "7000000 900000\n");
  });

  it("fails when either container can't be read", async () => {
    await letContainersHaveUsed({ postgres: 7_000_000 });
    assertRefused("stack_cpu_usec");
  });

  it("fails on a cpu.stat without the total, such as cgroup v1's", async () => {
    await letContainersHaveUsed({ api: 900_000 });
    await writeFile(path.join(workDirectory, "postgres"), "nr_periods 0\nthrottled_time 0\n");
    assertRefused("stack_cpu_usec");
  });
});

describe("append_cpu_time", () => {
  it("adds what each container used since the earlier reading, as record.mjs takes it", async () => {
    await letContainersHaveUsed({ postgres: 47_500_000, api: 9_900_000 });
    await writeFile(metaFile, "k6_exit_code=0\n");
    const result = runInBash('append_cpu_time "7000000 900000" "$META_FILE"');
    assert.equal(result.status, 0, result.stderr);
    assert.equal(
      await readFile(metaFile, "utf8"),
      'k6_exit_code=0\ncpu_usec={"postgres":40500000,"api":9000000}\n',
    );
  });

  it("fails and adds nothing without the earlier reading", async () => {
    await letContainersHaveUsed({ postgres: 47_500_000, api: 9_900_000 });
    assertRefused('append_cpu_time "" "$META_FILE"');
    assert.equal(existsSync(metaFile), false);
  });

  it("fails and adds nothing when a container can't be read any more", async () => {
    await letContainersHaveUsed({ postgres: 47_500_000 });
    assertRefused('append_cpu_time "7000000 900000" "$META_FILE"');
    assert.equal(existsSync(metaFile), false);
  });

  it("fails and adds nothing when a container restarted in between and counts from 0 again", async () => {
    for (const restarted of [{ postgres: 6_000_000 }, { api: 800_000 }]) {
      await letContainersHaveUsed({ postgres: 47_500_000, api: 9_900_000, ...restarted });
      assertRefused('append_cpu_time "7000000 900000" "$META_FILE"');
      assert.equal(existsSync(metaFile), false);
    }
  });
});
