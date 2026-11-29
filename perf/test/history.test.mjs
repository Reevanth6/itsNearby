// History files and TRENDS.md (developer performance-testing reference: Layout, TRENDS.md row).
import assert from "node:assert/strict";
import { mkdtemp, readFile, rm, writeFile, mkdir } from "node:fs/promises";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import { prependTrendsRow, readHistory, trendsHeader, writeRunRecord } from "../lib/history.mjs";
import { runRecord } from "./fixtures.mjs";

let historyDirectory;
beforeEach(async () => {
  historyDirectory = await mkdtemp(path.join(tmpdir(), "perf-history-"));
});
afterEach(async () => {
  await rm(historyDirectory, { recursive: true, force: true });
});

describe("readHistory and writeRunRecord", () => {
  it("returns no runs for a scenario that has never been recorded", async () => {
    assert.deepEqual(await readHistory(historyDirectory, "localities"), []);
  });

  it("reads back every recorded run and ignores files that are not run records", async () => {
    const recordPath = await writeRunRecord(historyDirectory, runRecord());
    await writeRunRecord(historyDirectory, runRecord({ gitSha: "def5678" }));
    await writeFile(path.join(historyDirectory, "localities", "notes.txt"), "not a record");

    assert.equal(recordPath, path.join(historyDirectory, "localities", "2026-12-10_abc1234.json"));
    const shas = (await readHistory(historyDirectory, "localities"))
      .map((run) => run.gitSha)
      .sort();
    assert.deepEqual(shas, ["abc1234", "def5678"]);
  });

  it("replaces a record from the same day and sha", async () => {
    await writeRunRecord(historyDirectory, runRecord({ rps: 10 }));
    await writeRunRecord(historyDirectory, runRecord({ rps: 20 }));
    const history = await readHistory(historyDirectory, "localities");
    assert.deepEqual(
      history.map((run) => run.rps),
      [20],
    );
  });
});

describe("prependTrendsRow", () => {
  it("creates TRENDS.md with its header when missing", async () => {
    const trendsPath = path.join(historyDirectory, "TRENDS.md");
    await prependTrendsRow(trendsPath, "| row 1 |");
    assert.equal(
      await readFile(trendsPath, "utf8"),
      `${[...trendsHeader, "| row 1 |"].join("\n")}\n`,
    );
  });

  it("puts the newest row first, directly under the header", async () => {
    const trendsPath = path.join(historyDirectory, "TRENDS.md");
    await prependTrendsRow(trendsPath, "| row 1 |");
    await prependTrendsRow(trendsPath, "| row 2 |");
    const lines = (await readFile(trendsPath, "utf8")).trimEnd().split("\n");
    assert.deepEqual(lines.slice(-2), ["| row 2 |", "| row 1 |"]);
  });

  it("refuses a TRENDS.md whose table header was removed", async () => {
    const trendsPath = path.join(historyDirectory, "nested", "TRENDS.md");
    await mkdir(path.dirname(trendsPath));
    await writeFile(trendsPath, "# Performance trends\n");
    await assert.rejects(prependTrendsRow(trendsPath, "| row |"), /has no table header/);
  });
});
