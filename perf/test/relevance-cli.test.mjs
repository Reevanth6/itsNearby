// perf/relevance/evaluate.mjs behaviour: measuring the corpus, recording the run, its TRENDS row
// and exit code (ST-034, DEC-022, NFR-05).
import assert from "node:assert/strict";
import { existsSync } from "node:fs";
import { mkdir, mkdtemp, readdir, readFile, rm, writeFile } from "node:fs/promises";
import { createServer } from "node:http";
import { tmpdir } from "node:os";
import path from "node:path";
import { afterEach, beforeEach, describe, it } from "node:test";
import {
  fetchJson,
  parseRelevanceArguments,
  relevanceTrendsHeader,
  relevanceTrendsRow,
  runRelevance,
  searchUrlOf,
} from "../lib/relevance-cli.mjs";
import { relevanceDocumentIdOf } from "../lib/relevance.mjs";

const documents = [
  {
    key: "plumber-jayanagar",
    kind: "BRANCH",
    title: "Ravi Plumbing Works",
    categories: ["plumbing"],
    locationType: "SERVICE_AREA_ONLY",
    lat: 12.925,
    lon: 77.583,
  },
  {
    key: "fan-shop",
    kind: "BRANCH",
    title: "Lakshmi Electricals",
    categories: ["fans"],
    locationType: "STOREFRONT",
    lat: 12.93,
    lon: 77.58,
  },
  {
    key: "fan-ceiling",
    kind: "OFFER",
    title: "Ceiling fan 1200 mm",
    categories: ["fans"],
    locationType: "STOREFRONT",
    lat: 12.93,
    lon: 77.58,
    branchKey: "fan-shop",
  },
];
const queries = [
  {
    id: "en-001",
    query: "plumber",
    lang: "en",
    cluster: "HOME_SERVICES",
    origin: { lat: 12.93, lon: 77.58 },
    status: "DRAFT",
    judgments: [{ docKey: "plumber-jayanagar", grade: 3 }],
  },
  {
    id: "en-002",
    query: "ceiling fan",
    lang: "en",
    cluster: "ELECTRICAL_HARDWARE",
    origin: { lat: 12.93, lon: 77.58 },
    filters: { inStockOnly: true },
    status: "JUDGED",
    judgments: [
      { docKey: "fan-ceiling", grade: 3 },
      { docKey: "fan-shop", grade: 2 },
    ],
  },
];

const plumberCard = { resultKind: "PROVIDER", branchId: relevanceDocumentIdOf(0) };
const fanShopCard = { resultKind: "PROVIDER", branchId: relevanceDocumentIdOf(1) };
const fanCard = {
  resultKind: "EXACT_OFFER",
  offerId: relevanceDocumentIdOf(2),
  branchId: relevanceDocumentIdOf(1),
};

let relevanceDirectory;
let historyDirectory;
let resultsPath;
beforeEach(async () => {
  relevanceDirectory = await mkdtemp(path.join(tmpdir(), "perf-relevance-"));
  historyDirectory = path.join(relevanceDirectory, "history");
  resultsPath = path.join(relevanceDirectory, "out", "results.json");
  await writeFile(path.join(relevanceDirectory, "documents.json"), JSON.stringify(documents));
  await writeFile(
    path.join(relevanceDirectory, "corpus.jsonl"),
    `${queries.map((query) => JSON.stringify(query)).join("\n")}\n`,
  );
  await writeFile(
    path.join(relevanceDirectory, "gate.json"),
    JSON.stringify({ targetPercent: 90, dropFailPoints: 2 }),
  );
});
afterEach(async () => {
  await rm(relevanceDirectory, { recursive: true, force: true });
});

/** A fake API answering each query (by `q`) with the given cards, and the URLs it was sent. */
function apiAnswering(cardsByQuery) {
  const requestedUrls = [];
  const getJson = async (url) => {
    requestedUrls.push(url);
    return { results: cardsByQuery[new URL(url).searchParams.get("q")] };
  };
  return { getJson, requestedUrls };
}

