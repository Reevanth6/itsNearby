// Regression gate rules (developer performance-testing reference: Gate; NFR-01/02/13).
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  baselineRuns,
  controlRuns,
  datasetVersionOf,
  evaluateRun,
  formatPercent,
  haveSameSizeDatasets,
  isBaselineCandidate,
  isComparable,
  median,
  p95TargetFor,
  RunRole,
  sizeBand,
  trendsRow,
  Verdict,
} from "../lib/gate.mjs";
import { gate, historyWithP95, runRecord } from "./fixtures.mjs";

describe("median", () => {
  it("takes the middle value of an odd-length list", () =>
    assert.equal(median([300, 100, 200]), 200));
  it("averages the two middle values of an even-length list", () =>
    assert.equal(median([400, 100, 300, 200]), 250));
});

describe("sizeBand", () => {
  it("puts an empty table in band 0", () => assert.equal(sizeBand(0), 0));
  it("bands by order of magnitude", () => {
    assert.equal(sizeBand(20_000), 5);
    assert.equal(sizeBand(99_999), 5);
    assert.equal(sizeBand(20_000_000), 8);
  });
});

describe("haveSameSizeDatasets", () => {
  it("accepts datasets whose every table is in the same band", () =>
    assert.equal(
      haveSameSizeDatasets(
        { searchDocuments: 0, categories: 379, localities: 7 },
        { searchDocuments: 0, categories: 412, localities: 9 },
      ),
      true,
    ));
  it("rejects datasets where any one table is in another band (ST-023: 9 to 379 categories)", () =>
    assert.equal(
      haveSameSizeDatasets(
        { searchDocuments: 0, categories: 379 },
        { searchDocuments: 0, categories: 9 },
      ),
      false,
    ));
  it("takes a table missing from either record as empty", () => {
    assert.equal(
      haveSameSizeDatasets({ searchDocuments: 0 }, { searchDocuments: 0, offers: 0 }),
      true,
    );
    assert.equal(
      haveSameSizeDatasets({ searchDocuments: 0, offers: 0 }, { searchDocuments: 0 }),
      true,
    );
    assert.equal(haveSameSizeDatasets({ searchDocuments: 0 }, { categories: 379 }), false);
  });
});

describe("isComparable", () => {
  it("accepts a run with the same scenario, profile, environment, engine and dataset band", () => {
    assert.equal(isComparable(runRecord(), runRecord({ dataset: { searchDocuments: 0 } })), true);
  });
  for (const [field, value] of [
    ["scenario", "categories"],
    ["profile", "baseline"],
    ["environment", "ci-github"],
    ["searchEngine", "opensearch"],
    ["dataset", { searchDocuments: 2_000_000 }],
  ]) {
    it(`rejects a run with a different ${field}`, () => {
      assert.equal(isComparable(runRecord(), runRecord({ [field]: value })), false);
    });
  }
});

describe("dataset versions (ST-034)", () => {
  it("takes a dataset with no version as version 1", () => {
    assert.equal(datasetVersionOf({ searchDocuments: 40000 }), 1);
    assert.equal(datasetVersionOf({ version: 2, searchDocuments: 40000 }), 2);
  });

  it("never compares runs over different versions of the synthetic documents", () => {
    const run = runRecord({ dataset: { version: 2, searchDocuments: 40000 } });
    const sameShape = runRecord({ dataset: { version: 2, searchDocuments: 41000 } });
    const oldShape = runRecord({ dataset: { searchDocuments: 40000 } });
    assert.equal(isComparable(run, sameShape), true);
    assert.equal(isComparable(run, oldShape), false);
  });

  it("doesn't band the version as if it were a table", () =>
    assert.equal(haveSameSizeDatasets({ version: 2 }, { version: 30 }), true));
});

describe("p95TargetFor", () => {
  it("uses the scenario's own NFR target", () => assert.equal(p95TargetFor("search", gate), 500));
  it("falls back to the default API target", () =>
    assert.equal(p95TargetFor("localities", gate), 300));
});

