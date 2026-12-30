// The lock the search-document loads share (ST-034, CS-46/CS-48): perf/data/search-documents.sql,
// perf/data/stocked-shops.sql and perf/relevance/seed.sql take the same transaction-scoped
// advisory lock, inside a READ COMMITTED transaction that lasts until their documents are written,
// as a statement of its own before they check for each other's documents, and before they change
// anything. A key that drifted in one file, or a lock outside the transaction (released at the end
// of its statement), would silently drop the protection. perf/load-lock-check.sh races two loads
// against Postgres (CI job perf).
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { describe, it } from "node:test";

const loadFiles = ["data/search-documents.sql", "data/stocked-shops.sql", "relevance/seed.sql"];
const lockPattern = /pg_try_advisory_xact_lock\(hashtextextended\('([^']+)', 0\)\)/g;
// The check's snapshot follows the lock only under READ COMMITTED (a statement's own snapshot).
const transactionStart = "BEGIN ISOLATION LEVEL READ COMMITTED;";
const documentInsert = "INSERT INTO search.search_documents";

/** The file's SQL without its comment lines, so only statements are searched. */
async function statementsOf(loadFile) {
  const text = await readFile(new URL(`../${loadFile}`, import.meta.url), "utf8");
  return text
    .split(/\r?\n/)
    .filter((line) => !line.trimStart().startsWith("--"))
    .join("\n");
}

describe("the search-document load lock", () => {
  it("is the same key in every load", async () => {
    const keys = [];
    for (const loadFile of loadFiles) {
      const locks = [...(await statementsOf(loadFile)).matchAll(lockPattern)];
      assert.equal(locks.length, 1, `${loadFile} takes the lock once`);
      keys.push(locks[0][1]);
    }
    assert.deepEqual(new Set(keys), new Set(["perf:search-documents-load"]));
  });

  for (const loadFile of loadFiles) {
    it(`comes first in ${loadFile}'s READ COMMITTED transaction, held to the writes`, async () => {
      const statements = await statementsOf(loadFile);
      const beginAt = statements.indexOf(transactionStart);
      const lockAt = statements.search(lockPattern);
      const firstDocumentStatementAt = statements.indexOf("search.search_documents");
      const insertAt = statements.indexOf(documentInsert);

      assert.ok(beginAt >= 0 && beginAt < lockAt, `the lock follows ${transactionStart}`);
      assert.ok(lockAt < firstDocumentStatementAt, "the lock comes before any document statement");
      assert.ok(insertAt > lockAt, "the documents are written after the lock");
      assert.doesNotMatch(
        statements.slice(beginAt, insertAt),
        /\bCOMMIT;/,
        "the transaction, and so the lock, lasts until the documents are written",
      );
      assert.match(
        statements.slice(lockAt, firstDocumentStatementAt),
        /END IF;/,
        "the check is a statement of its own, so its snapshot follows the lock",
      );
    });
  }
});
