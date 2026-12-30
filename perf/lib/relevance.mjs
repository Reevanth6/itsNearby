// NFR-05 relevance corpus (ST-034, DEC-022): a fixed seed of search documents
// (perf/relevance/documents.json) and judged queries (perf/relevance/corpus.jsonl). This checks
// both files, judges each query's first page and summarises a run per language, cluster and tag.
// Node only, never imported by k6.
import { createHash } from "node:crypto";

/** en, kn (Kannada script), kn-Latn (Kannada in Latin letters) and mixed (both in one query). */
export const corpusLanguages = ["en", "kn", "kn-Latn", "mixed"];

/** What a query exercises, for the per-segment report (search-relevance skill, corpus coverage). */
export const corpusTags = [
  "typo",
  "location",
  "service-area",
  "sparse",
  "filler",
  "compound",
  "brand",
  "model",
  "category",
  "filter",
  "unknown-word",
  "shop-word",
];

/** DRAFT judgments are the build's own; JUDGED ones a person checked (launch item A6). */
export const judgmentStatuses = ["DRAFT", "JUDGED"];

/** 05 §7.3: 3 exact or perfect, 2 relevant, 1 marginal, 0 wrong; unjudged results count as 0. */
const relevantGrade = 2;
const highestGrade = 3;

/** NFR-05 judges the top 3; nDCG reads the first 10 results. */
const passDepth = 3;
export const resultDepth = 10;

const documentKeyPattern = /^[a-z0-9]+(-[a-z0-9]+)*$/;
const documentKinds = ["BRANCH", "OFFER"];
const locationTypes = ["STOREFRONT", "SERVICE_AREA_ONLY", "HYBRID"];

/**
 * The id of the document at a position in documents.json: 00000000-0000-7000-9100-<position + 1>,
 * apart from the perf harness's synthetic documents (9000, 9001).
 */
export function relevanceDocumentIdOf(position) {
  return `00000000-0000-7000-9100-${(position + 1).toString(16).padStart(12, "0")}`;
}

function requireText(value, description) {
  if (typeof value !== "string" || value.trim() === "")
    throw new Error(`${description} must be a non-empty string`);
}

function requireOneOf(value, allowedValues, description) {
  if (!allowedValues.includes(value))
    throw new Error(`${description} must be one of ${allowedValues.join(", ")}, not "${value}"`);
}

function requireCoordinates(point, description) {
  if (!Number.isFinite(point?.lat) || !Number.isFinite(point?.lon))
    throw new Error(`${description} needs numeric lat and lon`);
}

function checkDocument(document, keys, description) {
  if (!documentKeyPattern.test(document.key ?? ""))
    throw new Error(`${description} needs a key of lowercase words and digits joined by hyphens`);
  if (keys.has(document.key)) throw new Error(`${description}: key "${document.key}" repeats`);
  requireOneOf(document.kind, documentKinds, `${description} kind`);
  requireText(document.title, `${description} title`);
  requireOneOf(document.locationType, locationTypes, `${description} locationType`);
  requireCoordinates(document, description);
  if (!Array.isArray(document.categories) || document.categories.length === 0)
    throw new Error(`${description} needs at least one category slug`);
}

/** The seed documents, checked; an offer's branchKey must name a BRANCH document. */
export function parseDocuments(documentsText) {
  const documents = JSON.parse(documentsText);
  if (!Array.isArray(documents)) throw new Error("documents.json must hold an array");
  const keys = new Set();
  documents.forEach((document, position) => {
    checkDocument(document, keys, `Document ${position + 1}`);
    keys.add(document.key);
  });
  const branchKeys = new Set(
    documents.filter((document) => document.kind === "BRANCH").map((document) => document.key),
  );
  for (const offer of documents.filter((document) => document.kind === "OFFER")) {
    if (!branchKeys.has(offer.branchKey))
      throw new Error(`Offer "${offer.key}" needs a branchKey naming a BRANCH document`);
  }
  return documents;
}