describe("baselineRuns (NFR-01/02: regression baseline)", () => {
  it("keeps only the last 5 earlier comparable runs, oldest first", () => {
    const history = [
      ...historyWithP95([10, 20, 30, 40, 50, 60]).reverse(),
      runRecord({ date: "2026-12-11T02:00:00.000Z", gitSha: "later" }),
      runRecord({ date: "2026-12-09T02:00:00.000Z", environment: "ci-github" }),
    ];
    const baseline = baselineRuns(runRecord(), history, gate);
    assert.deepEqual(
      baseline.map((previousRun) => previousRun.latencyMs.p95),
      [20, 30, 40, 50, 60],
    );
  });

  it("leaves out failed runs, so a repeated regression never becomes the median", () => {
    const history = historyWithP95([100, 115, 115, 115]).map((previousRun, index) =>
      index === 0 ? previousRun : { ...previousRun, verdict: Verdict.fail },
    );
    const baseline = baselineRuns(runRecord(), history, gate);
    assert.deepEqual(
      baseline.map((previousRun) => previousRun.latencyMs.p95),
      [100],
    );
  });

  it("leaves out runs of uncommitted code", () => {
    const history = [
      ...historyWithP95([100]),
      runRecord({ date: "2026-12-05T02:00:00.000Z", gitSha: "abc1234-dirty" }),
    ];
    assert.deepEqual(
      baselineRuns(runRecord(), history, gate).map((previousRun) => previousRun.gitSha),
      ["sha0"],
    );
  });
});

describe("isBaselineCandidate (NFR-01/02)", () => {
  it("accepts ok, warn, improved and accepted runs, and older records with no verdict", () => {
    for (const verdict of [
      Verdict.ok,
      Verdict.warn,
      Verdict.improved,
      Verdict.accepted,
      undefined,
    ]) {
      assert.equal(isBaselineCandidate(runRecord({ verdict })), true);
    }
  });

  it("leaves out control runs: they measure an older sha for one session (DEC-022)", () => {
    const controlRun = runRecord({
      role: RunRole.control,
      session: "s1",
      verdict: Verdict.control,
    });
    assert.equal(isBaselineCandidate(controlRun), false);
  });
});

describe("baselineRuns after an accepted slowdown (DEC-022)", () => {
  it("starts at the latest run that accepted a slowdown", () => {
    const history = historyWithP95([100, 100, 120, 121]).map((previousRun, index) =>
      index === 2
        ? { ...previousRun, acceptedRegression: "DEC-099: needed", verdict: Verdict.accepted }
        : previousRun,
    );
    assert.deepEqual(
      baselineRuns(runRecord(), history, gate).map((previousRun) => previousRun.latencyMs.p95),
      [120, 121],
    );
  });

  it("doesn't restart at a run that carried an acceptance but had nothing to accept", () => {
    const history = historyWithP95([100, 104]).map((previousRun, index) =>
      index === 1
        ? { ...previousRun, acceptedRegression: "DEC-099: needed", verdict: Verdict.ok }
        : previousRun,
    );
    assert.deepEqual(
      baselineRuns(runRecord(), history, gate).map((previousRun) => previousRun.latencyMs.p95),
      [100, 104],
    );
  });

  it("ignores an acceptance whose run failed for another reason", () => {
    const history = historyWithP95([100, 300]).map((previousRun, index) =>
      index === 1
        ? { ...previousRun, acceptedRegression: "DEC-099: needed", verdict: Verdict.fail }
        : previousRun,
    );
    assert.deepEqual(
      baselineRuns(runRecord(), history, gate).map((previousRun) => previousRun.latencyMs.p95),
      [100],
    );
  });
});

