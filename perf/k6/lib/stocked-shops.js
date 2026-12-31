// Where perf/data/stocked-shops.sql puts its shops, for the scripts that open one (ST-060 design §23.16 item 6). No k6
// imports, so node tests it, against the SQL's own shop sizes.

/** Every so many documents hold the same shops again; run.sh takes only a multiple of it. */
export const documentsPerBlock = 10_000;

/** A block's shops in the order the SQL numbers them: how many, and how many offers each lists. */
export const shopSizes = [
  { shopCount: 4, offerCount: 999 },
  { shopCount: 16, offerCount: 189 },
  { shopCount: 30, offerCount: 67 },
  { shopCount: 30, offerCount: 19 },
  { shopCount: 20, offerCount: 5 },
  { shopCount: 200, offerCount: 0 },
];

/** The id of a document by its number: a shop's branch, or an offer and its catalog rows. */
export function documentIdOf(documentNumber) {
  return `00000000-0000-7000-9000-${documentNumber.toString(16).padStart(12, "0")}`;
}

/**
 * The document number of a shop: `shopIndex`, from 0, among all the shops that list `offerCount`, block after block.
 * Its offers have the numbers after it.
 */
export function shopDocumentNumberOf(offerCount, shopIndex) {
  let firstNumber = 1;
  for (const size of shopSizes) {
    if (size.offerCount === offerCount) {
      const block = Math.floor(shopIndex / size.shopCount);
      const placeInBlock = shopIndex % size.shopCount;
      return firstNumber + block * documentsPerBlock + placeInBlock * (offerCount + 1);
    }
    firstNumber += size.shopCount * (size.offerCount + 1);
  }
  throw new Error(`No shop of perf/data/stocked-shops.sql lists ${offerCount} offers`);
}

/** How many shops list `offerCount`, over `documentCount` documents. */
export function shopCountOf(offerCount, documentCount) {
  const size = shopSizes.find((shops) => shops.offerCount === offerCount);
  return (size.shopCount * documentCount) / documentsPerBlock;
}
