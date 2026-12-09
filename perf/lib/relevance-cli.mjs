// perf/relevance/evaluate.mjs (ST-034, DEC-022): `measure` runs the NFR-05 corpus against the API;
// `record` judges the measured run against the history and records it in perf/relevance/history.
// perf/relevance/run.sh counts the API's probe fallbacks between the two.
import { existsSync } from "node:fs";
import { mkdir, readdir, readFile, writeFile } from "node:fs/promises";
import path from "node:path";
import { parseArgs } from "node:util";
import { verdictText } from "./gate.mjs";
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

export const relevanceUsage = `Usage: node perf/relevance/evaluate.mjs measure --base-url <API url>
    [--output <file>] [--relevance-dir perf/relevance]
  node perf/relevance/evaluate.mjs record --results <file> --git-sha <sha>
    --probe-fallbacks <count> [--require-reference] [--note <text>] [--date <ISO>]
    [--relevance-dir perf/relevance]
  measure without --output is a warm-up: it sends every query and keeps nothing.`;

export const relevanceTrendsHeader = [
  "# Relevance trends",
  "",
  "One row per corpus run, newest first. Written by `perf/relevance/evaluate.mjs`; see " +
    "`perf/relevance/README.md`.",
  "",
  "| Date | Git sha | Corpus | Queries (judged by a person) | Pass rate (reference) | nDCG@10 " +
    "| Verdict | Note |",
  "|---|---|---|---|---|---|---|---|",
];

/** A search answers in well under a second; a hung API must not hold the run lock for long. */
export const requestTimeoutMs = 10_000;

const requiredOptionsByCommand = {
  measure: ["base-url"],
  record: ["results", "git-sha", "probe-fallbacks"],
};

/** The command and its options; throws the usage on anything missing or malformed. */
export function parseRelevanceArguments(argv) {
  const { values, positionals } = parseArgs({
    args: argv,
    allowPositionals: true,
    options: {
      "base-url": { type: "string" },
      output: { type: "string" },
      results: { type: "string" },
      "git-sha": { type: "string" },
      "probe-fallbacks": { type: "string" },
      "require-reference": { type: "boolean", default: false },
      note: { type: "string", default: "" },
      date: { type: "string" },
      "relevance-dir": { type: "string", default: path.join("perf", "relevance") },
    },
  });
  const [command] = positionals;
  const requiredOptions = requiredOptionsByCommand[command];
  if (positionals.length !== 1 || requiredOptions === undefined)
    throw new Error(`Name one command, measure or record\n${relevanceUsage}`);
  const missingOptions = requiredOptions.filter((option) => values[option] === undefined);
  if (missingOptions.length > 0)
    throw new Error(`Missing --${missingOptions.join(", --")}\n${relevanceUsage}`);
  if (command === "record" && !/^\d+$/.test(values["probe-fallbacks"]))
    throw new Error(`--probe-fallbacks must be a whole number\n${relevanceUsage}`);
  return { command, options: values };
}

