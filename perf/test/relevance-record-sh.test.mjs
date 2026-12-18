// perf/relevance/run.sh up to its record step (ST-051 design §18): the run records only when the
// indexer left the seed's documents alone. Runs a copy of the script in a new checkout, with
// stack-shims.mjs's docker and curl, a docker that also keeps the API log's marker lines, a git
// that reports a clean tree, and a node that stands in for evaluate.mjs: it adds each call's
// arguments as a line to $NODE_CALLS_FILE and writes an empty results file where --output says.
import assert from "node:assert/strict";
import { execFile } from "node:child_process";
import { chmod, cp, mkdir, mkdtemp, readFile, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { describe, it } from "node:test";
import {
  environmentWithoutPerfSettings,
  stackShimEnvironment,
  writeStackShims,
} from "./stack-shims.mjs";
import { toShellPath } from "./shell-paths.mjs";

const repoDirectory = fileURLToPath(new URL("../..", import.meta.url));
const runTimeoutMs = 60_000;
// What run.sh reads of the repository, copied into each checkout.
const copiedPaths = [
  "perf/relevance/run.sh",
  "perf/relevance/seed.sql",
  "perf/relevance/documents.json",
  "perf/lib",
  "perf/data/provider-branches.sql",
  "infra/scripts/api-port-owner.sh",
];
const seedRange =
  "aggregate_id BETWEEN '00000000-0000-7000-9100-000000000000' AND '00000000-0000-7000-9100-ffffffffffff'";

const dockerShim = `#!/usr/bin/env bash
api_log="$WORK_DIRECTORY/api.log"
case "$*" in
  *" exec -T api sh -c "*" mark "*) echo "\${@: -1}" >>"$api_log" ;;
  *" logs --no-color api") cat "$api_log" ;;
  *) exec "$STACK_DOCKER" "$@" ;;
esac
`;

const gitShim = `#!/usr/bin/env bash
if [[ "$*" == *"rev-parse --short HEAD" ]]; then echo abc1234; fi
`;

const nodeShim = `#!/usr/bin/env bash
printf '%s\\n' "$*" >>"$NODE_CALLS_FILE"
arguments=("$@")
for ((index = 0; index < \${#arguments[@]}; index++)); do
  if [[ "\${arguments[index]}" == --output ]]; then
    mkdir -p "$(dirname "\${arguments[index + 1]}")"
    echo '{}' >"\${arguments[index + 1]}"
  fi
done
`;

async function writeCommand(directory, name, script) {
  await mkdir(directory, { recursive: true });
  await writeFile(path.join(directory, name), script);
  await chmod(path.join(directory, name), 0o755);
}

/** Copies what run.sh reads into a new checkout and puts the stand-ins around it. */
async function createCheckout(context) {
  const workDirectory = await mkdtemp(path.join(tmpdir(), "perf-relevance-record-"));
  context.after(() => rm(workDirectory, { recursive: true, force: true }));
  const checkout = path.join(workDirectory, "checkout");
  for (const copiedPath of copiedPaths)
    await cp(path.join(repoDirectory, copiedPath), path.join(checkout, copiedPath), {
      recursive: true,
    });
  const stackDirectory = path.join(workDirectory, "stack-bin");
  const binDirectory = path.join(workDirectory, "bin");
  await writeStackShims(stackDirectory);
  await writeCommand(binDirectory, "docker", dockerShim);
  await writeCommand(binDirectory, "git", gitShim);
  await writeCommand(binDirectory, "node", nodeShim);
  const dockerCallsFile = path.join(workDirectory, "docker-calls");
  const nodeCallsFile = path.join(workDirectory, "node-calls");
  const stackEnvironment = stackShimEnvironment(
    environmentWithoutPerfSettings(),
    stackDirectory,
    dockerCallsFile,
  );
  const environment = {
    ...stackEnvironment,
    PATH: `${binDirectory}${path.delimiter}${stackEnvironment.PATH}`,
    PERF_RUN_LOCK: toShellPath(path.join(workDirectory, "run.lock")),
    STACK_DOCKER: toShellPath(path.join(stackDirectory, "docker")),
    WORK_DIRECTORY: toShellPath(workDirectory),
    NODE_CALLS_FILE: toShellPath(nodeCallsFile),
    // A port nothing listens on, so the port-owner check passes whatever this machine runs on 5080.
    API_HOST_PORT: "1",
  };
  return { checkout, environment, dockerCallsFile, nodeCallsFile };
}

/** Runs the checkout's run.sh; resolves to its exit status and output, whatever the status. */
function runRelevanceScript({ checkout, environment }, shimSettings = {}) {
  const script = toShellPath(path.join(checkout, "perf", "relevance", "run.sh"));
  const options = {
    env: { ...environment, ...shimSettings },
    encoding: "utf8",
    timeout: runTimeoutMs,
  };
  return new Promise((resolve) => {
    execFile("bash", [script], options, (error, stdout, stderr) =>
      resolve({ status: error === null ? 0 : error.code, stdout, stderr }),
    );
  });
}

/** The lines of a stand-in's calls file whose arguments hold `text`. */
async function callsHolding(callsFile, text) {
  const calls = await readFile(callsFile, "utf8");
  return calls.split("\n").filter((call) => call.includes(text));
}

describe("perf/relevance/run.sh's record step", { concurrency: true }, () => {
  it("records the run when no seeded document was rewritten", async (context) => {
    const run = await createCheckout(context);

    const result = await runRelevanceScript(run);

    assert.equal(result.status, 0, result.stderr);
    assert.equal((await callsHolding(run.nodeCallsFile, " measure ")).length, 2);
    assert.equal((await callsHolding(run.nodeCallsFile, " record ")).length, 1);
  });

  it("records nothing and fails when the indexer rewrote a seeded document (ST-051 design §18)", async (context) => {
    const run = await createCheckout(context);

    const result = await runRelevanceScript(run, { DOCKER_SEED_INDEX_STATE_COUNT: "2" });

    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stderr, /The indexer rewrote 2 seeded search documents during the run/);
    assert.deepEqual(await callsHolding(run.nodeCallsFile, " record "), []);
    // Counted once after the corpus ran; the rows go on loading and on exit.
    const indexStateCalls = await callsHolding(
      run.dockerCallsFile,
      `search.search_index_state WHERE ${seedRange}`,
    );
    assert.deepEqual(
      indexStateCalls.map((call) => call.match(/(SELECT count\(\*\)|DELETE) FROM/)[1]),
      ["DELETE", "SELECT count(*)", "DELETE"],
    );
  });
});