function checkJudgments(judgments, documentKeys, description) {
  if (!Array.isArray(judgments) || judgments.length === 0)
    throw new Error(`${description} needs judgments`);
  const judgedKeys = new Set();
  for (const { docKey, grade } of judgments) {
    if (!documentKeys.has(docKey)) throw new Error(`${description} judges unknown "${docKey}"`);
    if (judgedKeys.has(docKey)) throw new Error(`${description} judges "${docKey}" twice`);
    if (!Number.isInteger(grade) || grade < 0 || grade > highestGrade)
      throw new Error(`${description} grades "${docKey}" ${grade}; grades are 0 to 3`);
    judgedKeys.add(docKey);
  }
  // A query with nothing relevant could never pass: it would only lower the score.
  if (!judgments.some(({ grade }) => grade >= relevantGrade))
    throw new Error(`${description} needs a judgment of 2 or 3`);
}

function checkQuery(query, ids, documentKeys, description) {
  requireText(query.id, `${description} id`);
  if (ids.has(query.id)) throw new Error(`${description}: id "${query.id}" repeats`);
  requireText(query.query, `${description} query`);
  requireOneOf(query.lang, corpusLanguages, `${description} lang`);
  requireText(query.cluster, `${description} cluster`);
  for (const tag of query.tags ?? []) requireOneOf(tag, corpusTags, `${description} tag`);
  requireCoordinates(query.origin, `${description} origin`);
  requireOneOf(query.status, judgmentStatuses, `${description} status`);
  checkJudgments(query.judgments, documentKeys, description);
}

/** The corpus, one JSON query per line (blank lines skipped), checked against the documents. */
export function parseCorpus(corpusText, documents) {
  const documentKeys = new Set(documents.map((document) => document.key));
  const ids = new Set();
  const queries = [];
  corpusText.split(/\r?\n/).forEach((line, lineIndex) => {
    if (line.trim() === "") return;
    const query = JSON.parse(line);
    checkQuery(query, ids, documentKeys, `Corpus line ${lineIndex + 1}`);
    ids.add(query.id);
    queries.push({ tags: [], filters: {}, ...query });
  });
  // An empty corpus would score NaN and pass as a first run: a truncated file must stop the run.
  if (queries.length === 0) throw new Error("corpus.jsonl holds no queries");
  return queries;
}

/**
 * The corpus version: a short hash of both files' parsed content, so a run is compared only with
 * runs over the same documents and judgments (line endings and spacing don't count).
 */
export function corpusVersionOf(documents, queries) {
  return createHash("sha256")
    .update(JSON.stringify({ documents, queries }))
    .digest("hex")
    .slice(0, 12);
}

/**
 * The document key of each result on the first page (null for a result outside the seed, such as
 * a potential seller): an offer card by its offerId, a provider card by its branchId.
 */
export function resultKeysOf(cards, documentKeyById) {
  return cards.slice(0, resultDepth).map((card) => {
    const id = card.resultKind === "EXACT_OFFER" ? card.offerId : card.branchId;
    return documentKeyById.get(id) ?? null;
  });
}

function discountedGain(grades) {
  return grades.reduce((sum, grade, rank) => sum + (2 ** grade - 1) / Math.log2(rank + 2), 0);
}

/**
 * NFR-05 for one query: it passes when its top 3 hold a result graded 2 or 3 and its top 1 isn't
 * graded 0; nDCG@10 against the ideal order of its judgments.
 */
export function judgeQuery(query, resultKeys) {
  const gradeByKey = new Map(query.judgments.map(({ docKey, grade }) => [docKey, grade]));
  const grades = resultKeys.map((key) => gradeByKey.get(key) ?? 0);
  const isPassing =
    grades.length > 0 &&
    grades[0] !== 0 &&
    grades.slice(0, passDepth).some((grade) => grade >= relevantGrade);
  const idealGrades = [...gradeByKey.values()].sort((first, second) => second - first);
  const ndcgAt10 =
    discountedGain(grades.slice(0, resultDepth)) /
    discountedGain(idealGrades.slice(0, resultDepth));
  return { id: query.id, isPassing, ndcgAt10, resultKeys };
}

function roundTo(value, decimalPlaces) {
  const scale = 10 ** decimalPlaces;
  return Math.round(value * scale) / scale;
}

/** Pass rate (percent, 1 place) and mean nDCG@10 (3 places) of judged queries. */
function scoreOf(judgedQueries) {
  const passingCount = judgedQueries.filter((judged) => judged.isPassing).length;
  const ndcgSum = judgedQueries.reduce((sum, judged) => sum + judged.ndcgAt10, 0);
  return {
    queryCount: judgedQueries.length,
    passRatePercent: roundTo((100 * passingCount) / judgedQueries.length, 1),
    ndcgAt10: roundTo(ndcgSum / judgedQueries.length, 3),
  };
}

