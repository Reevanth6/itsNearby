// perf/run.sh --rates (ST-034), run for real from a copy of perf/ in a temporary checkout, with
// stand-ins for docker, curl and git: what it refuses, what each step measures and records, and how
// the run ends. The copy keeps its records and output away from this checkout's perf/history and
// perf/out, and lets the tests run side by side (on Windows a whole run takes 10-20 s, nearly all
// of it starting processes).
import assert from "node:assert/strict";
import { execFile } from "node:child_process";
import { existsSync } from "node:fs";
import { chmod, cp, mkdir, mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { fileURLToPath } from "node:url";
import { describe, it } from "node:test";
import { k6Summary } from "./fixtures.mjs";
import { toShellPath } from "./shell-paths.mjs";
import {
  environmentWithoutPerfSettings,
  stackShimEnvironment,
  writeStackShims,
} from "./stack-shims.mjs";

const perfDirectory = fileURLToPath(new URL("..", import.meta.url));
const runTimeoutMs = 120_000;

// What run.sh reads of perf/; history and out must start empty.
const copiedPaths = [
  "run.sh",
  "record.mjs",
  "steady-rates.mjs",
  "gate.json",
  "package.json",
  "lib",
  "k6",
  "data",
];

// Stands in for docker where a measured run needs more than a silent success, and passes every
// other call on to stack-shims.mjs's. K6_DIRECTORY holds <profile>.json, the summary k6 writes for
// a profile (none: k6 fails to start), as the summary of the scenario the call names, and
// <profile>.fallbacks, how many probe fallbacks the API logs meanwhile. A measured run uses 90 ms
// of Postgres's CPU and 20 ms of the API's for each of 450 requests, which the containers'
// cpu.stat then shows. Records are named by the second, so a measured run takes one. WARMUP makes a
// warm-up fail after writing a summary, or leave a directory where the summary goes, which rm -f
// can't remove.
const dockerShim = `#!/usr/bin/env bash
api_log="$K6_DIRECTORY/api.log"
call="$*"
case "$call" in
  *"PERF_PROFILE=warmup"*)
    echo "$call" >>"$DOCKER_CALLS_FILE"
    case "\${WARMUP:-}" in
      fails) cp "$K6_DIRECTORY/steady-10.json" "$CHECKOUT/perf/out/search.json"; exit 107 ;;
      leaves-a-directory) mkdir "$CHECKOUT/perf/out/search.json" ;;
    esac ;;
  *"PERF_PROFILE="*)
    echo "$call" >>"$DOCKER_CALLS_FILE"
    profile="\${call#*PERF_PROFILE=}"
    profile="\${profile%% *}"
    sleep 1
    echo $(($(<"$K6_DIRECTORY/postgres.cpu") + 450 * 90000)) >"$K6_DIRECTORY/postgres.cpu"
    echo $(($(<"$K6_DIRECTORY/api.cpu") + 450 * 20000)) >"$K6_DIRECTORY/api.cpu"
    if [[ ! -f "$K6_DIRECTORY/$profile.json" ]]; then exit 107; fi
    for ((index = 0; index < $(<"$K6_DIRECTORY/$profile.fallbacks"); index++)); do
      echo "warn: Search probe passed its timeout" >>"$api_log"
    done
    scenario="\${call##*/perf/k6/}"
    cp "$K6_DIRECTORY/$profile.json" "$CHECKOUT/perf/out/\${scenario%.js}.json" ;;
  *" exec -T "*" sh -c cat /sys/fs/cgroup/cpu.stat")
    if [[ "\${CPU_STAT:-}" == unreadable ]]; then exit 1; fi
    service="\${call#* exec -T }"
    printf 'usage_usec %s\\nuser_usec 1\\n' "$(<"$K6_DIRECTORY/\${service%% *}.cpu")" ;;
  *" exec -T api sh -c "*" mark "*) echo "\${@: -1}" >>"$api_log" ;;
  *" logs --no-color api") cat "$api_log" ;;
  *) exec "$STACK_DOCKER" "$@" ;;
esac
`;

const gitShim = `#!/usr/bin/env bash
if [[ "$*" == *"rev-parse --short HEAD" ]]; then echo abc1234; fi
`;

async function writeCommand(directory, name, script) {
  await mkdir(directory, { recursive: true });
  await writeFile(path.join(directory, name), script);
  await chmod(path.join(directory, name), 0o755);
}

const portOwnerScript = path.join("infra", "scripts", "api-port-owner.sh");

/** Copies what run.sh reads of perf/ into a new checkout and puts the stand-ins around it. */
async function createCheckout(context) {
  const workDirectory = await mkdtemp(path.join(tmpdir(), "perf-rates-"));
  context.after(() => rm(workDirectory, { recursive: true, force: true }));
  const checkout = path.join(workDirectory, "checkout");
  const k6Directory = path.join(workDirectory, "k6");
  const dockerCallsFile = path.join(workDirectory, "docker-calls");
  for (const copiedPath of copiedPaths)
    await cp(path.join(perfDirectory, copiedPath), path.join(checkout, "perf", copiedPath), {
      recursive: true,
    });
  // run.sh's stack helper checks who owns the API's port through infra/scripts (BUG-004).
  await cp(path.join(perfDirectory, "..", portOwnerScript), path.join(checkout, portOwnerScript));
  await mkdir(k6Directory);
  for (const service of ["postgres", "api"])
    await writeFile(path.join(k6Directory, `${service}.cpu`), "7000000\n");

  const stackDirectory = path.join(workDirectory, "stack-bin");
  const binDirectory = path.join(workDirectory, "bin");
  await writeStackShims(stackDirectory);
  await writeCommand(binDirectory, "docker", dockerShim);
  await writeCommand(binDirectory, "git", gitShim);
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
    K6_DIRECTORY: toShellPath(k6Directory),
    CHECKOUT: toShellPath(checkout),
    // A port nothing listens on, so the check passes whatever this machine runs on 5080.
    API_HOST_PORT: "1",
  };
  return { checkout, k6Directory, dockerCallsFile, environment };
}

