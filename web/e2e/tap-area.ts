import { expect, type Locator } from "@playwright/test";

/** Touch targets on the web are at least 44 px high (UX-DS-13). */
export const MIN_TAP_PX = 44;

/** How many pixels of height, through its middle, take a tap meant for `target`. Not its width. */
export async function tapHeightOf(target: Locator): Promise<number> {
  return target.evaluate((element) => {
    element.scrollIntoView({ block: "center" });
    const { left, top, width, height } = element.getBoundingClientRect();
    const isHit = (y: number) =>
      element.contains(document.elementFromPoint(left + width / 2, y + 0.5));
    let first = Math.floor(top + height / 2);
    let last = first;
    while (isHit(first - 1)) first--;
    while (isHit(last + 1)) last++;
    return last - first + 1;
  });
}

/** Nothing beside or over `target` takes a tap from its height (a pixel is left for rounding). */
export async function expectWholeTapHeight(target: Locator): Promise<void> {
  const { height } = (await target.boundingBox())!;
  expect(await tapHeightOf(target)).toBeGreaterThanOrEqual(Math.floor(height) - 1);
}
