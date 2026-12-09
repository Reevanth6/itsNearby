// NFR-05 relevance corpus (ST-034, DEC-022): seed and corpus checks, per-query judging, the
// per-segment summary and the drop gate.
import assert from "node:assert/strict";
import { describe, it } from "node:test";
import {
  corpusVersionOf,
  judgeQuery,
  judgeRelevance,
  parseCorpus,
  parseDocuments,
  relevanceDocumentIdOf,
  RelevanceVerdict,
  resultKeysOf,
  summariseRelevance,
} from "../lib/relevance.mjs";

const plumber = {
  key: "plumber-jayanagar",
  kind: "BRANCH",
  title: "Ravi Plumbing Works",
  categories: ["plumbing"],
  locationType: "SERVICE_AREA_ONLY",
  lat: 12.925,
  lon: 77.583,
};
const fanShop = {
  ...plumber,
  key: "fan-shop",
  title: "Lakshmi Electricals",
  locationType: "STOREFRONT",
};
const fan = {
  ...fanShop,
  key: "fan-ceiling",
  kind: "OFFER",
  title: "Ceiling fan 1200 mm",
  branchKey: "fan-shop",
};
const documents = [plumber, fanShop, fan];

function documentsText(overrides = {}, position = 0) {
  const changed = documents.map((document, index) =>
    index === position ? { ...document, ...overrides } : document,
  );
  return JSON.stringify(changed);
}

const plumberQuery = {
  id: "en-001",
  query: "plumber",
  lang: "en",
  cluster: "HOME_SERVICES",
  tags: ["service-area"],
  origin: { lat: 12.93, lon: 77.58 },
  status: "DRAFT",
  judgments: [
    { docKey: "plumber-jayanagar", grade: 3 },
    { docKey: "fan-shop", grade: 0 },
  ],
};

function corpusLine(overrides = {}) {
  return JSON.stringify({ ...plumberQuery, ...overrides });
}

describe("relevanceDocumentIdOf", () => {
  it("numbers the seed's documents from 1 in the 9100 range, apart from the perf documents", () => {
    assert.equal(relevanceDocumentIdOf(0), "00000000-0000-7000-9100-000000000001");
    assert.equal(relevanceDocumentIdOf(255), "00000000-0000-7000-9100-000000000100");
  });
});

describe("parseDocuments", () => {
  it("returns the documents when every one is complete and offers name a branch", () => {
    assert.deepEqual(parseDocuments(documentsText()), documents);
  });

  it("refuses a file that isn't an array", () => {
    assert.throws(() => parseDocuments("{}"), /must hold an array/);
  });

  const refusals = [
    ["a key that isn't lowercase words joined by hyphens", { key: "Plumber Jayanagar" }, /key of/],
    ["no key", { key: undefined }, /key of/],
    ["a key used twice", { key: "fan-shop" }, /key "fan-shop" repeats/],
    ["an unknown kind", { kind: "SHOP" }, /kind must be one of BRANCH, OFFER/],
    ["an empty title", { title: " " }, /title must be a non-empty string/],
    ["an unknown location type", { locationType: "MOBILE" }, /locationType must be one of/],
    ["no coordinates", { lat: undefined }, /needs numeric lat and lon/],
    ["no category", { categories: [] }, /at least one category slug/],
  ];
  for (const [description, overrides, message] of refusals) {
    it(`refuses ${description}`, () => {
      const position = overrides.key === "fan-shop" ? 0 : 1;
      assert.throws(() => parseDocuments(documentsText(overrides, position)), message);
    });
  }

  it("refuses an offer whose branchKey names no BRANCH document", () => {
    assert.throws(
      () => parseDocuments(documentsText({ branchKey: "fan-ceiling" }, 2)),
      /Offer "fan-ceiling" needs a branchKey/,
    );
  });
});

