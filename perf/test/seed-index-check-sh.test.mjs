// perf/lib/stack.sh's refuse_reindexed_seed (ST-051 design §18): a run whose seeded documents the
// indexer rewrote or deleted isn't recorded. Run in bash against stack-shims.mjs's docker, which
// answers the index-state count with DOCKER_SEED_INDEX_STATE_COUNT and the documents' with
// DOCKER_RELEVANCE_SEED_COUNT. run-rates-sh.test.mjs and
// relevance-record-sh.test.mjs check that perf/run.sh and perf/relevance/run.sh call it before
// recording.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmod, mkdtemp, rm, writeFile } from "node:fs/promises";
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

const repoRoot = toShellPath(fileURLToPath(new URL("../..", import.meta.url)));
const runTimeoutMs = 30_000;
const relevanceRange = "00000000-0000-7000-9100 00000000-0000-7000-9100";
const loadedCount = "168";

let workDirectory;
let shimDirectory;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-seed-index-check-"));
  shimDirectory = path.join(workDirectory, "bin");
  await writeStackShims(shimDirectory);
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/** Runs the check in bash as the run scripts do (errexit, pipefail), with the shims' settings. */
function check(shimSettings) {
  const script = `set -euo pipefail; repo_root="$1"; source "$repo_root/perf/lib/stack.sh"
refuse_reindexed_seed ${relevanceRange} ${loadedCount}`;
  return spawnSync("bash", ["-c", script, "bash", repoRoot], {
    env: stackShimEnvironment(
      environmentWithoutPerfSettings(),
      shimDirectory,
      path.join(workDirectory, "docker-calls"),
      { API_HOST_PORT: "1", DOCKER_RELEVANCE_SEED_COUNT: loadedCount, ...shimSettings },
    ),
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
}

describe("refuse_reindexed_seed", () => {
  it("passes when no index state holds a seeded id and every document is there", () => {
    const result = check({});

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.stderr, "");
  });

  it("fails, saying how many, when the indexer rewrote seeded documents", () => {
    const result = check({ DOCKER_SEED_INDEX_STATE_COUNT: "2" });

    assert.equal(result.status, 1);
    assert.match(result.stderr, /^The indexer rewrote 2 seeded search documents during the run/);
    assert.match(result.stderr, /nothing recorded/);
  });

  it("fails, saying how many are left, when a seeded document is gone or one was added", () => {
    // A document's index state goes with it, so only the count shows a delete.
    for (const count of ["167", "169"]) {
      const result = check({ DOCKER_RELEVANCE_SEED_COUNT: count });

      assert.equal(result.status, 1, count);
      assert.match(
        result.stderr,
        new RegExp(`^168 search documents were seeded and ${count} are left`),
      );
      assert.match(result.stderr, /nothing recorded/);
    }
  });

  it("fails when the documents can't be counted", async () => {
    await writeFile(
      path.join(shimDirectory, "docker"),
      '#!/usr/bin/env bash\nif [[ "$*" == *search_index_state* ]]; then echo 0; else exit 2; fi\n',
    );
    await chmod(path.join(shimDirectory, "docker"), 0o755);

    const result = check({});

    assert.equal(result.status, 1);
    assert.match(result.stderr, /^Could not count the seeded search documents/);
  });

  it("fails when the rows can't be counted", async () => {
    await writeFile(path.join(shimDirectory, "docker"), "#!/usr/bin/env bash\nexit 2\n");
    await chmod(path.join(shimDirectory, "docker"), 0o755);

    const result = check({});

    assert.equal(result.status, 1);
    assert.match(result.stderr, /^Could not count search\.search_index_state's rows/);
  });
});