function measureArguments(extra = []) {
  return [
    "measure",
    "--base-url",
    "http://api.test",
    "--relevance-dir",
    relevanceDirectory,
    ...extra,
  ];
}

function recordArguments(gitSha, extra = [], probeFallbackCount = "0") {
  return [
    "record",
    "--results",
    resultsPath,
    "--git-sha",
    gitSha,
    "--probe-fallbacks",
    probeFallbackCount,
    "--relevance-dir",
    relevanceDirectory,
    ...extra,
  ];
}

/** What perf/relevance/run.sh does after its warm-up: measure into a file, then record it. */
async function measureAndRecord(api, gitSha, extra = [], log = () => {}) {
  const measureExitCode = await runRelevance(
    measureArguments(["--output", resultsPath]),
    api.getJson,
    log,
  );
  assert.equal(measureExitCode, 0);
  return runRelevance(recordArguments(gitSha, extra), api.getJson, log);
}

async function recordsInHistory() {
  const fileNames = (await readdir(historyDirectory)).filter((name) => name.endsWith(".json"));
  return Promise.all(
    fileNames.sort().map(async (name) => ({
      name,
      record: JSON.parse(await readFile(path.join(historyDirectory, name), "utf8")),
    })),
  );
}

describe("parseRelevanceArguments", () => {
  it("needs exactly one command, measure or record", () => {
    for (const argv of [[], ["publish"], ["measure", "record"]])
      assert.throws(() => parseRelevanceArguments(argv), /^Error: Name one command.*\nUsage/);
  });

  it("needs the API URL to measure", () => {
    assert.throws(() => parseRelevanceArguments(["measure"]), /Missing --base-url\nUsage/);
  });

  it("needs the results, the git sha and the probe fallback count to record", () => {
    assert.throws(
      () => parseRelevanceArguments(["record"]),
      /Missing --results, --git-sha, --probe-fallbacks\nUsage/,
    );
  });

  it("needs a whole number of probe fallbacks", () => {
    for (const count of ["some", "1.5", ""])
      assert.throws(
        () =>
          parseRelevanceArguments([
            "record",
            "--results",
            "results.json",
            "--git-sha",
            "abc1234",
            "--probe-fallbacks",
            count,
          ]),
        /--probe-fallbacks must be a whole number\nUsage/,
      );
  });

  it("defaults the relevance directory, the note and the reference to not required", () => {
    const { command, options } = parseRelevanceArguments([
      "record",
      "--results",
      "results.json",
      "--git-sha",
      "abc1234",
      "--probe-fallbacks",
      "0",
    ]);
    assert.equal(command, "record");
    assert.equal(options["relevance-dir"], path.join("perf", "relevance"));
    assert.equal(options.note, "");
    assert.equal(options["require-reference"], false);
  });
});

describe("searchUrlOf", () => {
  it("asks for the first 10 results from the query's origin, with its filters", () => {
    const url = searchUrlOf("http://api.test", {
      query: "ಕೊಳಾಯಿ ರಿಪೇರಿ",
      origin: { lat: 12.93, lon: 77.58 },
      filters: { inStockOnly: true, minPrice: 100 },
    });
    const parsed = new URL(url);
    assert.equal(parsed.pathname, "/v1/search");
    assert.deepEqual(Object.fromEntries(parsed.searchParams), {
      q: "ಕೊಳಾಯಿ ರಿಪೇರಿ",
      lat: "12.93",
      lon: "77.58",
      limit: "10",
      inStockOnly: "true",
      minPrice: "100",
    });
  });
});

