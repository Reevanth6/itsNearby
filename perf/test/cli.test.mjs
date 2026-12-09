// perf/record.mjs behaviour: record, gate, trends row and exit code (ST-003; NFR-01/02/13).
import assert from "node:assert/strict";
import { mkdtemp, readFile, readdir, rm, writeFile } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { main, parseRecordArguments } from "../lib/cli.mjs";
import { gate, k6Summary } from "./fixtures.mjs";

let workDirectory;
let summaryPath;
let gatePath;
let historyDirectory;
let decisionLogPath;

beforeEach(async () => {
  workDirectory = await mkdtemp(path.join(tmpdir(), "perf-cli-"));
  summaryPath = path.join(workDirectory, "localities.json");
  gatePath = path.join(workDirectory, "gate.json");
  historyDirectory = path.join(workDirectory, "history");
  decisionLogPath = path.join(workDirectory, "decision-log.md");
  await writeFile(summaryPath, JSON.stringify(k6Summary()));
  await writeFile(
    decisionLogPath,
    [
      "# Decision log",
      "",
      "## DEC-100 A proposal   (2026-12-12)",
      "Status: PROPOSED",
      "",
      "## DEC-099 The filter's cost is accepted   (2026-12-11)",
      "Status: APPROVED (by owner)",
      "Decision: the slowdown stays.",
      "Accepts perf slowdown: `search`, `localities`",
      "",
      "## DEC-098 Another scenario's slowdown is accepted   (2026-12-10)",
      "Status: APPROVED (by owner)",
      "Accepts perf slowdown: `localities-by-name`",
      "",
      "## DEC-096 A decision that only mentions localities in passing   (2026-12-09)",
      "Status: APPROVED (by owner)",
      "Decision: the `localities` list keeps its order.",
      "",
    ].join("\n"),
  );
  await writeFile(gatePath, JSON.stringify(gate));
});
afterEach(async () => {
  await rm(workDirectory, { recursive: true, force: true });
});

/** Command-line arguments from a { name: value } map, in the form `--name value`. */
function toArguments(optionValues) {
  return Object.entries(optionValues).flatMap(([name, value]) => [`--${name}`, value]);
}

function requiredOptions() {
  return {
    summary: summaryPath,
    scenario: "localities",
    profile: "smoke",
    environment: "local",
    "git-sha": "abc1234",
    dataset: '{"searchDocuments":0}',
  };
}

/** Required options plus a fixed date and the test's own history, gate and decision log. */
function recordArguments(extraOptions = {}) {
  return toArguments({
    ...requiredOptions(),
    date: "2026-12-10T02:00:00.000Z",
    "history-dir": historyDirectory,
    gate: gatePath,
    "decision-log": decisionLogPath,
    ...extraOptions,
  });
}

async function readRecord(fileName) {
  return JSON.parse(await readFile(path.join(historyDirectory, "localities", fileName), "utf8"));
}

describe("parseRecordArguments", () => {
  it("lists every missing required option with the usage", () => {
    assert.throws(
      () => parseRecordArguments(["--scenario", "localities"]),
      (error) => {
        assert.match(
          error.message,
          /Missing --summary, --profile, --environment, --git-sha, --dataset/,
        );
        assert.match(error.message, /Usage: node perf\/record\.mjs/);
        return true;
      },
    );
  });

  it("defaults the engine, note, date, history directory, gate file and decision log", () => {
    const options = parseRecordArguments(toArguments(requiredOptions()));
    assert.equal(options["search-engine"], "postgres");
    assert.equal(options.note, "");
    assert.equal(options.date, undefined);
    assert.equal(options["history-dir"], path.join("perf", "history"));
    assert.equal(options.gate, path.join("perf", "gate.json"));
    assert.equal(options["decision-log"], path.join("Docs", "decision-log.md"));
  });
});

