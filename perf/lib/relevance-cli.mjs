// perf/relevance/evaluate.mjs: run the NFR-05 corpus against the API, record the run in
// perf/relevance/history and judge it (ST-034, DEC-022).
import { existsSync } from "node:fs";
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { parseArgs } from "node:util";
import { prependTrendsRow } from "./history.mjs";
import {
  corpusVersionOf,
  judgeQuery,
  judgeRelevance,
  parseCorpus,
  parseDocuments,
  relevanceDocumentIdOf,
  RelevanceVerdict,
  resultDepth,
  resultKeysOf,
  summariseRelevance,
} from "./relevance.mjs";
import { recordFileName } from "./run-record.mjs";

export const relevanceUsage = `Usage: node perf/relevance/evaluate.mjs --base-url <API url>
  --git-sha <sha> [--note <text>] [--date <ISO>] [--relevance-dir perf/relevance]`;

export const relevanceTrendsHeader = [
  "# Relevance trends",
  "",
  "One row per corpus run, newest first. Written by `perf/relevance/evaluate.mjs`; see " +
    "`perf/relevance/README.md`.",
  "",
  "| Date | Git sha | Corpus | Queries (judged by a person) | Pass rate (previous) | nDCG@10 " +
    "| Verdict | Note |",
  "|---|---|---|---|---|---|---|---|",
];

export function parseRelevanceArguments(argv) {
  const { values } = parseArgs({
    args: argv,
    options: {
      "base-url": { type: "string" },
      "git-sha": { type: "string" },
      note: { type: "string", default: "" },
      date: { type: "string" },
      "relevance-dir": { type: "string", default: path.join("perf", "relevance") },
    },
  });
  const missingOptions = ["base-url", "git-sha"].filter((option) => values[option] === undefined);
  if (missingOptions.length > 0)
    throw new Error(`Missing --${missingOptions.join(", --")}\n${relevanceUsage}`);
  return values;
}

/** GETs a URL and returns its JSON body; any status but 200 stops the run. */
export async function fetchJson(url) {
  const response = await fetch(url);
  if (response.status !== 200)
    throw new Error(`GET ${url} answered ${response.status}: ${await response.text()}`);
  return response.json();
}

/** The search request of a corpus query: its first page from its origin, with its filters. */
export function searchUrlOf(baseUrl, query) {
  const parameters = new URLSearchParams({
    q: query.query,
    lat: String(query.origin.lat),
    lon: String(query.origin.lon),
    limit: String(resultDepth),
  });
  for (const [name, value] of Object.entries(query.filters)) parameters.set(name, String(value));
  return `${baseUrl}/v1/search?${parameters}`;
}

/** Each document's key by the id its cards carry: the document's own id (seed.sql). */
function documentKeyByIdOf(documents) {
  return new Map(
    documents.map((document, position) => [relevanceDocumentIdOf(position), document.key]),
  );
}

/** One request at a time, in corpus order, so the run is the same on every machine. */
async function judgeCorpus(baseUrl, queries, documents, getJson) {
  const documentKeyById = documentKeyByIdOf(documents);
  const judgedQueries = [];
  for (const query of queries) {
    const response = await getJson(searchUrlOf(baseUrl, query));
    judgedQueries.push(judgeQuery(query, resultKeysOf(response.results, documentKeyById)));
  }
  return judgedQueries;
}

async function readRelevanceHistory(historyDirectory) {
  if (!existsSync(historyDirectory)) return [];
  const fileNames = (await readdir(historyDirectory)).filter((name) => name.endsWith(".json"));
  const contents = await Promise.all(
    fileNames.map((fileName) => readFile(path.join(historyDirectory, fileName), "utf8")),
  );
  return contents.map((content) => JSON.parse(content));
}

export function relevanceTrendsRow(record, note) {
  const previousText = record.previous === null ? "first" : `${record.previous.passRatePercent} %`;
  return (
    `| ${record.date.slice(0, 10)} | ${record.gitSha} | ${record.corpusVersion} ` +
    `| ${record.queryCount} (${record.judgedByPersonCount}) ` +
    `| ${record.passRatePercent} % (${previousText}) | ${record.ndcgAt10} ` +
    `| ${record.verdict} | ${note} |`
  );
}

/** Returns the process exit code: 1 when the run fails the gate, otherwise 0. */
export async function runRelevance(argv, getJson = fetchJson, log = console.log) {
  const options = parseRelevanceArguments(argv);
  const relevanceDirectory = options["relevance-dir"];
  const readText = (fileName) => readFile(path.join(relevanceDirectory, fileName), "utf8");
  const documents = parseDocuments(await readText("documents.json"));
  const queries = parseCorpus(await readText("corpus.jsonl"), documents);
  const gate = JSON.parse(await readText("gate.json"));
  const judgedQueries = await judgeCorpus(options["base-url"], queries, documents, getJson);

  const run = {
    date: options.date ?? new Date().toISOString(),
    gitSha: options["git-sha"],
    corpusVersion: corpusVersionOf(documents, queries),
    documentCount: documents.length,
    ...summariseRelevance(queries, judgedQueries),
  };
  const historyDirectory = path.join(relevanceDirectory, "history");
  const judgement = judgeRelevance(run, await readRelevanceHistory(historyDirectory), gate);
  const record = { ...run, ...judgement };
  await mkdir(historyDirectory, { recursive: true });
  const recordPath = path.join(historyDirectory, recordFileName(record));
  await writeFile(recordPath, `${JSON.stringify(record, null, 2)}\n`);
  await prependTrendsRow(
    path.join(historyDirectory, "TRENDS.md"),
    relevanceTrendsRow(record, options.note),
    relevanceTrendsHeader,
  );

  log(
    `relevance: ${record.passRatePercent} % pass, nDCG@10 ${record.ndcgAt10} → ${record.verdict}`,
  );
  for (const reason of record.reasons) log(`  - ${reason}`);
  log(`  recorded ${recordPath}`);
  return record.verdict === RelevanceVerdict.fail ? 1 : 0;
}
