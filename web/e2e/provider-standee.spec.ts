import { readFileSync } from "node:fs";
import AxeBuilder from "@axe-core/playwright";
import { expect, test, type BrowserContext, type Page } from "@playwright/test";
import jsQR from "jsqr";
import { ScriptedApi, signedIn } from "./scripted-api";

// ST-098 (DEC-083): the QR standee on the built site: the drawn code is read back from the page's
// picture, and the paper is one page in the size chosen.

const BUSINESS_ID = "0193b000-0000-7000-8000-0000000000b1";
const BRANCH_ID = "0193b000-0000-7000-8000-0000000000c1";
const CATEGORY_ID = "0193b000-0000-7000-8000-0000000000d1";
const PATH = `/provider/b/${BUSINESS_ID}/branches/${BRANCH_ID}/standee`;
const MM_PER_POINT = 25.4 / 72;

const business = (displayName: string) => ({
  id: BUSINESS_ID,
  displayName,
  displayNameKn: null,
  primaryCategoryId: CATEGORY_ID,
  categoryIds: [CATEGORY_ID],
  description: null,
  website: null,
  verificationStatus: "VERIFIED",
  publicationStatus: "PUBLISHED",
  managementStatus: "MANAGED",
  operationalStatus: "ACTIVE",
  operationalReasonCode: null,
  reopensOn: null,
  branchCount: 1,
  publishedBranchCount: 1,
  roles: ["OWNER"],
  permissions: ["business.profile.edit", "branch.profile.edit"],
  version: 1,
});

const branch = {
  id: BRANCH_ID,
  name: "Jayanagar",
  nameKn: null,
  status: "PUBLISHED",
  locationType: "STOREFRONT",
  localityName: "Jayanagar",
  version: 4,
  publishBlockers: [],
  hasHours: true,
  locationReview: null,
  liveStatus: null,
};

async function openStandee(context: BrowserContext, name = "Namma Tiffin Room"): Promise<Page> {
  await context.addInitScript(() => localStorage.setItem("itsnearby.signedIn", "1"));
  const reply = (body: unknown) => () => ({ status: 200, body });
  await new ScriptedApi()
    .on("POST /v1/auth/token/refresh", reply(signedIn("access-1")))
    .on(
      "GET /v1/provider/businesses",
      reply({ items: [{ ...business(name), name, nameKn: null }] }),
    )
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}`, reply(business(name)))
    .on(`GET /v1/provider/businesses/${BUSINESS_ID}/branches`, reply({ items: [branch] }))
    .on(
      `GET /v1/categories/${CATEGORY_ID}`,
      reply({
        id: CATEGORY_ID,
        slug: "restaurants",
        name: "Restaurants",
        description: null,
        kind: "MIXED",
        cluster: "FOOD_DINING",
        parentId: null,
        ancestors: [],
      }),
    )
    .attach(context);
  const page = await context.newPage();
  await page.goto(PATH);
  await expect(
    page.getByRole("img", { name: `Your standee: ${name}. Scan for menu.` }),
  ).toBeVisible();
  return page;
}

/** What a phone would read from the drawing on the screen, pin and all. */
async function readCode(page: Page): Promise<string | undefined> {
  const shot = await page.locator(".standee-sheet").screenshot({ scale: "css" });
  const { data, width, height } = await page.evaluate(async (png) => {
    const image = new Image();
    image.src = `data:image/png;base64,${png}`;
    await image.decode();
    const canvas = Object.assign(document.createElement("canvas"), {
      width: image.width,
      height: image.height,
    });
    const ink = canvas.getContext("2d") as CanvasRenderingContext2D;
    ink.drawImage(image, 0, 0);
    const pixels = ink.getImageData(0, 0, image.width, image.height);
    // One character a pixel (its red): a list of numbers takes the test's whole time to cross over.
    const reds = pixels.data.filter((_, at) => at % 4 === 0);
    const data = Array.from(reds, (red) => String.fromCharCode(red)).join("");
    return { data, width: image.width, height: image.height };
  }, shot.toString("base64"));
  const pixels = new Uint8ClampedArray(data.length * 4).map((_, at) =>
    data.charCodeAt(Math.floor(at / 4)),
  );
  return jsQR(pixels, width, height)?.data;
}

for (const colorScheme of ["light", "dark"] as const)
  test(`the code is read from the ${colorScheme} page, and leads to the branch`, async ({
    context,
  }) => {
    const page = await openStandee(context);
    await page.emulateMedia({ colorScheme });

    // `WEB_SITE_URL` of playwright.config.ts, with no name and no language (DEC-083 item 6).
    expect(await readCode(page)).toBe(`http://localhost:3000/b/${BRANCH_ID}`);
    const { violations } = await new AxeBuilder({ page }).analyze();
    expect(violations).toEqual([]);
  });

test("the address without a language and name leads to the shop's page", async ({ request }) => {
  const answer = await request.get(`/b/${BRANCH_ID}`, { maxRedirects: 0 });
  expect(answer.status()).toBe(307);
  expect(answer.headers().location).toContain(`/en/b/${BRANCH_ID}`);
});

for (const [option, widthMm, heightMm] of [
  ["A5, for the counter", 148, 210],
  ["A4, for the wall", 210, 297],
] as const)
  test(`${option}: one page of that size, with the standee alone on it`, async ({ context }) => {
    const page = await openStandee(context);
    await page.getByRole("radio", { name: option }).check();

    const file = test.info().outputPath("standee.pdf");
    await page.pdf({ path: file, preferCSSPageSize: true });

    const pdf = readFileSync(file, "latin1");
    expect(pdf.match(/\/Type\s*\/Page\b/g)).toHaveLength(1);
    const box = /MediaBox\s*\[0 0 ([\d.]+) ([\d.]+)\]/.exec(pdf) as RegExpExecArray;
    expect(Math.abs(Number(box[1]) * MM_PER_POINT - widthMm)).toBeLessThan(0.5);
    expect(Math.abs(Number(box[2]) * MM_PER_POINT - heightMm)).toBeLessThan(0.5);
    await page.emulateMedia({ media: "print" });
    await expect(page.getByRole("heading", { level: 1 })).toBeHidden();
    await expect(page.getByRole("banner")).toBeHidden();
    const sheet = await page.locator(".standee-sheet > svg").boundingBox();
    expect([sheet?.x, sheet?.y]).toEqual([0, 0]);
  });

for (const name of [
  "W".repeat(120),
  "Raghavendra Plumbing and Electrical Works",
  "WOMEN'S MAMMOTH WHOLESALE MARKET",
  "Mmmm Wwww Mmmm Wwww Mmmm Wwww Mmmm Wwww",
])
  test(`a long name stays on the paper: ${name.slice(0, 24)}`, async ({ context }) => {
    const page = await openStandee(context, name);
    const edges = await page.locator(".standee-name").evaluateAll((lines) =>
      (lines as SVGTextElement[]).map((line) => {
        const { x, width } = line.getBBox();
        return [x, x + width] as const;
      }),
    );
    for (const [left, right] of edges) {
      expect(left).toBeGreaterThan(8);
      expect(right).toBeLessThan(140);
    }
  });
