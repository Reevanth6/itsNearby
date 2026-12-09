// 07 SR-3: the plans a perf run's statements ran with, kept with its record. perf/run.sh switches
// auto_explain on (JSON format, ANALYZE and BUFFERS without per-node timing, no parameters) for one
// pass of each scenario's requests after the measured run, and keeps that part of the Postgres log;
// this summarises it per statement and plan shape. Node only (record.mjs), never imported by k6.
import { createHash } from "node:crypto";

/** auto_explain's first line of an entry; the plan follows as tab-indented JSON lines. */
const planEntryStart = /LOG: {2}duration: ([\d.]+) ms {2}plan:$/;

/** Enough of a statement to recognise it in a record; the id tells statements apart. */
const sqlPreviewLength = 120;

const statementIdLength = 12;

/**
 * Stands in for the text of a plan logged without one. Postgres evaluates our immutable SQL functions
 * (search.reach_box, search.ring_cells) on constants while it plans a statement, outside any running
 * one, so auto_explain logs their bodies as statements of their own; and a body written as RETURN ...
 * is stored parsed, with no text to log.
 */
const functionBodySql = "(no SQL text: an SQL function's body, run while planning)";

/** Whether a parsed entry holds what summarisePlans reads: the statement's text and plan tree. */
function isReadablePlan(plan) {
  const tree = plan?.Plan;
  const isTree = typeof tree === "object" && tree !== null && !Array.isArray(tree);
  return typeof plan?.["Query Text"] === "string" && isTree;
}

function parsedOrNull(json) {
  try {
    return JSON.parse(json);
  } catch {
    return null;
  }
}

/**
 * The auto_explain entries in a Postgres log. An entry another process's log message split (large
 * messages are written in more than one piece) can't be read as JSON, and one without its text or
 * plan tree can't be summarised: both are counted, not returned.
 * @returns {{ entries: { durationMs: number, plan: object }[], unreadableCount: number }}
 */
export function parsePlanLog(logText) {
  const entries = [];
  let unreadableCount = 0;
  let current = null;
  const finishEntry = () => {
    if (current === null) return;
    const plan = parsedOrNull(current.lines.join("\n"));
    if (isReadablePlan(plan)) entries.push({ durationMs: current.durationMs, plan });
    else unreadableCount += 1;
    current = null;
  };
  for (const line of logText.split(/\r?\n/)) {
    if (current !== null && line.startsWith("\t")) {
      current.lines.push(line.slice(1));
      continue;
    }
    finishEntry();
    const start = planEntryStart.exec(line);
    if (start !== null) current = { durationMs: Number(start[1]), lines: [] };
  }
  finishEntry();
  return { entries, unreadableCount };
}

/**
 * The statement's text with every run of whitespace made one space: the C# raw strings keep their
 * file's line endings, so a CRLF checkout and an LF one send the same statement differently.
 */
export function normalisedSql(queryText) {
  return queryText.replace(/\s+/g, " ").trim();
}

/** A short, stable id for a statement, from its normalised text. */
export function statementIdOf(queryText) {
  return createHash("sha256")
    .update(normalisedSql(queryText))
    .digest("hex")
    .slice(0, statementIdLength);
}

/** Whether the node or one under it reads a table, an index or a CTE. */
function readsData(node) {
  return (
    node["Relation Name"] !== undefined ||
    node["Index Name"] !== undefined ||
    node["CTE Name"] !== undefined ||
    (node.Plans ?? []).some(readsData)
  );
}

/**
 * A plan tree on one line: each node's type, relation, index and CTE, its children in parentheses.
 * Subtrees that read no data are left out: the search statements compute their parameters in
 * dozens of subplans over unnest() calls, which would bury the access path. 07 SR-3's combined
 * index use shows as a scan of a two-column GIN index over text and location cells (DEC-024).
 */
export function planShape(node) {
  const parts = [node["Node Type"]];
  if (node["Relation Name"] !== undefined) parts.push(`on ${node["Relation Name"]}`);
  if (node["Index Name"] !== undefined) parts.push(`using ${node["Index Name"]}`);
  if (node["CTE Name"] !== undefined) parts.push(`CTE ${node["CTE Name"]}`);
  const label = parts.join(" ");
  const children = (node.Plans ?? []).filter(readsData);
  return children.length === 0 ? label : `${label}(${children.map(planShape).join(", ")})`;
}

function roundedMs(durationMs) {
  return Math.round(durationMs * 100) / 100;
}

/** Shared buffers the whole statement touched (the top node's counts include its children's). */
function sharedBlocksOf(plan) {
  return (plan["Shared Hit Blocks"] ?? 0) + (plan["Shared Read Blocks"] ?? 0);
}

function addCall(statistics, durationMs, sharedBlocks) {
  statistics.calls += 1;
  statistics.maxMs = Math.max(statistics.maxMs, roundedMs(durationMs));
  statistics.maxSharedBlocks = Math.max(statistics.maxSharedBlocks, sharedBlocks);
}

function newStatistics() {
  return { calls: 0, maxMs: 0, maxSharedBlocks: 0 };
}

/**
 * Per statement (slowest first): its id, the start of its text, how often it ran, its slowest run
 * and most buffers, and each plan shape it ran with (most used first).
 */
export function summarisePlans({ entries, unreadableCount }) {
  const statements = new Map();
  for (const { durationMs, plan } of entries) {
    const sql = normalisedSql(plan["Query Text"]);
    const id = statementIdOf(sql);
    if (!statements.has(id))
      statements.set(id, {
        statementId: id,
        sql: sql === "" ? functionBodySql : sql.slice(0, sqlPreviewLength),
        ...newStatistics(),
        shapes: new Map(),
      });
    const statement = statements.get(id);
    const sharedBlocks = sharedBlocksOf(plan.Plan);
    addCall(statement, durationMs, sharedBlocks);
    const shape = planShape(plan.Plan);
    if (!statement.shapes.has(shape)) statement.shapes.set(shape, newStatistics());
    addCall(statement.shapes.get(shape), durationMs, sharedBlocks);
  }
  return {
    unreadablePlans: unreadableCount,
    statements: [...statements.values()]
      .sort((first, second) => second.maxMs - first.maxMs)
      .map(({ shapes, ...statement }) => ({
        ...statement,
        shapes: [...shapes.entries()]
          .map(([shape, statistics]) => ({ shape, ...statistics }))
          .sort((first, second) => second.calls - first.calls),
      })),
  };
}