describe("parseCorpus", () => {
  it("reads one query per line, skipping blank lines and CRLF, with empty tags and filters", () => {
    const { tags, ...untagged } = plumberQuery;
    const corpus = `${corpusLine()}\r\n\r\n${JSON.stringify({ ...untagged, id: "en-002" })}\n`;
    const queries = parseCorpus(corpus, documents);
    assert.deepEqual(queries[0], { ...plumberQuery, filters: {} });
    assert.deepEqual(queries[1], { ...untagged, id: "en-002", tags: [], filters: {} });
    assert.ok(tags.length > 0);
  });

  const refusals = [
    ["no id", { id: undefined }, /line 2 id must be a non-empty string/],
    ["an empty query", { query: "" }, /query must be a non-empty string/],
    ["an unknown language", { lang: "hi" }, /lang must be one of en, kn, kn-Latn, mixed/],
    ["no cluster", { cluster: undefined }, /cluster must be a non-empty string/],
    ["an unknown tag", { tags: ["slow"] }, /tag must be one of/],
    ["no origin", { origin: undefined }, /origin needs numeric lat and lon/],
    ["an unknown status", { status: "DONE" }, /status must be one of DRAFT, JUDGED/],
    ["no judgments", { judgments: [] }, /needs judgments/],
    ["a judgment of an unknown document", { judgments: [{ docKey: "x", grade: 3 }] }, /"x"/],
    [
      "a document judged twice",
      {
        judgments: [
          { docKey: "fan-shop", grade: 3 },
          { docKey: "fan-shop", grade: 2 },
        ],
      },
      /judges "fan-shop" twice/,
    ],
    ["a grade over 3", { judgments: [{ docKey: "fan-shop", grade: 4 }] }, /grades are 0 to 3/],
    ["a grade that isn't whole", { judgments: [{ docKey: "fan-shop", grade: 2.5 }] }, /0 to 3/],
    ["nothing judged 2 or 3", { judgments: [{ docKey: "fan-shop", grade: 1 }] }, /of 2 or 3/],
  ];
  for (const [description, overrides, message] of refusals) {
    it(`refuses a query with ${description}`, () => {
      const corpus = `${corpusLine({ id: "en-000" })}\n${corpusLine(overrides)}`;
      assert.throws(() => parseCorpus(corpus, documents), message);
    });
  }

  it("refuses a corpus with no queries", () => {
    assert.throws(() => parseCorpus("", documents), /corpus\.jsonl holds no queries/);
    assert.throws(() => parseCorpus("\n\r\n", documents), /holds no queries/);
  });

  it("refuses an id used twice", () => {
    assert.throws(
      () => parseCorpus(`${corpusLine()}\n${corpusLine()}`, documents),
      /line 2: id "en-001" repeats/,
    );
  });
});

describe("corpusVersionOf", () => {
  it("gives a short hash that changes with any judgment", () => {
    const queries = parseCorpus(corpusLine(), documents);
    const version = corpusVersionOf(documents, queries);
    assert.match(version, /^[0-9a-f]{12}$/);
    assert.equal(
      corpusVersionOf(documents, parseCorpus(`${corpusLine()}\r\n`, documents)),
      version,
    );
    const regraded = parseCorpus(
      corpusLine({ judgments: [{ docKey: "plumber-jayanagar", grade: 2 }] }),
      documents,
    );
    assert.notEqual(corpusVersionOf(documents, regraded), version);
  });
});

describe("resultKeysOf", () => {
  const documentKeyById = new Map([
    ["offer-id", "fan-ceiling"],
    ["branch-id", "plumber-jayanagar"],
  ]);

  it("keys an offer card by its offer and a provider card by its branch; others are null", () => {
    const cards = [
      { resultKind: "EXACT_OFFER", offerId: "offer-id", branchId: "shop-id" },
      { resultKind: "PROVIDER", branchId: "branch-id" },
      { resultKind: "POTENTIAL_SELLER", branchId: "elsewhere" },
    ];
    assert.deepEqual(resultKeysOf(cards, documentKeyById), [
      "fan-ceiling",
      "plumber-jayanagar",
      null,
    ]);
  });

  it("reads only the first 10 results", () => {
    const cards = Array.from({ length: 12 }, () => ({ resultKind: "PROVIDER", branchId: "x" }));
    assert.equal(resultKeysOf(cards, documentKeyById).length, 10);
  });
});