/** Runs the checkout's run.sh; resolves to its exit status and output, whatever the status. */
function runPerfScript({ checkout, environment }, runArguments, extraEnvironment = {}) {
  const script = toShellPath(path.join(checkout, "perf", "run.sh"));
  const options = {
    env: { ...environment, ...extraEnvironment },
    encoding: "utf8",
    timeout: runTimeoutMs,
  };
  return new Promise((resolve) => {
    execFile("bash", [script, ...runArguments], options, (error, stdout, stderr) =>
      resolve({ status: error === null ? 0 : error.code, stdout, stderr }),
    );
  });
}

/**
 * Has the stand-in k6 write a summary of 450 requests with this p95 for a steady profile, with
 * search-filters.js's submetrics for each of `filterSets`.
 */
async function letK6Measure(
  { k6Directory },
  profile,
  { p95, probeFallbacks = 0, filterSets = [] },
) {
  const summary = k6Summary({ p95 });
  summary.metrics["http_reqs{scenario:default}"].values.count = 450;
  for (const filterSet of filterSets) {
    const trend = (p50, setP95) => ({ type: "trend", values: { "p(50)": p50, "p(95)": setP95 } });
    summary.metrics[`http_req_duration{filterSet:${filterSet}}`] = trend(80, p95);
    summary.metrics[`search_no_results{filterSet:${filterSet}}`] = {
      type: "rate",
      values: { rate: 0.5 },
    };
    summary.metrics[`search_radius_km{filterSet:${filterSet}}`] = trend(20, 50);
  }
  await writeFile(path.join(k6Directory, `${profile}.json`), JSON.stringify(summary));
  await writeFile(path.join(k6Directory, `${profile}.fallbacks`), `${probeFallbacks}\n`);
}

/** The checkout's records of a scenario (search by default), oldest first. */
async function readSearchRecords({ checkout }, scenario = "search") {
  const directory = path.join(checkout, "perf", "history", scenario);
  const fileNames = (await readdir(directory)).sort();
  return Promise.all(
    fileNames.map(async (fileName) =>
      JSON.parse(await readFile(path.join(directory, fileName), "utf8")),
    ),
  );
}

