// 07 SR-3 plan summaries: auto_explain's JSON entries in a Postgres log, per statement and shape.
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  normalisedSql,
  parsePlanLog,
  planShape,
  statementIdOf,
  summarisePlans,
} from "../lib/plans.mjs";

const prefix = "2026-12-09 07:12:19.999 UTC [49]";

/** An auto_explain entry as Postgres writes it: the duration line, then tab-indented JSON. */
function logEntry(durationMs, queryText, plan) {
  const json = JSON.stringify({ "Query Text": queryText, Plan: plan }, null, 2);
  return [
    `${prefix} LOG:  duration: ${durationMs} ms  plan:`,
    ...json.split("\n").map((line) => `\t${line}`),
  ].join("\n");
}

const indexScan = {
  "Node Type": "Index Scan",
  "Relation Name": "categories",
  "Index Name": "categories_pkey",
  "Shared Hit Blocks": 4,
  "Shared Read Blocks": 1,
};
const bitmapProbe = {
  "Node Type": "Bitmap Heap Scan",
  "Relation Name": "search_documents",
  "Shared Hit Blocks": 60,
  Plans: [
    {
      "Node Type": "BitmapAnd",
      Plans: [
        { "Node Type": "Bitmap Index Scan", "Index Name": "ix_sd_tsv" },
        { "Node Type": "Bitmap Index Scan", "Index Name": "ix_sd_point" },
      ],
    },
  ],
};

describe("parsePlanLog", () => {
  it("reads each entry's duration and plan, skipping other log lines", () => {
    const log = [
      `${prefix} LOG:  perf-plans-mark search start`,
      logEntry(7.498, "SELECT 1", indexScan),
      `${prefix} LOG:  checkpoint starting: time`,
      logEntry(0.05, "SELECT 2", indexScan),
    ].join("\r\n");

    const { entries, unreadableCount } = parsePlanLog(log);

    assert.equal(unreadableCount, 0);
    assert.deepEqual(
      entries.map((entry) => [entry.durationMs, entry.plan["Query Text"]]),
      [
        [7.498, "SELECT 1"],
        [0.05, "SELECT 2"],
      ],
    );
  });

  it("counts an entry another message split, instead of failing the record", () => {
    const [firstLine, ...jsonLines] = logEntry(3, "SELECT 1", indexScan).split("\n");
    const splitEntry = [firstLine, ...jsonLines.slice(0, 3)].join("\n");

    const { entries, unreadableCount } = parsePlanLog(
      [splitEntry, `${prefix} LOG:  another message`, logEntry(1, "SELECT 2", indexScan)].join(
        "\n",
      ),
    );

    assert.equal(unreadableCount, 1);
    assert.deepEqual(
      entries.map((entry) => entry.plan["Query Text"]),
      ["SELECT 2"],
    );
  });

  it("counts an entry without its statement's text or plan tree", () => {
    const entryOf = (fields) =>
      [`${prefix} LOG:  duration: 2 ms  plan:`, `\t${JSON.stringify(fields)}`].join("\n");
    const log = [
      entryOf({ Plan: indexScan }),
      entryOf({ "Query Text": "SELECT 1" }),
      entryOf({ "Query Text": "SELECT 1", Plan: null }),
      entryOf({ "Query Text": "SELECT 1", Plan: [indexScan] }),
      logEntry(1, "SELECT 2", indexScan),
    ].join("\n");

    const parsed = parsePlanLog(log);

    assert.equal(parsed.unreadableCount, 4);
    assert.deepEqual(
      parsed.entries.map((entry) => entry.plan["Query Text"]),
      ["SELECT 2"],
    );
    const summary = summarisePlans(parsed);
    assert.equal(summary.unreadablePlans, 4);
    assert.deepEqual(
      summary.statements.map(({ sql }) => sql),
      ["SELECT 2"],
    );
  });

  it("reads an empty log as no plans", () =>
    assert.deepEqual(parsePlanLog(""), { entries: [], unreadableCount: 0 }));
});

