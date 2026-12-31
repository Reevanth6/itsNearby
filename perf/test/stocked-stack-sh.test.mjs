// What perf/lib/stack.sh does for the stocked shops' runs (ST-060 design §23.16 item 5): waiting for the worker's
// index, and taking the shop owners away. Run in bash with a stand-in for docker that logs each call and answers
// from ANSWERS_FILE, a line a query, the last one again once they run out.
import assert from "node:assert/strict";
import { spawnSync } from "node:child_process";
import { chmod, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { afterEach, beforeEach, describe, it } from "node:test";
import { toShellPath } from "./shell-paths.mjs";
import { environmentWithoutPerfSettings } from "./stack-shims.mjs";

const repoRoot = toShellPath(fileURLToPath(new URL("../..", import.meta.url)));
const runTimeoutMs = 60_000;

// "fails" as the answer ends the call as psql does when the server is gone; statements on standard input are kept.
const dockerShim = `#!/usr/bin/env bash
case "$*" in
  *" -tA -c "*)
    echo query >>"$CALLS_FILE"
    answer="$(head -n 1 "$ANSWERS_FILE")"
    if [[ "$(wc -l <"$ANSWERS_FILE")" -gt 1 ]]; then
      tail -n +2 "$ANSWERS_FILE" >"$ANSWERS_FILE.rest" && mv "$ANSWERS_FILE.rest" "$ANSWERS_FILE"
    fi
    if [[ "$answer" == fails ]]; then exit 2; fi
    echo "$answer" ;;
  *" psql "*) { echo statements; cat; } >>"$CALLS_FILE" ;;
  *) echo "\${@: -2}" >>"$CALLS_FILE" ;;
esac
`;

let workDirectory;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-stocked-stack-"));
  await mkdir(path.join(workDirectory, "bin"));
  for (const [name, script] of [
    ["docker", dockerShim],
    ["sleep", "#!/usr/bin/env bash\n"],
  ]) {
    await writeFile(path.join(workDirectory, "bin", name), script);
    await chmod(path.join(workDirectory, "bin", name), 0o755);
  }
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/** Runs `command` after stack.sh, as the run scripts do, with docker answering `answers` in turn. */
async function runInBash(command, answers) {
  const answersFile = path.join(workDirectory, "answers");
  const callsFile = path.join(workDirectory, "calls");
  await writeFile(answersFile, `${answers.join("\n")}\n`);
  await writeFile(callsFile, "");
  const script = `set -euo pipefail; repo_root="$1"; source "$repo_root/perf/lib/stack.sh"\n${command}`;
  const result = spawnSync("bash", ["-c", script, "bash", repoRoot], {
    env: {
      ...environmentWithoutPerfSettings(),
      PATH: `${path.join(workDirectory, "bin")}${path.delimiter}${process.env.PATH}`,
      API_HOST_PORT: "1",
      ANSWERS_FILE: toShellPath(answersFile),
      CALLS_FILE: toShellPath(callsFile),
    },
    encoding: "utf8",
    timeout: runTimeoutMs,
  });
  return { ...result, calls: await readFile(callsFile, "utf8") };
}

describe("wait_for_indexing", () => {
  it("asks until nothing is left", async () => {
    const result = await runInBash("wait_for_indexing", ["40", "3", "0"]);

    assert.equal(result.status, 0, result.stderr);
    assert.equal(result.calls, "query\nquery\nquery\n");
  });

  it("gives up after its time, saying how much is left", async () => {
    const result = await runInBash("index_backlog_timeout_seconds=4; wait_for_indexing", ["7"]);

    assert.equal(result.status, 1);
    assert.match(result.stderr, /^The worker still has 7 events and index jobs to go after 4s\./);
    assert.equal(result.calls, "query\nquery\nquery\n");
  });

  it("fails at once when what is left can't be counted", async () => {
    for (const answer of ["fails", ""]) {
      const result = await runInBash("wait_for_indexing", [answer]);

      assert.equal(result.status, 1, answer);
      assert.match(result.stderr, /Could not count the events and index jobs/);
      assert.equal(result.calls, "query\n");
    }
  });
});

describe("remove_provider_owners", () => {
  it("leaves the worker alone when there are none, or the database can't say", async () => {
    for (const answer of ["0", "fails"]) {
      const result = await runInBash("remove_provider_owners", [answer]);

      assert.equal(result.status, 0, result.stderr);
      assert.equal(result.calls, "query\n");
    }
  });

  it("removes their rows in one transaction while the worker is stopped", async () => {
    const result = await runInBash("remove_provider_owners", ["100"]);

    assert.equal(result.status, 0, result.stderr);
    assert.match(
      result.calls,
      /^query\nstop worker\nstatements\nBEGIN;\n[^]*COMMIT;\nstart worker\n$/,
    );
    const deletes = result.calls.split("\n").filter((line) => line.startsWith("DELETE FROM "));
    // The offers' own rows, then what they stand on; a user's consents are append-only, so users stay.
    assert.deepEqual(
      deletes.map((line) => line.split(" ")[2]),
      [
        "search.search_documents",
        "search.search_index_state",
        "search.branch_availability",
        "catalog.offer_price_history",
        "catalog.offer_stock_confirmations",
        "catalog.offer_service_confirmations",
        "catalog.offers",
        "catalog.catalog_items",
        "identity.role_assignments",
        "provider.branches",
        "provider.businesses",
      ],
    );
    for (const line of deletes)
      assert.match(line, / BETWEEN '00000000-0000-7000-9002-000000000000' AND/, line);
  });
});
