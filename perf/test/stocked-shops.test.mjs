// Where perf/k6/lib/stocked-shops.js says perf/data/stocked-shops.sql puts its shops (ST-060 design §23.16), checked
// against that file's own shop sizes. PerfSeedTests checks the same numbers against the rows it loads.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { describe, it } from "node:test";
import {
  documentIdOf,
  documentsPerBlock,
  shopCountOf,
  shopDocumentNumberOf,
  shopSizes,
} from "../k6/lib/stocked-shops.js";

describe("the stocked shops' sizes", () => {
  it("are the SQL's, and fill a block of documents", async () => {
    const statements = await readFile(
      new URL("../data/stocked-shops.sql", import.meta.url),
      "utf8",
    );
    let lastPlace = 0;
    const cases = [];
    for (const { shopCount, offerCount } of shopSizes.filter((size) => size.offerCount > 0)) {
      lastPlace += shopCount;
      cases.push([String(lastPlace), String(offerCount)]);
    }
    assert.deepEqual(
      [...statements.matchAll(/WHEN place_in_block <= (\d+) THEN (\d+)/g)].map(
        ([, place, offers]) => [place, offers],
      ),
      cases,
    );
    assert.match(statements, /generate_series\(1, 300\) AS place_in_block/);
    const documents = shopSizes.map(({ shopCount, offerCount }) => shopCount * (offerCount + 1));
    assert.equal(
      documents.reduce((sum, count) => sum + count),
      documentsPerBlock,
    );
    assert.equal(
      shopSizes.reduce((sum, { shopCount }) => sum + shopCount, 0),
      300,
    );
  });
});

describe("shopDocumentNumberOf", () => {
  it("counts the documents before the shop, block after block", () => {
    assert.equal(shopDocumentNumberOf(999, 0), 1);
    assert.equal(shopDocumentNumberOf(999, 3), 3001);
    assert.equal(shopDocumentNumberOf(999, 4), 10_001);
    assert.equal(shopDocumentNumberOf(189, 0), 4001);
    assert.equal(shopDocumentNumberOf(5, 0), 9681);
    assert.equal(shopDocumentNumberOf(5, 21), 19_687);
    assert.equal(shopDocumentNumberOf(0, 199), 10_000);
  });

  it("refuses a size no shop has", () =>
    assert.throws(() => shopDocumentNumberOf(20, 0), /No shop .* lists 20 offers/));
});

describe("shopCountOf", () => {
  it("counts the shops of a size over all the blocks", () => {
    assert.equal(shopCountOf(999, 500_000), 200);
    assert.equal(shopCountOf(5, 10_000), 20);
  });
});

describe("documentIdOf", () => {
  it("writes the number in hexadecimal at the end of the id", () => {
    assert.equal(documentIdOf(1), "00000000-0000-7000-9000-000000000001");
    assert.equal(documentIdOf(500_000), "00000000-0000-7000-9000-00000007a120");
  });
});