describe("controlRuns (perf/run.sh --control, DEC-022)", () => {
  const change = runRecord({ role: RunRole.change, session: "s1" });
  const control = (overrides) =>
    runRecord({ role: RunRole.control, session: "s1", verdict: Verdict.control, ...overrides });

  it("takes the comparable control runs of the change's own session, oldest first", () => {
    const history = [
      control({ date: "2026-12-10T02:20:00.000Z", gitSha: "after" }),
      control({ date: "2026-12-10T01:40:00.000Z", gitSha: "before" }),
      control({ session: "s2", gitSha: "other session" }),
      control({ environment: "ci-github", gitSha: "other environment" }),
      runRecord({ gitSha: "plain run" }),
    ];
    assert.deepEqual(
      controlRuns(change, history, gate).map((previousRun) => previousRun.gitSha),
      ["before", "after"],
    );
  });

  it("leaves out a control that didn't measure the full work, so its p95 means nothing", () => {
    const history = [
      control({ gitSha: "clean", errorRate: 0.01 }),
      control({ gitSha: "erroring", errorRate: 0.2 }),
      control({ gitSha: "falling back", probeFallbackRate: 0.05 }),
      control({ gitSha: "skipping work", skippedWorkRate: 0.05 }),
      control({ gitSha: "short of its rate", droppedIterationRate: 0.05 }),
    ];
    assert.deepEqual(
      controlRuns(change, history, gate).map((previousRun) => previousRun.gitSha),
      ["clean"],
    );
  });

  it("refuses a change with no usable control runs, rather than judge it against nothing", () => {
    assert.throws(
      () => controlRuns(change, [runRecord()], gate),
      /^Error: The localities change of session s1 has no usable control runs$/,
    );
    assert.throws(
      () => controlRuns(change, [control({ errorRate: 0.5 })], gate),
      /no usable control runs; left out: 2026-12-10T02:00:00\.000Z: error rate 50\.00% is over 1%$/,
    );
  });

  it("is the baseline of a change, controls after it included", () => {
    const history = [control({ date: "2026-12-10T03:00:00.000Z" }), ...historyWithP95([50])];
    assert.deepEqual(
      baselineRuns(change, history, gate).map((previousRun) => previousRun.date),
      ["2026-12-10T03:00:00.000Z"],
    );
  });
});