/** Scores per segment value, in name order; `segmentsOf` lists a query's values. */
function scoresBy(queries, judgedById, segmentsOf) {
  const groups = new Map();
  for (const query of queries) {
    for (const segment of segmentsOf(query)) {
      if (!groups.has(segment)) groups.set(segment, []);
      groups.get(segment).push(judgedById.get(query.id));
    }
  }
  const sortedNames = [...groups.keys()].sort();
  return Object.fromEntries(sortedNames.map((name) => [name, scoreOf(groups.get(name))]));
}

/**
 * A run's scores: overall, per language, cluster and tag, the share of JUDGED queries, and the
 * failing queries with what they returned (so a drop explains itself).
 */
export function summariseRelevance(queries, judgedQueries) {
  const judgedById = new Map(judgedQueries.map((judged) => [judged.id, judged]));
  return {
    ...scoreOf(judgedQueries),
    judgedByPersonCount: queries.filter((query) => query.status === "JUDGED").length,
    byLanguage: scoresBy(queries, judgedById, (query) => [query.lang]),
    byCluster: scoresBy(queries, judgedById, (query) => [query.cluster]),
    byTag: scoresBy(queries, judgedById, (query) => query.tags),
    failingQueries: judgedQueries
      .filter((judged) => !judged.isPassing)
      .map(({ id, resultKeys }) => ({ id, top3: resultKeys.slice(0, passDepth) })),
  };
}

export const RelevanceVerdict = Object.freeze({ fail: "fail", warn: "warn", ok: "ok" });

/**
 * The best comparable run: same corpus version, a clean commit and not failed (a failed run must
 * never become a reference); the latest of equal ones. The best, not the latest, so small drops
 * can't add up run after run.
 */
function referenceOf(run, history) {
  return history
    .filter(
      (record) =>
        record.corpusVersion === run.corpusVersion &&
        !record.gitSha.endsWith("-dirty") &&
        record.verdict !== RelevanceVerdict.fail,
    )
    .sort(
      (first, second) =>
        first.passRatePercent - second.passRatePercent || first.date.localeCompare(second.date),
    )
    .at(-1);
}

/**
 * The run judged against its reference (DEC-022): a drop of more than gate.dropFailPoints fails.
 * Below gate.targetPercent (NFR-05) warns: the judgments are drafts until launch item A6. With
 * isReferenceRequired (the nightly job), a run with no reference fails, since it could never fail
 * on a drop.
 * @param run { corpusVersion, passRatePercent }
 * @param history earlier records: { date, gitSha, corpusVersion, passRatePercent, verdict }
 * @param gate { targetPercent, dropFailPoints }
 */
export function judgeRelevance(run, history, gate, { isReferenceRequired = false } = {}) {
  const reference = referenceOf(run, history);
  const isMissingReference = reference === undefined && isReferenceRequired;
  const isBelowTarget = run.passRatePercent < gate.targetPercent;
  const hasDropped =
    reference !== undefined &&
    reference.passRatePercent - run.passRatePercent > gate.dropFailPoints;
  const reasons = [];
  if (isMissingReference)
    reasons.push(
      `no reference run of corpus version ${run.corpusVersion}: commit a clean run's record ` +
        "(perf/relevance/README.md)",
    );
  else if (reference === undefined)
    reasons.push(`first run of corpus version ${run.corpusVersion}: nothing to compare with`);
  if (hasDropped)
    reasons.push(
      `pass rate ${run.passRatePercent} % dropped more than ${gate.dropFailPoints} points ` +
        `from ${reference.passRatePercent} % (${reference.gitSha})`,
    );
  if (isBelowTarget)
    reasons.push(`pass rate ${run.passRatePercent} % is under the NFR-05 ${gate.targetPercent} %`);
  let verdict = RelevanceVerdict.ok;
  if (hasDropped || isMissingReference) verdict = RelevanceVerdict.fail;
  else if (isBelowTarget) verdict = RelevanceVerdict.warn;
  return {
    verdict,
    reasons,
    reference:
      reference === undefined
        ? null
        : {
            gitSha: reference.gitSha,
            date: reference.date,
            passRatePercent: reference.passRatePercent,
          },
  };
}