describe("main", () => {
  it("records the run with its verdict, adds a trends row and exits 0 when it passes", async () => {
    const logLines = [];
    const exitCode = await main(recordArguments({ note: "first run" }), (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 0);
    assert.deepEqual(await readdir(path.join(historyDirectory, "localities")), [
      "2026-12-10T020000Z_abc1234.json",
    ]);
    assert.equal((await readRecord("2026-12-10T020000Z_abc1234.json")).verdict, "ok");
    const trends = await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8");
    const expectedRow =
      "| 2026-12-10 | abc1234 | localities | smoke @ local | postgres " +
      "| p95 6.9 (no baseline) | ok | first run |";
    assert.ok(trends.includes(expectedRow), trends);
    assert.match(logLines[0], /localities: p95 6\.9 ms \(target 300 ms\) → ok/);
    assert.match(logLines.at(-1), /recorded .*2026-12-10T020000Z_abc1234\.json/);
  });

  it("logs the reasons, stores the fail verdict and exits 1 when the gate fails", async () => {
    await writeFile(summaryPath, JSON.stringify(k6Summary({ p95: 450 })));
    const logLines = [];

    const exitCode = await main(recordArguments(), (line) => logLines.push(line));

    assert.equal(exitCode, 1);
    assert.match(logLines[0], /→ fail/);
    assert.match(logLines[1], /p95 450 ms is over the 300 ms target/);
    assert.equal((await readRecord("2026-12-10T020000Z_abc1234.json")).verdict, "fail");
  });

  it("does not let a failed run become the next run's baseline", async () => {
    await writeFile(summaryPath, JSON.stringify(k6Summary({ p95: 450 })));
    await main(recordArguments(), () => {});
    await writeFile(summaryPath, JSON.stringify(k6Summary()));

    const exitCode = await main(recordArguments({ date: "2026-12-11T02:00:00.000Z" }), () => {});

    assert.equal(exitCode, 0);
    const trends = await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8");
    const nextRunRow = trends.split("\n").find((row) => row.startsWith("| 2026-12-11 |"));
    assert.match(nextRunRow, /\(no baseline\)/);
  });

  it("fails and stores a search run whose requests fell back after a slow probe", async () => {
    // ST-032: perf/run.sh passes the fallbacks it counted in the API log during the measured run.
    const logLines = [];

    const exitCode = await main(recordArguments({ "probe-fallbacks": "6890" }), (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 1);
    assert.match(logLines[1], /10\.00% of requests fell back after a slow probe/);
    const record = await readRecord("2026-12-10T020000Z_abc1234.json");
    assert.deepEqual([record.verdict, record.probeFallbackRate], ["fail", 6890 / 68899]);
  });

  it("stores the share of requests that skipped best-effort work (ST-033)", async () => {
    const exitCode = await main(recordArguments({ "skipped-work": "68" }), () => {});

    assert.equal(exitCode, 0);
    const record = await readRecord("2026-12-10T020000Z_abc1234.json");
    assert.equal(record.skippedWorkRate, 68 / 68899);
  });

  it("stores the CPU time a request took in each container (ST-034)", async () => {
    const cpuUsec = JSON.stringify({ postgres: 68_899 * 90_000, api: 68_899 * 20_000 });

    await main(recordArguments({ "cpu-usec": cpuUsec }), () => {});

    const record = await readRecord("2026-12-10T020000Z_abc1234.json");
    assert.deepEqual(record.cpuMsPerRequest, { postgres: 90, api: 20 });
  });

  it("refuses a count from the API log that is not a whole number", () => {
    for (const option of ["probe-fallbacks", "skipped-work"]) {
      assert.throws(
        () => parseRecordArguments(toArguments({ ...requiredOptions(), [option]: "some" })),
        new RegExp(`--${option} must be a whole number, not "some"`),
      );
    }
  });

  it("explains a missing k6 summary instead of a bare ENOENT", async () => {
    await rm(summaryPath);
    await assert.rejects(
      main(recordArguments(), () => {}),
      /k6 wrote no summary for "localities"/,
    );
  });

  it("rethrows other errors reading the summary", async () => {
    await writeFile(summaryPath, "not json");
    await assert.rejects(
      main(recordArguments(), () => {}),
      SyntaxError,
    );
  });

  it("summarises the plan pass's statements into the record (07 SR-3)", async () => {
    const plansLogPath = path.join(workDirectory, "localities.plans.log");
    const plan = {
      "Query Text": "SELECT id\r\nFROM taxonomy.localities",
      Plan: { "Node Type": "Seq Scan" },
    };
    await writeFile(
      plansLogPath,
      [
        "2026-12-10 02:00:00.000 UTC [7] LOG:  duration: 1.25 ms  plan:",
        ...JSON.stringify(plan, null, 2)
          .split("\n")
          .map((line) => `\t${line}`),
      ].join("\n"),
    );

    await main(recordArguments({ "plans-log": plansLogPath }), () => {});

    const record = await readRecord("2026-12-10T020000Z_abc1234.json");
    assert.equal(record.plans.unreadablePlans, 0);
    assert.deepEqual(
      record.plans.statements.map(({ sql, calls, shapes }) => [sql, calls, shapes[0].shape]),
      [["SELECT id FROM taxonomy.localities", 1, "Seq Scan"]],
    );
  });

  it("keeps no plans in a record that had no plan pass", async () => {
    await main(recordArguments(), () => {});

    assert.equal((await readRecord("2026-12-10T020000Z_abc1234.json")).plans, undefined);
  });

  it("stores the baseline it compared with and the reasons in the record (ST-034)", async () => {
    await main(recordArguments(), () => {});

    await main(recordArguments({ date: "2026-12-11T02:00:00.000Z" }), () => {});

    const record = await readRecord("2026-12-11T020000Z_abc1234.json");
    assert.deepEqual(record.baseline, {
      medianP95Ms: 6.9,
      changePercent: 0,
      runs: [{ gitSha: "abc1234", date: "2026-12-10T02:00:00.000Z", p95: 6.9 }],
    });
    assert.deepEqual(record.reasons, []);
  });

  it("records controls ungated, then judges the change against them (DEC-022)", async () => {
    await writeFile(summaryPath, JSON.stringify(k6Summary({ p95: 8 })));
    const session = { role: "control", session: "s1", "git-sha": "parent1" };
    const firstControlExit = await main(
      recordArguments({ ...session, date: "2026-12-10T01:00:00.000Z" }),
      () => {},
    );
    await main(recordArguments({ ...session, date: "2026-12-10T03:00:00.000Z" }), () => {});
    await writeFile(summaryPath, JSON.stringify(k6Summary()));
    const logLines = [];

    const changeExit = await main(recordArguments({ role: "change", session: "s1" }), (line) =>
      logLines.push(line),
    );

    assert.deepEqual([firstControlExit, changeExit], [0, 0]);
    const controlRecord = await readRecord("2026-12-10T010000Z_parent1.json");
    assert.deepEqual(
      [controlRecord.verdict, controlRecord.role, controlRecord.session],
      ["control", "control", "s1"],
    );
    const changeRecord = await readRecord("2026-12-10T020000Z_abc1234.json");
    assert.equal(changeRecord.verdict, "improved");
    assert.deepEqual(
      changeRecord.baseline.runs.map((run) => run.gitSha),
      ["parent1", "parent1"],
    );
    assert.match(logLines[0], /→ improved/);
  });

  it("records an accepted slowdown as accepted and exits 0 (DEC-022)", async () => {
    await main(recordArguments(), () => {});
    await writeFile(summaryPath, JSON.stringify(k6Summary({ p95: 8 })));

    const exitCode = await main(
      recordArguments({
        date: "2026-12-11T02:00:00.000Z",
        "accept-regression": "DEC-099: the filter costs 16 %",
      }),
      () => {},
    );

    assert.equal(exitCode, 0);
    const record = await readRecord("2026-12-11T020000Z_abc1234.json");
    assert.deepEqual(
      [record.verdict, record.acceptedRegression],
      ["accepted", "DEC-099: the filter costs 16 %"],
    );
  });

  it("refuses an accepted slowdown the decision log doesn't back", async () => {
    await main(recordArguments(), () => {});
    for (const [decision, message] of [
      ["DEC-097: typo", /names DEC-097, which isn't in .*decision-log\.md/],
      ["DEC-100: still a proposal", /names DEC-100, which the owner hasn't approved/],
      [
        "DEC-098: another scenario",
        /names DEC-098, which has no "Accepts perf slowdown:" line naming `localities`/,
      ],
      [
        "DEC-096: in passing",
        /names DEC-096, which has no "Accepts perf slowdown:" line naming `localities`/,
      ],
    ])
      await assert.rejects(
        main(
          recordArguments({ date: "2026-12-11T02:00:00.000Z", "accept-regression": decision }),
          () => {},
        ),
        message,
      );
    assert.deepEqual(await readdir(path.join(historyDirectory, "localities")), [
      "2026-12-10T020000Z_abc1234.json",
    ]);
  });

  it("records a step of a --rates run with its session, ungated on the change (ST-034)", async () => {
    const step = { profile: "steady-30", role: "step" };
    await main(recordArguments({ ...step, session: "s1" }), () => {});
    await writeFile(summaryPath, JSON.stringify(k6Summary({ p95: 250 })));

    const exitCode = await main(
      recordArguments({ ...step, session: "s2", date: "2026-12-11T02:00:00.000Z" }),
      () => {},
    );

    assert.equal(exitCode, 0);
    const record = await readRecord("2026-12-11T020000Z_abc1234.json");
    assert.deepEqual([record.role, record.session, record.verdict], ["step", "s2", "ok"]);
    assert.equal(record.baseline.medianP95Ms, 6.9);
  });

  it("refuses a role without a session, a session without a role, or an unknown role", () => {
    const withRequired = (extraOptions) => toArguments({ ...requiredOptions(), ...extraOptions });
    assert.throws(
      () => parseRecordArguments(withRequired({ role: "control" })),
      /--role and --session go together/,
    );
    assert.throws(
      () => parseRecordArguments(withRequired({ session: "s1" })),
      /--role and --session go together/,
    );
    assert.throws(
      () => parseRecordArguments(withRequired({ role: "baseline", session: "s1" })),
      /--role must be control, change or step, not "baseline"/,
    );
  });

  it("refuses a scenario name that isn't lowercase words joined by hyphens", () => {
    for (const scenario of ["search.js", "../search", "search(", "Search"])
      assert.throws(
        () => parseRecordArguments(toArguments({ ...requiredOptions(), scenario })),
        /--scenario must be lowercase words joined by hyphens/,
      );
  });

  it("refuses an accepted slowdown in a --control session, which has no history baseline", () =>
    assert.throws(
      () =>
        parseRecordArguments(
          toArguments({
            ...requiredOptions(),
            role: "change",
            session: "s1",
            "accept-regression": "DEC-099: needed",
          }),
        ),
      /--accept-regression doesn't go with --role/,
    ));

  it("refuses to accept a slowdown that names no owner decision", () =>
    assert.throws(
      () =>
        parseRecordArguments(
          toArguments({ ...requiredOptions(), "accept-regression": "looks fine to me" }),
        ),
      /--accept-regression must name the owner's decision \(DEC-nnn\), not "looks fine to me"/,
    ));

  it("stamps the current time and logs to the console by default", async (context) => {
    const consoleLog = context.mock.method(console, "log", () => {});
    const argumentsWithoutDate = toArguments({
      ...requiredOptions(),
      "history-dir": historyDirectory,
      gate: gatePath,
    });

    const exitCode = await main(argumentsWithoutDate);

    assert.equal(exitCode, 0);
    const [recordFile] = await readdir(path.join(historyDirectory, "localities"));
    assert.match(recordFile, /^\d{4}-\d{2}-\d{2}T\d{6}Z_abc1234\.json$/);
    assert.ok(consoleLog.mock.callCount() >= 2);
  });
});