describe("fetchJson", () => {
  let server;
  let baseUrl;
  beforeEach(async () => {
    server = createServer((request, response) => {
      if (request.url === "/hang") return;
      const isFound = request.url === "/found";
      response.writeHead(isFound ? 200 : 400, { "content-type": "application/json" });
      response.end(JSON.stringify(isFound ? { results: [] } : { code: "validation_failed" }));
    });
    await new Promise((resolve) => server.listen(0, "127.0.0.1", resolve));
    baseUrl = `http://127.0.0.1:${server.address().port}`;
  });
  afterEach(async () => {
    server.closeAllConnections();
    await new Promise((resolve) => server.close(resolve));
  });

  it("returns the JSON body of a 200", async () => {
    assert.deepEqual(await fetchJson(`${baseUrl}/found`), { results: [] });
  });

  it("stops on any other status, with the body", async () => {
    await assert.rejects(fetchJson(`${baseUrl}/refused`), /answered 400: .*validation_failed/);
  });

  it("stops when the API doesn't answer in time", async () => {
    await assert.rejects(fetchJson(`${baseUrl}/hang`, 50), { name: "TimeoutError" });
  });
});

describe("runRelevance", () => {
  it("measures every query in corpus order, then records the run and its TRENDS row", async () => {
    const api = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard, fanShopCard] });
    const logLines = [];
    const exitCode = await measureAndRecord(
      api,
      "abc1234",
      ["--date", "2026-12-10T02:00:00.000Z", "--note", "first"],
      (line) => logLines.push(line),
    );

    assert.equal(exitCode, 0);
    assert.deepEqual(
      api.requestedUrls.map((url) => new URL(url).searchParams.get("q")),
      ["plumber", "ceiling fan"],
    );
    assert.equal(new URL(api.requestedUrls[1]).searchParams.get("inStockOnly"), "true");
    const [{ name, record }] = await recordsInHistory();
    assert.equal(name, "2026-12-10T020000Z_abc1234.json");
    assert.equal(record.documentCount, 3);
    assert.equal(record.queryCount, 2);
    assert.equal(record.judgedByPersonCount, 1);
    assert.equal(record.passRatePercent, 100);
    assert.equal(record.ndcgAt10, 1);
    assert.equal(record.verdict, "ok");
    assert.equal(record.reference, null);
    assert.match(record.corpusVersion, /^[0-9a-f]{12}$/);
    const trends = (await readFile(path.join(historyDirectory, "TRENDS.md"), "utf8")).split("\n");
    assert.deepEqual(trends.slice(0, relevanceTrendsHeader.length), relevanceTrendsHeader);
    assert.equal(
      trends[relevanceTrendsHeader.length],
      `| 2026-12-10 | abc1234 | ${record.corpusVersion} | 2 (1) | 100 % (none) | 1 ` +
        `| ok: first run of corpus version ${record.corpusVersion}: nothing to compare with ` +
        "| first |",
    );
    assert.deepEqual(logLines.slice(0, 2), [
      `relevance: measured 2 queries into ${resultsPath}`,
      "relevance: 100 % pass, nDCG@10 1 → ok",
    ]);
    assert.match(logLines.at(-1), /recorded .*2026-12-10T020000Z_abc1234\.json$/);
  });

  it("sends every query in a warm-up and keeps nothing", async () => {
    const api = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard] });
    const logLines = [];
    const exitCode = await runRelevance(measureArguments(), api.getJson, (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 0);
    assert.equal(api.requestedUrls.length, 2);
    assert.deepEqual(logLines, ["relevance: warm-up sent 2 queries; nothing kept"]);
    assert.equal(existsSync(path.dirname(resultsPath)), false);
    assert.equal(existsSync(historyDirectory), false);
  });

  it("records nothing when a search fell back after a slow probe (07 SR-7)", async () => {
    const api = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard] });
    await runRelevance(measureArguments(["--output", resultsPath]), api.getJson, () => {});
    const logLines = [];
    const exitCode = await runRelevance(recordArguments("abc1234", [], "3"), api.getJson, (line) =>
      logLines.push(line),
    );

    assert.equal(exitCode, 1);
    assert.deepEqual(logLines, [
      "relevance: 3 searches fell back after a slow probe (07 SR-7), so the run isn't " +
        "comparable; nothing recorded. Run it again on a quieter machine.",
    ]);
    assert.equal(existsSync(historyDirectory), false);
  });

  it("refuses results measured on another corpus version", async () => {
    await mkdir(path.dirname(resultsPath));
    await writeFile(resultsPath, JSON.stringify({ corpusVersion: "000000000000" }));
    await assert.rejects(
      runRelevance(recordArguments("abc1234"), apiAnswering({}).getJson, () => {}),
      /measured corpus version 000000000000, not [0-9a-f]{12}: .*measure again/,
    );
  });

  it("fails a run whose pass rate dropped over 2 points, naming the failing query", async () => {
    const good = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard] });
    await measureAndRecord(good, "abc1234", ["--date", "2026-12-10T02:00:00.000Z"]);
    const worse = apiAnswering({ plumber: [fanShopCard, plumberCard], "ceiling fan": [fanCard] });
    const logLines = [];
    const exitCode = await measureAndRecord(
      worse,
      "def5678",
      ["--date", "2026-12-11T02:00:00.000Z"],
      (line) => logLines.push(line),
    );

    assert.equal(exitCode, 1);
    const { record } = (await recordsInHistory()).at(-1);
    assert.equal(record.verdict, "fail");
    assert.equal(record.passRatePercent, 50);
    assert.deepEqual(record.failingQueries, [
      { id: "en-001", top3: ["fan-shop", "plumber-jayanagar"] },
    ]);
    assert.deepEqual(record.reference, {
      gitSha: "abc1234",
      date: "2026-12-10T02:00:00.000Z",
      passRatePercent: 100,
    });
    assert.ok(
      logLines.includes("  - pass rate 50 % dropped more than 2 points from 100 % (abc1234)"),
    );
  });

  it("fails without a reference run when one is required, and passes against one", async () => {
    const api = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard] });
    const required = ["--require-reference"];
    const logLines = [];
    const unreferenced = await measureAndRecord(
      api,
      "abc1234",
      [...required, "--date", "2026-12-10T02:00:00.000Z"],
      (line) => logLines.push(line),
    );
    assert.equal(unreferenced, 1);
    assert.ok(logLines.some((line) => /^ {2}- no reference run of corpus version/.test(line)));

    await measureAndRecord(api, "def5678", ["--date", "2026-12-11T02:00:00.000Z"]);
    const referenced = await measureAndRecord(api, "0a1b2c3", [
      ...required,
      "--date",
      "2026-12-12T02:00:00.000Z",
    ]);
    assert.equal(referenced, 0);
    assert.equal((await recordsInHistory()).at(-1).record.reference.gitSha, "def5678");
  });
});

