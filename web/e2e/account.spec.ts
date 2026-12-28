import AxeBuilder from "@axe-core/playwright";
import { pastTheWidth } from "./catalog-kit";
import { GOOD_CODE, ScriptedApi, signedIn, SITE, type Call } from "./scripted-api";
import { expect, test, type Page } from "./watched";

// ST-115 (ID-05.1, ID-05.3, V2-LIF-01.2): a person gets their file, and closes their account.

const FILE = { kind: "DATA_EXPORT", status: "COMPLETED", requestedAt: "2026-12-26T06:00:00Z" };
const SHOPS = [
  { id: "b1", name: "Kaveri Fans", outcome: "STAYS_UNMANAGED", hasPublicPlace: true },
  { id: "b2", name: "Meera Tailoring", outcome: "STAYS_UNMANAGED", hasPublicPlace: false },
];

/** Signed in on this browser, with these shops; `hasFile` once the worker has made one. */
class AccountApi extends ScriptedApi {
  hasFile = false;

  constructor(shops: unknown[] = []) {
    super();
    this.on("POST /v1/auth/token/refresh", () => ({ status: 200, body: signedIn("access-1") }))
      .on("GET /v1/me/account-closure", () => ({ status: 200, body: { businesses: shops } }))
      .on("GET /v1/me/deletion-requests", () => ({
        status: 200,
        body: {
          items: this.hasFile
            ? [{ ...FILE, fileId: "file-1", readyUntil: "2027-01-02T06:00:00Z" }]
            : [],
        },
      }))
      .on("POST /v1/me/deletion-requests", () => {
        this.hasFile = true;
        return { status: 202, body: {} };
      })
      .on("POST /v1/auth/step-up", (call) =>
        (call.body as { code: string }).code === GOOD_CODE
          ? { status: 200, body: { stepUpToken: "step-token", expiresAt: "" } }
          : { status: 401, body: { status: 401, code: "otp_invalid" } },
      )
      .on("GET /v1/me/data-exports/file-1", () => ({ status: 200, body: { format: 2 } }));
  }
}

/** This browser signed in before; once, so that a sign-out on the way stays one. */
const signInBefore = (page: Page) =>
  page.addInitScript(() => {
    if (sessionStorage.getItem("began") === null) localStorage.setItem("itsnearby.signedIn", "1");
    sessionStorage.setItem("began", "1");
  });

async function open(page: Page, api: ScriptedApi) {
  await api.attach(page);
  await signInBefore(page);
  await page.goto("/en/account");
}

const sheet = (page: Page) => page.getByRole("dialog", { name: "Confirm it's you" });
const bodyOf = (call: Call) => call.body;

test("a person gets their file with one code", async ({ page }) => {
  const api = new AccountApi();
  await open(page, api);

  await page.getByRole("button", { name: "Get my data" }).click();
  await expect(sheet(page)).toContainText("It gets your file and does nothing else.");
  await page.getByLabel("6-digit code").fill(GOOD_CODE);
  await page.getByRole("button", { name: "Get my file" }).click();
  await expect(page.getByText("Your file is ready until 2 Jan 2027")).toBeVisible();
  const download = page.waitForEvent("download");
  await page.getByRole("button", { name: "Download" }).click();

  expect((await download).suggestedFilename()).toBe("peeknear-your-data.json");
  // No number is asked for or sent: the code goes to the account's own phone.
  expect(api.callsTo("POST", "/v1/auth/otp/challenges").map(bodyOf)).toEqual([
    { purpose: "STEP_UP", stepUpPurpose: "DATA_EXPORT", locale: "en" },
  ]);
  expect(api.callsTo("POST", "/v1/me/deletion-requests")[0].headers).toMatchObject({
    "x-step-up-token": "step-token",
  });
});

test("a person closes their account and this browser forgets them", async ({ page }) => {
  const api = new AccountApi(SHOPS);
  await open(page, api);
  await page.evaluate(() =>
    localStorage.setItem(
      "itsnearby.recentSearches",
      JSON.stringify({ version: 1, items: [{ text: "tailor", searchedAt: "2026-12-26" }] }),
    ),
  );

  await page.getByRole("button", { name: "Delete my account" }).click();
  const question = page.getByRole("dialog", { name: "Delete your account?" });
  await expect(question).toContainText(
    "Kaveri Fans and Meera Tailoring will have no owner on PeekNear.",
  );
  await question.getByRole("button", { name: "Send me a code to delete it" }).click();
  await expect(sheet(page)).toContainText("It deletes your account and does nothing else.");
  await page.getByLabel("6-digit code").fill(GOOD_CODE);
  await sheet(page).getByRole("button", { name: "Delete my account" }).click();

  await expect(page).toHaveURL(`${SITE}/en/account/deleted`);
  await expect(page.getByRole("heading", { name: "Your account is being deleted" })).toBeVisible();
  await expect(page.getByRole("link", { name: "Sign in" })).toHaveCount(0);
  expect(api.callsTo("POST", "/v1/auth/logout")).toHaveLength(1);
  const kept = await page.evaluate(() => JSON.stringify(localStorage));
  expect(kept).not.toContain("tailor");
  expect(kept).not.toContain("signedIn");
});

test("the Account menu leads here, and a guest signs in first", async ({ page }) => {
  await new AccountApi().attach(page);
  await signInBefore(page);
  await page.goto("/en");
  await page.getByRole("button", { name: "Account" }).click();
  await page.getByRole("link", { name: "Your data" }).click();
  await expect(page).toHaveURL(`${SITE}/en/account`);
  // The page's own line: the closed menu holds the same words.
  await expect(
    page.getByRole("paragraph").filter({ hasText: "Signed in as +91******0001" }),
  ).toBeVisible();

  const guest = await page.context().browser()!.newPage();
  await new ScriptedApi().attach(guest);
  await guest.goto(`${SITE}/en/account`);
  await guest.getByRole("link", { name: "Sign in to see your data" }).click();
  await expect(guest.getByRole("dialog", { name: "Sign in to see your data" })).toBeVisible();
  await guest.close();
});

test("fits a small phone and passes axe, with its sheets, light and dark", async ({ page }) => {
  await page.setViewportSize({ width: 320, height: 640 });
  await open(page, new AccountApi(SHOPS));
  await page.getByText("What stays, and for how long").click();

  async function check(state: string) {
    expect(await pastTheWidth(page), state).toEqual([]);
    for (const colorScheme of ["light", "dark"] as const) {
      await page.emulateMedia({ colorScheme });
      const { violations } = await new AxeBuilder({ page }).analyze();
      expect(
        violations.map(({ id, nodes }) => `${id}: ${nodes[0].html}`),
        `${state}, ${colorScheme}`,
      ).toEqual([]);
    }
  }
  await check("the page");
  await page.getByRole("button", { name: "Delete my account" }).click();
  await check("the question");
  await page.getByRole("button", { name: "Send me a code to delete it" }).click();
  await expect(sheet(page)).toBeVisible();
  await check("the code");
});