describe("judgeQuery (NFR-05)", () => {
  const query = {
    id: "q",
    judgments: [
      { docKey: "best", grade: 3 },
      { docKey: "good", grade: 2 },
      { docKey: "near", grade: 1 },
      { docKey: "wrong", grade: 0 },
    ],
  };

  it("passes with a result graded 2 or 3 in the top 3 and a top 1 not graded 0", () => {
    const judged = judgeQuery(query, ["near", "good", "unjudged"]);
    assert.equal(judged.isPassing, true);
    assert.deepEqual(judged.resultKeys, ["near", "good", "unjudged"]);
  });

  it("fails when the top 1 is graded 0, even with a perfect result second", () => {
    assert.equal(judgeQuery(query, ["wrong", "best"]).isPassing, false);
  });

  it("fails an unjudged top 1 (graded 0) and a relevant result only at rank 4", () => {
    assert.equal(judgeQuery(query, ["unjudged", "best"]).isPassing, false);
    assert.equal(judgeQuery(query, ["near", "near", "near", "best"]).isPassing, false);
  });

  it("fails an empty page, with an nDCG of 0", () => {
    assert.deepEqual(judgeQuery(query, []), {
      id: "q",
      isPassing: false,
      ndcgAt10: 0,
      resultKeys: [],
    });
  });

  it("gives an nDCG@10 of 1 to the ideal order and less to any other", () => {
    assert.equal(judgeQuery(query, ["best", "good", "near", "wrong"]).ndcgAt10, 1);
    const swapped = judgeQuery(query, ["good", "best", "near"]).ndcgAt10;
    const ideal = 7 + 3 / Math.log2(3) + 1 / 2;
    assert.ok(Math.abs(swapped - (3 + 7 / Math.log2(3) + 1 / 2) / ideal) < 1e-12);
  });
});

describe("summariseRelevance", () => {
  const queries = [
    { id: "a", lang: "en", cluster: "HOME_SERVICES", tags: ["typo"], status: "JUDGED" },
    { id: "b", lang: "kn", cluster: "HOME_SERVICES", tags: [], status: "DRAFT" },
    {
      id: "c",
      lang: "en",
      cluster: "EVERYDAY_RETAIL",
      tags: ["typo", "location"],
      status: "DRAFT",
    },
  ];
  const judged = [
    { id: "a", isPassing: true, ndcgAt10: 1, resultKeys: ["x"] },
    { id: "b", isPassing: false, ndcgAt10: 0.5, resultKeys: ["y", "z", null, "w"] },
    { id: "c", isPassing: true, ndcgAt10: 0.8, resultKeys: ["v"] },
  ];

  it("scores the run overall and per language, cluster and tag, in name order", () => {
    const summary = summariseRelevance(queries, judged);
    assert.deepEqual(
      { ...summary, byLanguage: undefined, byCluster: undefined, byTag: undefined },
      {
        queryCount: 3,
        passRatePercent: 66.7,
        ndcgAt10: 0.767,
        judgedByPersonCount: 1,
        byLanguage: undefined,
        byCluster: undefined,
        byTag: undefined,
        failingQueries: [{ id: "b", top3: ["y", "z", null] }],
      },
    );
    assert.deepEqual(summary.byLanguage, {
      en: { queryCount: 2, passRatePercent: 100, ndcgAt10: 0.9 },
      kn: { queryCount: 1, passRatePercent: 0, ndcgAt10: 0.5 },
    });
    assert.deepEqual(Object.keys(summary.byCluster), ["EVERYDAY_RETAIL", "HOME_SERVICES"]);
    assert.deepEqual(summary.byCluster.HOME_SERVICES.passRatePercent, 50);
    assert.deepEqual(summary.byTag, {
      location: { queryCount: 1, passRatePercent: 100, ndcgAt10: 0.8 },
      typo: { queryCount: 2, passRatePercent: 100, ndcgAt10: 0.9 },
    });
  });
});

