// perf/run.sh --rates (ST-034): the steady profiles' names, and the report over a run's steps.
import assert from "node:assert/strict";
import { mkdtemp, rm } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { RunRole, Verdict } from "../lib/gate.mjs";
import { writeRunRecord } from "../lib/history.mjs";
import { main } from "../lib/steady-rates-cli.mjs";
import { steadyRateOf, steadyRatesReport } from "../lib/steady-rates.mjs";
import { runRecord } from "./fixtures.mjs";

/** A search step at `rate` that held it; override any field. */
function searchStep(rate, overrides = {}) {
  return runRecord({
    scenario: "search",
    profile: `steady-${rate}`,
    role: RunRole.step,
    session: "s1",
    date: `2026-12-10T02:${rate}:00.000Z`,
    latencyMs: { p50: 60, p95: 240, p99: 300 },
    rps: rate,
    droppedIterationRate: 0,
    probeFallbackRate: 0.002,
    skippedWorkRate: 0,
    cpuMsPerRequest: { postgres: 90, api: 20.5 },
    verdict: Verdict.ok,
    reasons: [],
    ...overrides,
  });
}

/** A step past the rate search gives out at. */
function failedStep(rate) {
  return searchStep(rate, {
    latencyMs: { p50: 900, p95: 6800, p99: 9000 },
    rps: 24,
    errorRate: 0.015,
    droppedIterationRate: 0.28,
    probeFallbackRate: 0.59,
    cpuMsPerRequest: { postgres: 250, api: 22 },
    verdict: Verdict.fail,
    reasons: ["p95 6800 ms is over the 500 ms target", "error rate 1.50% is over 1%"],
  });
}

describe("steadyRateOf", () => {
  it("reads the requests a second from a steady profile's name", () =>
    assert.equal(steadyRateOf("steady-30"), 30));

  it("gives null for any other profile", () => {
    for (const profile of [
      "smoke",
      "steady-",
      "steady-0",
      "steady-07",
      "steady-2.5",
      "unsteady-30",
    ])
      assert.equal(steadyRateOf(profile), null, profile);
  });
});

describe("steadyRatesReport", () => {
  it("shows what each rate cost, lowest first, and the highest rate held", () => {
    const { text, missingRates } = steadyRatesReport(
      "search",
      [10, 40],
      [failedStep(40), searchStep(10)],
    );

    assert.deepEqual(missingRates, []);
    assert.deepEqual(text.split("\n"), [
      "| Rate | Sent | p95 | Errors | Probe fallbacks | Skipped work | Postgres CPU per request " +
        "| Postgres CPUs in use | API CPU per request | Verdict |",
      "|---|---|---|---|---|---|---|---|---|---|",
      "| 10 req/s | 10 req/s | 240 ms | 0 % | 0.2 % | 0 % | 90 ms | 0.9 | 20.5 ms | ok |",
      "| 40 req/s | 28.8 req/s | 6800 ms | 1.5 % | 59 % | 0 % | 250 ms | 6 | 22 ms " +
        "| fail: p95 6800 ms is over the 500 ms target; error rate 1.50% is over 1% |",
      "",
      "search holds 10 req/s and fails at 40 req/s.",
    ]);
  });

  it("says when every rate held, or not even the lowest", () => {
    const lastLineOf = (steps) =>
      steadyRatesReport("search", [10, 20], steps).text.split("\n").at(-1);

    assert.equal(
      lastLineOf([searchStep(10), searchStep(20)]),
      "search holds every rate measured, up to 20 req/s.",
    );
    // A pass above a failed rate is chance, so it doesn't count.
    assert.equal(
      lastLineOf([failedStep(10), searchStep(20)]),
      "search fails at 10 req/s, the lowest rate measured.",
    );
  });

  it("leaves out what a scenario doesn't count and CPU times that couldn't be read", () => {
    const step = searchStep(10, {
      probeFallbackRate: undefined,
      skippedWorkRate: undefined,
      cpuMsPerRequest: undefined,
    });
    const row = steadyRatesReport("search", [10], [step]).text.split("\n")[2];
    assert.equal(row, "| 10 req/s | 10 req/s | 240 ms | 0 % | - | - | - | - | - | ok |");
  });

  it("adds a table per filter set when the steps have them (search-filters, DEC-026 item 5)", () => {
    const byFilterSet = {
      both: { p95: 260, noResultRate: 0.62, radiusKm: { p50: 50, p95: 50 } },
      stock: { p95: 251.5, noResultRate: 0.41, radiusKm: { p50: 20, p95: 50 } },
    };
    const step = searchStep(10, { scenario: "search-filters", byFilterSet });
    const lines = steadyRatesReport("search-filters", [10], [step]).text.split("\n");
    assert.deepEqual(lines.slice(3, 8), [
      "",
      "| Rate | Filter set | p95 | No results | Radius p50 | Radius p95 |",
      "|---|---|---|---|---|---|",
      "| 10 req/s | both | 260 ms | 62 % | 50 km | 50 km |",
      "| 10 req/s | stock | 251.5 ms | 41 % | 20 km | 50 km |",
    ]);
    assert.equal(
      steadyRatesReport("search", [10], [searchStep(10)]).text.includes("Filter set"),
      false,
    );
  });

  it("names the rates without a record instead of judging the rest", () => {
    const { text, missingRates } = steadyRatesReport("search", [10, 20, 30], [searchStep(10)]);

    assert.deepEqual(missingRates, [20, 30]);
    assert.equal(
      text.split("\n").at(-1),
      "No record of search at 20, 30 req/s: see the run's output.",
    );
  });
});

describe("perf/steady-rates.mjs", () => {
  let historyDirectory;

  beforeEach(async () => {
    historyDirectory = await mkdtemp(path.join(tmpdir(), "perf-steady-rates-"));
  });
  afterEach(async () => {
    await rm(historyDirectory, { recursive: true, force: true });
  });

  function reportArguments(rates) {
    return ["--scenario", "search", "--session", "s1", "--rates", rates].concat([
      "--history-dir",
      historyDirectory,
    ]);
  }

  it("reports the session's steps from the history and exits 0, whatever their verdicts", async () => {
    await writeRunRecord(historyDirectory, searchStep(10));
    await writeRunRecord(historyDirectory, failedStep(40));
    await writeRunRecord(historyDirectory, searchStep(20, { session: "s2" }));
    const output = [];

    const exitCode = await main(reportArguments("10,40"), (text) => output.push(text));

    assert.equal(exitCode, 0);
    assert.match(output.join("\n"), /search holds 10 req\/s and fails at 40 req\/s\.$/);
    assert.doesNotMatch(output.join("\n"), /\| 20 req\/s \|/);
  });

  it("exits 1 when a rate has no record, printing to the console by default", async (context) => {
    const consoleLog = context.mock.method(console, "log", () => {});

    assert.equal(await main(reportArguments("10")), 1);
    assert.match(consoleLog.mock.calls[0].arguments[0], /No record of search at 10 req\/s/);
  });

  it("lists the options it misses", async () => {
    await assert.rejects(
      main(["--session", "s1"]),
      /Missing --scenario, --rates\nUsage: node perf/,
    );
  });
});