describe("relevanceTrendsRow", () => {
  it("shows the reference pass rate when there is one, the verdict's reasons and the note", () => {
    const row = relevanceTrendsRow(
      {
        date: "2026-12-11T02:00:00.000Z",
        gitSha: "def5678",
        corpusVersion: "0123456789ab",
        queryCount: 200,
        judgedByPersonCount: 0,
        passRatePercent: 88.5,
        ndcgAt10: 0.812,
        verdict: "warn",
        reasons: ["pass rate 88.5 % is under the NFR-05 90 %"],
        reference: { passRatePercent: 89 },
      },
      "new aliases: tap|nalli",
    );
    assert.equal(
      row,
      "| 2026-12-11 | def5678 | 0123456789ab | 200 (0) | 88.5 % (89 %) | 0.812 " +
        "| warn: pass rate 88.5 % is under the NFR-05 90 % | new aliases: tap\\|nalli |",
    );
  });
});

describe("history on disk", () => {
  it("starts the history directory when missing and reads it back when present", async () => {
    const api = apiAnswering({ plumber: [plumberCard], "ceiling fan": [fanCard] });
    await mkdir(historyDirectory);
    await writeFile(path.join(historyDirectory, "notes.txt"), "not a record");
    assert.equal(await measureAndRecord(api, "abc1234"), 0);
    assert.equal((await recordsInHistory()).length, 1);
  });
});