describe("statements and shapes", () => {
  it("treats a statement the same whatever its line endings and spacing", () => {
    assert.equal(normalisedSql("SELECT a\r\n  FROM b\n"), "SELECT a FROM b");
    assert.equal(statementIdOf("SELECT a\r\nFROM b"), statementIdOf("SELECT a\nFROM b"));
    assert.match(statementIdOf("SELECT 1"), /^[0-9a-f]{12}$/);
  });

  it("writes a plan tree on one line with relations, indexes and CTEs (07 SR-3 BitmapAnd)", () => {
    assert.equal(
      planShape({
        "Node Type": "Sort",
        Plans: [{ "Node Type": "CTE Scan", "CTE Name": "matched" }, bitmapProbe],
      }),
      "Sort(CTE Scan CTE matched, Bitmap Heap Scan on search_documents(BitmapAnd(" +
        "Bitmap Index Scan using ix_sd_tsv, Bitmap Index Scan using ix_sd_point)))",
    );
  });

  it("leaves out subplans that read no data, such as parameters computed over unnest()", () => {
    const parameterSubplan = {
      "Node Type": "Aggregate",
      Plans: [{ "Node Type": "Function Scan" }, { "Node Type": "Function Scan" }],
    };
    assert.equal(
      planShape({ "Node Type": "Limit", Plans: [parameterSubplan, bitmapProbe] }),
      "Limit(Bitmap Heap Scan on search_documents(BitmapAnd(" +
        "Bitmap Index Scan using ix_sd_tsv, Bitmap Index Scan using ix_sd_point)))",
    );
    assert.equal(planShape({ "Node Type": "Result", Plans: [parameterSubplan] }), "Result");
  });
});

describe("summarisePlans", () => {
  it("groups runs per statement and shape, slowest statement and most used shape first", () => {
    const summary = summarisePlans({
      entries: [
        {
          durationMs: 2.004,
          plan: { "Query Text": "SELECT  name\nFROM categories", Plan: indexScan },
        },
        { durationMs: 40.126, plan: { "Query Text": "WITH probe", Plan: bitmapProbe } },
        {
          durationMs: 3.5,
          plan: { "Query Text": "SELECT name\r\nFROM categories", Plan: indexScan },
        },
        {
          durationMs: 9,
          plan: {
            "Query Text": "SELECT name FROM categories",
            Plan: { "Node Type": "Seq Scan", "Relation Name": "categories" },
          },
        },
      ],
      unreadableCount: 2,
    });

    assert.equal(summary.unreadablePlans, 2);
    assert.deepEqual(
      summary.statements.map(({ sql, calls, maxMs, maxSharedBlocks }) => ({
        sql,
        calls,
        maxMs,
        maxSharedBlocks,
      })),
      [
        { sql: "WITH probe", calls: 1, maxMs: 40.13, maxSharedBlocks: 60 },
        { sql: "SELECT name FROM categories", calls: 3, maxMs: 9, maxSharedBlocks: 5 },
      ],
    );
    assert.deepEqual(summary.statements[1].shapes, [
      {
        shape: "Index Scan on categories using categories_pkey",
        calls: 2,
        maxMs: 3.5,
        maxSharedBlocks: 5,
      },
      { shape: "Seq Scan on categories", calls: 1, maxMs: 9, maxSharedBlocks: 0 },
    ]);
    assert.equal(summary.statements[1].statementId, statementIdOf("SELECT name FROM categories"));
  });

  it("names the plans logged without SQL text: our SQL functions, run while planning (07 SR-3)", () => {
    // search.reach_box(constants) logs {"Query Text": "", "Plan": {"Node Type": "Result"}}.
    const summary = summarisePlans({
      entries: [{ durationMs: 0.04, plan: { "Query Text": "", Plan: { "Node Type": "Result" } } }],
      unreadableCount: 0,
    });

    assert.deepEqual(
      summary.statements.map(({ statementId, sql, calls }) => [statementId, sql, calls]),
      [[statementIdOf(""), "(no SQL text: an SQL function's body, run while planning)", 1]],
    );
  });

  it("keeps only the start of a long statement's text", () => {
    const longSql = `SELECT ${"column_name, ".repeat(30)}1`;
    const summary = summarisePlans({
      entries: [{ durationMs: 1, plan: { "Query Text": longSql, Plan: indexScan } }],
      unreadableCount: 0,
    });

    assert.equal(summary.statements[0].sql, longSql.slice(0, 120));
  });
});