/** GETs a URL and returns its JSON body; any status but 200, or no answer in time, stops a run. */
export async function fetchJson(url, timeoutMs = requestTimeoutMs) {
  const response = await fetch(url, { signal: AbortSignal.timeout(timeoutMs) });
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

async function readCorpus(relevanceDirectory) {
  const readText = (fileName) => readFile(path.join(relevanceDirectory, fileName), "utf8");
  const documents = parseDocuments(await readText("documents.json"));
  const queries = parseCorpus(await readText("corpus.jsonl"), documents);
  return { documents, queries, corpusVersion: corpusVersionOf(documents, queries), readText };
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
  const referenceText =
    record.reference === null ? "none" : `${record.reference.passRatePercent} %`;
  return (
    `| ${record.date.slice(0, 10)} | ${record.gitSha} | ${record.corpusVersion} ` +
    `| ${record.queryCount} (${record.judgedByPersonCount}) ` +
    `| ${record.passRatePercent} % (${referenceText}) | ${record.ndcgAt10} ` +
    `| ${verdictText(record)} | ${note} |`
  );
}

/** Sends every query; writes what each returned to --output, or keeps nothing (a warm-up). */
async function measureRelevance(options, getJson, log) {
  const { documents, queries, corpusVersion } = await readCorpus(options["relevance-dir"]);
  const judgedQueries = await judgeCorpus(options["base-url"], queries, documents, getJson);
  if (options.output === undefined) {
    log(`relevance: warm-up sent ${queries.length} queries; nothing kept`);
    return 0;
  }
  await mkdir(path.dirname(options.output), { recursive: true });
  await writeFile(options.output, `${JSON.stringify({ corpusVersion, judgedQueries })}\n`);
  log(`relevance: measured ${queries.length} queries into ${options.output}`);
  return 0;
}

/** The measured run in resultsPath, which must be of the corpus as it is now. */
async function readMeasuredRun(resultsPath, corpusVersion) {
  const measured = JSON.parse(await readFile(resultsPath, "utf8"));
  if (measured.corpusVersion !== corpusVersion)
    throw new Error(
      `${resultsPath} measured corpus version ${measured.corpusVersion}, not ` +
        `${corpusVersion}: the seed or the corpus changed since; measure again`,
    );
  return measured;
}

/** Writes the record and its TRENDS.md row; returns the record's path. */
async function writeRelevanceRecord(record, historyDirectory, note) {
  await mkdir(historyDirectory, { recursive: true });
  const recordPath = path.join(historyDirectory, recordFileName(record));
  await writeFile(recordPath, `${JSON.stringify(record, null, 2)}\n`);
  await prependTrendsRow(
    path.join(historyDirectory, "TRENDS.md"),
    relevanceTrendsRow(record, note),
    relevanceTrendsHeader,
  );
  return recordPath;
}

/**
 * Judges a measured run against the history and records it, unless a search fell back after a slow
 * probe (07 SR-7): searched at 10 km, a sparse query can't find what it should, so the pass rate
 * would measure the machine, not the ranking.
 */
async function recordRelevance(options, log) {
  const relevanceDirectory = options["relevance-dir"];
  const { documents, queries, corpusVersion, readText } = await readCorpus(relevanceDirectory);
  const measured = await readMeasuredRun(options.results, corpusVersion);
  const probeFallbackCount = Number(options["probe-fallbacks"]);
  if (probeFallbackCount > 0) {
    log(
      `relevance: ${probeFallbackCount} searches fell back after a slow probe (07 SR-7), so the ` +
        "run isn't comparable; nothing recorded. Run it again on a quieter machine.",
    );
    return 1;
  }

  const gate = JSON.parse(await readText("gate.json"));
  const run = {
    date: options.date ?? new Date().toISOString(),
    gitSha: options["git-sha"],
    corpusVersion,
    documentCount: documents.length,
    ...summariseRelevance(queries, measured.judgedQueries),
  };
  const historyDirectory = path.join(relevanceDirectory, "history");
  const judgement = judgeRelevance(run, await readRelevanceHistory(historyDirectory), gate, {
    isReferenceRequired: options["require-reference"],
  });
  const record = { ...run, ...judgement };
  const recordPath = await writeRelevanceRecord(record, historyDirectory, options.note);

  log(
    `relevance: ${record.passRatePercent} % pass, nDCG@10 ${record.ndcgAt10} → ${record.verdict}`,
  );
  for (const reason of record.reasons) log(`  - ${reason}`);
  log(`  recorded ${recordPath}`);
  return record.verdict === RelevanceVerdict.fail ? 1 : 0;
}

/** Returns the process exit code: 1 when the run fails the gate or can't be recorded, else 0. */
export async function runRelevance(argv, getJson = fetchJson, log = console.log) {
  const { command, options } = parseRelevanceArguments(argv);
  return command === "measure"
    ? measureRelevance(options, getJson, log)
    : recordRelevance(options, log);
}