describe("perf/run.sh --rates", { concurrency: true }, () => {
  it("holds each rate in turn over 5 lakh documents, records it and reports the highest held", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });
    await letK6Measure(run, "steady-20", { p95: 300, probeFallbacks: 9 });

    const result = await runPerfScript(run, ["search", "--rates", "10,20"]);

    // A step that fails is what the run looks for, so the run passes.
    assert.equal(result.status, 0, result.stderr);
    assert.match(
      result.stdout,
      /\| 10 req\/s \| 10 req\/s \| 240 ms \| 0 % \| 0 % \| 0 % \| 90 ms \| 0\.7 \| 20 ms \| ok \|/,
    );
    assert.match(
      result.stdout,
      /\| 20 req\/s .* \| 2 % \| .* \| fail: 2\.00% of requests fell back/,
    );
    assert.match(result.stdout, /\nsearch holds 10 req\/s and fails at 20 req\/s\.\n/);

    const records = await readSearchRecords(run);
    assert.deepEqual(
      records.map(({ profile, gitSha, role, verdict }) => [profile, gitSha, role, verdict]),
      [
        ["steady-10", "abc1234", "step", "ok"],
        ["steady-20", "abc1234", "step", "fail"],
      ],
    );
    assert.match(records[0].session, /^steady-abc1234-\d{8}T\d{6}Z$/);
    assert.equal(records[1].session, records[0].session);
    assert.deepEqual(records[0].cpuMsPerRequest, { postgres: 90, api: 20 });

    const dockerCalls = await readFile(run.dockerCallsFile, "utf8");
    assert.match(dockerCalls, /document_count=500000/);
    assert.deepEqual(
      [...dockerCalls.matchAll(/PERF_PROFILE=(\S+)/g)].map(([, profile]) => profile),
      ["warmup", "steady-10", "warmup", "steady-20"],
    );
    // No plan pass: the plans don't depend on the rate.
    assert.doesNotMatch(dockerCalls, /stop worker/);
  });

  it("records nothing and fails when the indexer rewrote a seeded document (ST-051 design §18)", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });

    const result = await runPerfScript(run, ["search", "--rates", "10"], {
      DOCKER_SEED_INDEX_STATE_COUNT: "3",
    });

    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stderr, /The indexer rewrote 3 seeded search documents during the run/);
    assert.equal(existsSync(path.join(run.checkout, "perf", "history", "search")), false);
    const dockerCalls = await readFile(run.dockerCallsFile, "utf8");
    // The synthetic documents and the branches behind their offers; the rows go on loading and on exit.
    const range =
      "aggregate_id BETWEEN '00000000-0000-7000-9000-000000000000' AND '00000000-0000-7000-9001-";
    assert.equal(
      dockerCalls.split(`SELECT count(*) FROM search.search_index_state WHERE ${range}`).length,
      2,
    );
    assert.equal(
      dockerCalls.split(`DELETE FROM search.search_index_state WHERE ${range}`).length,
      3,
    );
  });

  it("fails when a rate couldn't be recorded, naming it, and still reports the others", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });

    const result = await runPerfScript(run, ["search", "--rates", "10,20"]);

    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stdout, /\| 10 req\/s .* \| ok \|\n\nNo record of search at 20 req\/s/);
    assert.match(result.stderr, /Not every rate was recorded: search/);
  });

  it("doesn't measure after a warm-up that failed, or whose output it can't remove", async (context) => {
    for (const [warmup, message, isOutputLeft] of [
      ["fails", "Warm-up of search failed (exit 107); not measuring it.", false],
      [
        "leaves-a-directory",
        "Could not remove what the warm-up of search wrote; not measuring it.",
        true,
      ],
    ]) {
      const run = await createCheckout(context);
      await letK6Measure(run, "steady-10", { p95: 240 });

      const result = await runPerfScript(run, ["search", "--rates", "10"], { WARMUP: warmup });

      assert.equal(result.status, 1, warmup);
      assert.ok(result.stderr.includes(message), result.stderr);
      assert.match(result.stdout, /No record of search at 10 req\/s/, warmup);
      assert.doesNotMatch(await readFile(run.dockerCallsFile, "utf8"), /PERF_PROFILE=steady/);
      // What a warm-up wrote must never be taken for a measured run.
      const outputPath = path.join(run.checkout, "perf", "out", "search.json");
      assert.equal(existsSync(outputPath), isOutputLeft, warmup);
    }
  });

  it("records a step without its CPU time when the containers' can't be read, and says so", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });

    const result = await runPerfScript(run, ["search", "--rates", "10"], {
      CPU_STAT: "unreadable",
    });

    assert.equal(result.status, 0, result.stderr);
    assert.match(
      result.stderr,
      /Could not read the containers' CPU time; the search record has none/,
    );
    const [record] = await readSearchRecords(run);
    assert.equal("cpuMsPerRequest" in record, false);
  });

  it("counts the API log for the scenarios gate.json lists, and reports the filter sets (DEC-026 item 5)", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240, probeFallbacks: 9, filterSets: ["stock"] });

    const result = await runPerfScript(run, ["search-filters", "--rates", "10"]);

    assert.equal(result.status, 0, result.stderr);
    const [record] = await readSearchRecords(run, "search-filters");
    assert.equal(record.probeFallbackRate, 0.02);
    assert.equal(record.skippedWorkRate, 0);
    assert.deepEqual(record.byFilterSet, {
      stock: { p95: 240, noResultRate: 0.5, radiusKm: { p50: 20, p95: 50 } },
    });
    assert.match(result.stdout, /\| 10 req\/s \| stock \| 240 ms \| 50 % \| 20 km \| 50 km \|/);
  });

  it("makes every offer's stock stale after the load with PERF_STALE_STOCK=1, as a dataset apart", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });

    const result = await runPerfScript(run, ["search", "--rates", "10"], { PERF_STALE_STOCK: "1" });

    assert.equal(result.status, 0, result.stderr);
    const [record] = await readSearchRecords(run);
    assert.match(record.dataset.version, /^\d+-stale-stock$/);
    const dockerCalls = await readFile(run.dockerCallsFile, "utf8");
    const loadAt = dockerCalls.indexOf("document_count=500000");
    const ageAt = dockerCalls.indexOf("SET stock_confirmed_at = now() - interval '8 days'");
    assert.ok(loadAt !== -1 && ageAt > loadAt, "the stock is aged after the load");
    assert.match(
      dockerCalls.slice(ageAt),
      /WHERE doc_kind = 'OFFER' AND id BETWEEN '00000000-0000-7000-9000-/,
    );
  });

  it("measures the stocked shops as a dataset apart, with their owners for the offer updates", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 40 });

    const result = await runPerfScript(run, ["provider-offer-update", "--rates", "10"], {
      PERF_STOCKED_SHOPS: "1",
      DOCKER_PROVIDER_OWNER_COUNT: "100",
    });

    assert.equal(result.status, 0, result.stderr);
    assert.match(
      result.stdout,
      /Loading 500000 synthetic search documents \(perf\/data\/stocked-shops\.sql\)/,
    );
    assert.match(result.stdout, /Loading 100 shop owners/);
    const [record] = await readSearchRecords(run, "provider-offer-update");
    assert.match(record.dataset.version, /^stocked-\d+$/);
    // Its sign-ins would count as the writes' CPU time.
    assert.equal("cpuMsPerRequest" in record, false);
    const dockerCalls = await readFile(run.dockerCallsFile, "utf8");
    assert.match(dockerCalls, /-e PERF_SEARCH_DOCUMENTS=500000 /);
    // What an earlier run left goes before the load, what this one wrote after it, each with the worker stopped.
    assert.deepEqual(
      [...dockerCalls.matchAll(/ (stop|start) worker\n/g)].map(([, action]) => action),
      ["stop", "start", "stop", "start"],
    );
  });

  it("doesn't measure while the worker still indexes what a write left", async (context) => {
    const run = await createCheckout(context);
    await letK6Measure(run, "steady-10", { p95: 240 });

    const result = await runPerfScript(run, ["search", "--rates", "10"], {
      DOCKER_INDEX_BACKLOG: "unknown",
    });

    assert.equal(result.status, 1, result.stderr);
    assert.match(result.stderr, /The index wasn't up to date before the search run/);
    assert.doesNotMatch(await readFile(run.dockerCallsFile, "utf8"), /PERF_PROFILE=/);
  });

  it("refuses PERF_STALE_STOCK other than 1, before touching the stack", async (context) => {
    const run = await createCheckout(context);
    for (const value of ["yes", "0", "true"]) {
      const result = await runPerfScript(run, ["search", "--rates", "10"], {
        PERF_STALE_STOCK: value,
      });
      assert.equal(result.status, 2, value);
      assert.match(result.stderr, /PERF_STALE_STOCK is 1 or unset/, value);
    }
    assert.equal(existsSync(run.dockerCallsFile), false);
  });

  it("refuses rates that aren't whole numbers rising from 1, before touching the stack", async (context) => {
    const run = await createCheckout(context);
    for (const rates of ["fast", "0,10", "10,", "10;20", "20,10", "10,10", "2.5"]) {
      const result = await runPerfScript(run, ["search", "--rates", rates]);
      assert.equal(result.status, 2, rates);
      assert.match(result.stderr, /--rates takes whole requests a second, lowest first/, rates);
    }
    assert.equal(existsSync(run.dockerCallsFile), false);
  });

  it("refuses an option without its value, such as an unset variable, before touching the stack", async (context) => {
    const run = await createCheckout(context);
    for (const option of ["--rates", "--profile", "--control", "--accept-regression"])
      for (const optionArguments of [[option, ""], [option]]) {
        const result = await runPerfScript(run, ["search", ...optionArguments]);
        assert.equal(result.status, 2, optionArguments.join("="));
        assert.match(result.stderr, new RegExp(`^${option} needs a value\\.`));
      }
    assert.equal(existsSync(run.dockerCallsFile), false);
  });

  it("refuses to go with a profile, a control or an accepted regression", async (context) => {
    const run = await createCheckout(context);
    for (const option of [
      ["--profile", "smoke"],
      ["--control", "HEAD"],
      ["--accept-regression", "DEC-099: needed"],
    ]) {
      const result = await runPerfScript(run, ["search", "--rates", "10", ...option]);
      assert.equal(result.status, 2, option[0]);
      assert.match(result.stderr, /--rates doesn't go with --profile, --control or/, option[0]);
    }
  });
});