describe("judgeRelevance (DEC-022 gate)", () => {
  const gate = { targetPercent: 90, dropFailPoints: 2 };
  const run = { corpusVersion: "v1", passRatePercent: 92 };
  const earlier = (overrides) => ({
    date: "2026-12-10T02:00:00.000Z",
    gitSha: "abc1234",
    corpusVersion: "v1",
    passRatePercent: 93,
    verdict: RelevanceVerdict.ok,
    ...overrides,
  });

  it("has nothing to compare the first run of a corpus version with", () => {
    assert.deepEqual(judgeRelevance(run, [earlier({ corpusVersion: "v0" })], gate), {
      verdict: RelevanceVerdict.ok,
      reasons: ["first run of corpus version v1: nothing to compare with"],
      reference: null,
    });
  });

  it("passes a drop of 2 points and fails a drop of more", () => {
    const history = [earlier({ passRatePercent: 94 })];
    assert.equal(judgeRelevance(run, history, gate).verdict, RelevanceVerdict.ok);
    const dropped = judgeRelevance({ ...run, passRatePercent: 91.9 }, history, gate);
    assert.equal(dropped.verdict, RelevanceVerdict.fail);
    assert.deepEqual(dropped.reasons, [
      "pass rate 91.9 % dropped more than 2 points from 94 % (abc1234)",
    ]);
    assert.deepEqual(dropped.reference, {
      gitSha: "abc1234",
      date: "2026-12-10T02:00:00.000Z",
      passRatePercent: 94,
    });
  });

  it("warns under the NFR-05 target while the drafts stand", () => {
    const below = judgeRelevance(
      { ...run, passRatePercent: 85 },
      [earlier({ passRatePercent: 86 })],
      gate,
    );
    assert.equal(below.verdict, RelevanceVerdict.warn);
    assert.deepEqual(below.reasons, ["pass rate 85 % is under the NFR-05 90 %"]);
  });

  it("compares with the best clean, unfailed run of the same version, the latest of equals", () => {
    const history = [
      earlier({ date: "2026-12-11T02:00:00.000Z", gitSha: "newest1", passRatePercent: 99 }),
      earlier({ date: "2026-12-10T02:00:00.000Z", gitSha: "equal01", passRatePercent: 99 }),
      earlier({ date: "2026-12-12T02:00:00.000Z", gitSha: "dirty12-dirty", passRatePercent: 99.5 }),
      earlier({
        date: "2026-12-13T02:00:00.000Z",
        gitSha: "failed1",
        passRatePercent: 100,
        verdict: RelevanceVerdict.fail,
      }),
      earlier({ date: "2026-12-14T02:00:00.000Z", gitSha: "latest1", passRatePercent: 92 }),
    ];
    assert.equal(judgeRelevance(run, history, gate).reference.gitSha, "newest1");
  });

  it("fails drops of 2 points or less once they add up past 2", () => {
    const history = [
      earlier({ date: "2026-12-10T02:00:00.000Z", gitSha: "best001", passRatePercent: 94 }),
      earlier({ date: "2026-12-11T02:00:00.000Z", gitSha: "later01", passRatePercent: 92.5 }),
    ];
    const judgement = judgeRelevance({ ...run, passRatePercent: 91.5 }, history, gate);
    assert.equal(judgement.verdict, RelevanceVerdict.fail);
    assert.equal(judgement.reference.gitSha, "best001");
  });

  it("fails a run with no reference when one is required (the nightly job)", () => {
    const required = { isReferenceRequired: true };
    assert.deepEqual(judgeRelevance(run, [], gate, required), {
      verdict: RelevanceVerdict.fail,
      reasons: [
        "no reference run of corpus version v1: commit a clean run's record " +
          "(perf/relevance/README.md)",
      ],
      reference: null,
    });
    assert.equal(judgeRelevance(run, [earlier()], gate, required).verdict, RelevanceVerdict.ok);
  });
});
