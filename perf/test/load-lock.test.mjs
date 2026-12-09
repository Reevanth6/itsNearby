// The lock the two search-document loads share (ST-034, CS-46/CS-48):
// perf/data/search-documents.sql and perf/relevance/seed.sql take the same transaction-scoped
// advisory lock, inside their transaction, as a statement of its own before they check for each
// other's documents, and before they change anything. A key that drifted in one file would silently
// drop the protection. perf/load-lock-check.sh runs two loads against Postgres (CI job perf).
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { describe, it } from "node:test";

const loadFiles = ["data/search-documents.sql", "relevance/seed.sql"];
const lockPattern = /pg_try_advisory_xact_lock\(hashtextextended\('([^']+)', 0\)\)/g;

/** The file's SQL without its comment lines, so only statements are searched. */
async function statementsOf(loadFile) {
  const text = await readFile(new URL(`../${loadFile}`, import.meta.url), "utf8");
  return text
    .split(/\r?\n/)
    .filter((line) => !line.trimStart().startsWith("--"))
    .join("\n");
}

describe("the search-document load lock", () => {
  it("is the same key in both loads", async () => {
    const keys = [];
    for (const loadFile of loadFiles) {
      const locks = [...(await statementsOf(loadFile)).matchAll(lockPattern)];
      assert.equal(locks.length, 1, `${loadFile} takes the lock once`);
      keys.push(locks[0][1]);
    }
    assert.deepEqual(keys, ["perf:search-documents-load", "perf:search-documents-load"]);
  });

  for (const loadFile of loadFiles) {
    it(`is taken inside ${loadFile}'s transaction before any document statement`, async () => {
      const statements = await statementsOf(loadFile);
      const lockAt = statements.search(lockPattern);
      const firstDocumentStatementAt = statements.indexOf("search.search_documents");

      assert.ok(statements.indexOf("BEGIN;") < lockAt, "the lock follows BEGIN;");
      assert.ok(lockAt < firstDocumentStatementAt, "the lock comes before any document statement");
      assert.match(
        statements.slice(lockAt, firstDocumentStatementAt),
        /END IF;/,
        "the check is a statement of its own, so its snapshot follows the lock",
      );
    });
  }
});