describe("evaluateRun", () => {
  it("passes a first run under the target with no baseline", () => {
    const evaluation = evaluateRun(runRecord(), [], gate);
    assert.equal(evaluation.verdict, Verdict.ok);
    assert.equal(evaluation.baselineMedianP95Ms, null);
    assert.equal(evaluation.changePercent, null);
    assert.equal(evaluation.p95TargetMs, 300);
    assert.deepEqual(evaluation.reasons, []);
    assert.deepEqual(evaluation.baseline, { medianP95Ms: null, changePercent: null, runs: [] });
  });

  it("lists the baseline's runs, median and change, so a record explains itself (ST-034)", () => {
    const evaluation = evaluateRun(runRecord(), historyWithP95([90, 110]), gate);
    assert.deepEqual(evaluation.baseline, {
      medianP95Ms: 100,
      changePercent: 0,
      runs: [
        { gitSha: "sha0", date: "2026-12-01T02:00:00.000Z", p95: 90 },
        { gitSha: "sha1", date: "2026-12-02T02:00:00.000Z", p95: 110 },
      ],
    });
  });

  it("judges a change against its session's control runs (DEC-022)", () => {
    const controls = [130, 90].map((p95, index) =>
      runRecord({
        role: RunRole.control,
        session: "s1",
        verdict: Verdict.control,
        date: `2026-12-10T0${index + 1}:30:00.000Z`,
        latencyMs: { p50: 4, p95, p99: 150 },
      }),
    );
    const change = runRecord({
      role: RunRole.change,
      session: "s1",
      latencyMs: { p50: 4, p95: 125, p99: 150 },
    });

    const evaluation = evaluateRun(change, [...historyWithP95([80]), ...controls], gate);

    assert.equal(evaluation.verdict, Verdict.fail);
    assert.equal(evaluation.baselineMedianP95Ms, 110);
    assert.match(evaluation.reasons[0], /regressed \+13\.6% against the median of 2 control runs/);
  });

  it("warns about a change 5–10 % slower than its controls in the same words", () => {
    const control = runRecord({ role: RunRole.control, session: "s1", verdict: Verdict.control });
    const change = runRecord({
      role: RunRole.change,
      session: "s1",
      date: "2026-12-10T03:00:00.000Z",
      latencyMs: { p50: 4, p95: 107, p99: 150 },
    });
    const evaluation = evaluateRun(change, [control], gate);
    assert.equal(evaluation.verdict, Verdict.warn);
    assert.match(evaluation.reasons[0], /worse than 1 control run$/);
  });

  it("never gates a control run, however slow, but keeps its reasons", () => {
    const slowControl = runRecord({
      role: RunRole.control,
      session: "s1",
      latencyMs: { p50: 4, p95: 400, p99: 450 },
    });
    const evaluation = evaluateRun(slowControl, historyWithP95([100]), gate);
    assert.equal(evaluation.verdict, Verdict.control);
    assert.equal(evaluation.baselineMedianP95Ms, null);
    assert.deepEqual(evaluation.reasons, ["p95 400 ms is over the 300 ms target"]);
  });

  it("judges a step of a --rates run on the limits, not on the change (ST-034)", () => {
    // Near its limit a scenario's p95 swings too far to judge (DEC-024: 365 ms to 3.1 s).
    const step = (p95, overrides = {}) =>
      runRecord({
        role: RunRole.step,
        session: "s1",
        latencyMs: { p50: 4, p95, p99: 150 },
        ...overrides,
      });
    const history = historyWithP95([100]);

    const slowerStep = evaluateRun(step(200), history, gate);

    assert.equal(slowerStep.verdict, Verdict.ok);
    assert.deepEqual(slowerStep.reasons, []);
    assert.equal(slowerStep.changePercent, 100);
    assert.equal(evaluateRun(step(50), history, gate).verdict, Verdict.ok);
    assert.equal(evaluateRun(step(301), history, gate).verdict, Verdict.fail);
    const shortOfItsRate = step(100, { droppedIterationRate: 0.5 });
    assert.equal(evaluateRun(shortOfItsRate, history, gate).verdict, Verdict.fail);
  });

  it("accepts a relative regression the owner's decision names, and says so", () => {
    const run = runRecord({
      acceptedRegression: "DEC-099: the new filter costs 12 %",
      latencyMs: { p50: 4, p95: 112, p99: 150 },
    });
    const evaluation = evaluateRun(run, historyWithP95([100]), gate);
    assert.equal(evaluation.verdict, Verdict.accepted);
    assert.deepEqual(evaluation.reasons, [
      "p95 regressed +12.0% against 1 run, accepted: DEC-099: the new filter costs 12 %",
    ]);
  });

  it("still fails an accepted regression that breaks the NFR target", () => {
    const run = runRecord({
      acceptedRegression: "DEC-099: needed",
      latencyMs: { p50: 4, p95: 330, p99: 400 },
    });
    assert.equal(evaluateRun(run, historyWithP95([100]), gate).verdict, Verdict.fail);
  });

  it("gives an acceptance with no regression to accept its plain verdict", () => {
    const run = runRecord({ acceptedRegression: "DEC-099: needed" });
    assert.equal(evaluateRun(run, historyWithP95([100]), gate).verdict, Verdict.ok);
  });

  it("fails when p95 is over the NFR target, even with no baseline", () => {
    const evaluation = evaluateRun(
      runRecord({ latencyMs: { p50: 100, p95: 301, p99: 400 } }),
      [],
      gate,
    );
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.match(evaluation.reasons[0], /p95 301 ms is over the 300 ms target/);
  });

  it("fails when a query kind's p95 is over the target, as its k6 threshold fails the run (ST-034)", () => {
    const byQueryKind = { en: { p95: 300 }, kn: { p95: 340.2 }, place: { p95: 410 } };
    for (const role of [undefined, RunRole.step]) {
      const evaluation = evaluateRun(runRecord({ role, byQueryKind }), [], gate);
      assert.equal(evaluation.verdict, Verdict.fail);
      assert.deepEqual(evaluation.reasons, [
        "p95 is over the 300 ms target for some query kinds: kn 340.2 ms, place 410 ms",
      ]);
    }
  });

  it("fails when a filter set's p95 is over the target, beside the query kinds (DEC-026 item 5)", () => {
    const byFilterSet = {
      both: { p95: 320, noResultRate: 0.4, radiusKm: { p50: 20, p95: 50 } },
      stock: { p95: 290, noResultRate: 0.3, radiusKm: { p50: 10, p95: 50 } },
    };
    const run = runRecord({ byQueryKind: { place: { p95: 410 } }, byFilterSet });
    assert.deepEqual(evaluateRun(run, [], gate).reasons, [
      "p95 is over the 300 ms target for some query kinds: place 410 ms",
      "p95 is over the 300 ms target for some filter sets: both 320 ms",
    ]);
    const withinTarget = runRecord({ byFilterSet: { stock: byFilterSet.stock } });
    assert.equal(evaluateRun(withinTarget, [], gate).verdict, Verdict.ok);
  });

  it("leaves the query kinds out when the run's own p95 is over the target", () => {
    const run = runRecord({
      latencyMs: { p50: 100, p95: 301, p99: 400 },
      byQueryKind: { place: { p95: 410 } },
    });
    assert.deepEqual(evaluateRun(run, [], gate).reasons, ["p95 301 ms is over the 300 ms target"]);
  });

  it("fails when p95 regresses more than 10 % against the rolling median", () => {
    const evaluation = evaluateRun(
      runRecord({ latencyMs: { p50: 4, p95: 111, p99: 150 } }),
      historyWithP95([100]),
      gate,
    );
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.equal(evaluation.baselineMedianP95Ms, 100);
    assert.match(evaluation.reasons[0], /regressed \+11\.0% against 1 run$/);
  });

  it("warns when p95 is 5–10 % worse", () => {
    const evaluation = evaluateRun(
      runRecord({ latencyMs: { p50: 4, p95: 107, p99: 150 } }),
      historyWithP95([100]),
      gate,
    );
    assert.equal(evaluation.verdict, Verdict.warn);
    assert.match(evaluation.reasons[0], /\+7\.0% worse/);
  });

  it("does not warn at exactly 5 % worse", () => {
    const evaluation = evaluateRun(
      runRecord({ latencyMs: { p50: 4, p95: 105, p99: 150 } }),
      historyWithP95([100]),
      gate,
    );
    assert.equal(evaluation.verdict, Verdict.ok);
  });

  it("warns when the error rate is over 0.5 %", () => {
    const evaluation = evaluateRun(runRecord({ errorRate: 0.006 }), [], gate);
    assert.equal(evaluation.verdict, Verdict.warn);
    assert.match(evaluation.reasons[0], /error rate 0\.60% is high/);
  });

  it("fails when the error rate is over 1 %, however fast the requests were", () => {
    // Found in the first real run: every request failed (BUG-002) and the gate only warned.
    const evaluation = evaluateRun(runRecord({ errorRate: 1 }), [], gate);
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.match(evaluation.reasons[0], /error rate 100\.00% is over 1%/);
  });

  it("fails a search where over 1 % of requests fell back after a slow probe (07 SR-7)", () => {
    // ST-032: every probe timed out and p95 still passed, measured on the 10 km fallback.
    const run = runRecord({ scenario: "search", probeFallbackRate: 0.5 });
    const evaluation = evaluateRun(run, [], gate);
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.deepEqual(evaluation.reasons, [
      "50.00% of requests fell back after a slow probe (over 1%)",
    ]);
  });

  it("allows a search up to 1 % of fallbacks", () => {
    const run = runRecord({ scenario: "search", probeFallbackRate: 0.01 });
    assert.equal(evaluateRun(run, [], gate).verdict, Verdict.ok);
  });

  it("refuses a search run that doesn't carry its fallbacks, rather than pass it", () => {
    assert.throws(
      () => evaluateRun(runRecord({ scenario: "search" }), [], gate),
      /A search run must carry its probe fallbacks \(--probe-fallbacks\)/,
    );
  });

  it("refuses to judge fallbacks with no limit in the gate, rather than pass them", () => {
    const run = runRecord({ scenario: "search", probeFallbackRate: 0.5 });
    const { probeFallbackRateFail, ...gateWithoutLimit } = gate;
    assert.equal(probeFallbackRateFail, 0.01);
    assert.throws(
      () => evaluateRun(run, [], gateWithoutLimit),
      /The gate has no probeFallbackRateFail for a run with probe fallbacks/,
    );
  });

  it("refuses a gate whose fallback scenarios aren't a list, rather than pass every run", () => {
    for (const probeFallbackScenarios of [undefined, "search"]) {
      assert.throws(
        () =>
          evaluateRun(runRecord({ scenario: "search" }), [], { ...gate, probeFallbackScenarios }),
        /The gate's probeFallbackScenarios must list the scenarios that count probe fallbacks/,
      );
    }
  });

  it("fails signed-in suggestions where over 1 % skipped best-effort work (ST-033)", () => {
    // Recents left out after a slow consent check or history read keep p95 low by doing less.
    const run = runRecord({ scenario: "suggestions-signed-in", skippedWorkRate: 0.25 });
    const evaluation = evaluateRun(run, [], gate);
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.deepEqual(evaluation.reasons, ["25.00% of requests skipped best-effort work (over 1%)"]);
  });

  it("allows up to 1 % of skipped work", () => {
    const run = runRecord({ scenario: "suggestions-signed-in", skippedWorkRate: 0.01 });
    assert.equal(evaluateRun(run, [], gate).verdict, Verdict.ok);
  });

  it("refuses a signed-in suggestions run that doesn't carry its skipped work", () => {
    assert.throws(
      () => evaluateRun(runRecord({ scenario: "suggestions-signed-in" }), [], gate),
      /A suggestions-signed-in run must carry its skipped work \(--skipped-work\)/,
    );
  });

  it("refuses to judge skipped work with no limit in the gate, or no scenario list", () => {
    const run = runRecord({ scenario: "suggestions-signed-in", skippedWorkRate: 0.5 });
    const { skippedWorkRateFail, ...gateWithoutLimit } = gate;
    assert.equal(skippedWorkRateFail, 0.01);
    assert.throws(
      () => evaluateRun(run, [], gateWithoutLimit),
      /The gate has no skippedWorkRateFail for a run with skipped work/,
    );
    assert.throws(
      () => evaluateRun(run, [], { ...gate, skippedWorkScenarios: undefined }),
      /The gate's skippedWorkScenarios must list the scenarios that count skipped work/,
    );
  });

  it("fails a run that dropped over 1 % of its iterations: it sent less than its rate", () => {
    // ST-034: the first 5-lakh search baseline sent 13.8 of 50 req/s, a lighter load than named.
    const run = runRecord({ profile: "baseline", droppedIterationRate: 0.72 });
    const evaluation = evaluateRun(run, [], gate);
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.deepEqual(evaluation.reasons, [
      "72.00% of the profile's iterations were dropped (over 1%): k6 ran out of virtual users," +
        " so the run sent less than its rate",
    ]);
  });

  it("allows up to 1 % of dropped iterations; judges records without the rate as before", () => {
    const withinLimit = runRecord({ profile: "baseline", droppedIterationRate: 0.01 });
    assert.equal(evaluateRun(withinLimit, [], gate).verdict, Verdict.ok);
    assert.equal(evaluateRun(runRecord(), [], gate).verdict, Verdict.ok);
  });

  it("refuses to judge dropped iterations with no limit in the gate", () => {
    const { droppedIterationRateFail, ...gateWithoutLimit } = gate;
    assert.equal(droppedIterationRateFail, 0.01);
    assert.throws(
      () => evaluateRun(runRecord({ droppedIterationRate: 0 }), [], gateWithoutLimit),
      /The gate has no droppedIterationRateFail for a run with dropped iterations/,
    );
  });

  it("marks an improvement of more than 10 %", () => {
    const evaluation = evaluateRun(
      runRecord({ latencyMs: { p50: 4, p95: 80, p99: 150 } }),
      historyWithP95([100]),
      gate,
    );
    assert.equal(evaluation.verdict, Verdict.improved);
    assert.equal(evaluation.changePercent, -20);
  });

  it("reports a failure ahead of a warning", () => {
    const run = runRecord({ errorRate: 0.006, latencyMs: { p50: 4, p95: 350, p99: 400 } });
    const evaluation = evaluateRun(run, [], gate);
    assert.equal(evaluation.verdict, Verdict.fail);
    assert.deepEqual(evaluation.reasons, [
      "p95 350 ms is over the 300 ms target",
      "error rate 0.60% is high",
    ]);
  });
});

describe("formatPercent", () => {
  it("signs regressions with +", () => assert.equal(formatPercent(3.456), "+3.5%"));
  it("keeps the minus sign for improvements", () => assert.equal(formatPercent(-12), "-12.0%"));
  it("shows no sign for no change", () => assert.equal(formatPercent(0), "0.0%"));
});

describe("trendsRow", () => {
  it("shows 'no baseline' without a history, and the verdict's reasons beside the note", () => {
    const run = runRecord({ latencyMs: { p50: 100, p95: 301, p99: 400 }, errorRate: 0.02 });
    const row = trendsRow(run, evaluateRun(run, [], gate), "new index");
    assert.equal(
      row,
      "| 2026-12-10 | abc1234 | localities | smoke @ local | postgres | p95 301 (no baseline) " +
        "| fail: p95 301 ms is over the 300 ms target; error rate 2.00% is over 1% | new index |",
    );
  });

  it("marks a control run and a change's control median (DEC-022)", () => {
    const control = runRecord({ role: RunRole.control, session: "s1", verdict: Verdict.control });
    const change = runRecord({
      role: RunRole.change,
      session: "s1",
      date: "2026-12-10T03:00:00.000Z",
      latencyMs: { p50: 4, p95: 103, p99: 150 },
    });
    assert.match(
      trendsRow(control, evaluateRun(control, [], gate), "before"),
      /\| p95 100 \(control\) \| control \| before \|$/,
    );
    assert.match(
      trendsRow(change, evaluateRun(change, [control], gate), ""),
      /\| p95 103 \(control median 100, \+3\.0%\) \| ok \|  \|$/,
    );
  });

  it("shows the baseline median, the change and the note", () => {
    const run = runRecord({ latencyMs: { p50: 4, p95: 103, p99: 150 } });
    const row = trendsRow(run, evaluateRun(run, historyWithP95([100]), gate), "new index");
    assert.equal(
      row,
      "| 2026-12-10 | abc1234 | localities | smoke @ local | postgres " +
        "| p95 103 (median 100, +3.0%) | ok | new index |",
    );
  });

  it("escapes a | in the note or an accepted decision's reason, which would split the cell", () => {
    const run = runRecord({
      acceptedRegression: "DEC-099: rating | verified filters",
      latencyMs: { p50: 4, p95: 112, p99: 150 },
    });
    const row = trendsRow(run, evaluateRun(run, historyWithP95([100]), gate), "index a|b");
    assert.equal(
      row.slice(row.indexOf("accepted: DEC-099")),
      "accepted: DEC-099: rating \\| verified filters | index a\\|b |",
    );
  });
});
