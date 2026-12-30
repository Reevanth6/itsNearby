// Steps an owner repeats in several journeys. `shots` is a function (id, note, options) or null to stay quiet.
import { SITE, sampleFiles } from "./lib.mjs";

const quiet = async () => {};

async function findCategory(page, text) {
  await page.getByRole("searchbox", { name: "Find a category" }).fill(text);
  await page.getByRole("button", { name: "Find" }).click();
  await page.waitForTimeout(600);
}

/**
 * The "Create or claim your business" wizard from its first step to the claim page: search, add, basics,
 * relationship. Returns the claim's address. The owner is signed in already.
 */
export async function addBusiness(page, shop, take = quiet) {
  await page.goto(`${SITE}/provider/onboarding`);
  await page.getByLabel("Business name").waitFor();
  await take("find-empty", "Step 1 of 3: search for the business first");
  await page.getByLabel("Business name").fill(shop.name);
  await page.getByLabel("Business phone (optional)").fill(shop.phone);
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await page.getByRole("button", { name: "Add your business" }).waitFor();
  await take("find-none", "Nothing found: the owner can add it");
  await page.getByRole("button", { name: "Add your business" }).click();

  await page.getByRole("searchbox", { name: "Find a category" }).waitFor();
  await take("basics-empty", "Step 2 of 3: every category is listed under the search", { maxScreens: 2 });
  await findCategory(page, shop.main[0]);
  await page.getByRole("radio", { name: `Main category: ${shop.main[1]}`, exact: true }).check();
  for (const [text, name] of shop.also) {
    await findCategory(page, text);
    await page.getByRole("checkbox", { name: `Also ${name}`, exact: true }).check();
  }
  await page.getByRole("textbox", { name: "Description (optional)" }).fill(shop.description);
  await take("basics-filled", "Step 2 filled in: a main category, two more and a description", { maxScreens: 2 });
  await page.getByRole("button", { name: "Continue" }).click();

  await page.getByRole("radio", { name: "I own this business" }).waitFor();
  await take("relationship-empty", "Step 3 of 3: the relationship to the business");
  await page.getByRole("radio", { name: "I own this business" }).check();
  if (shop.note) await page.getByRole("textbox", { name: /Anything our team should know/ }).fill(shop.note);
  await take("relationship-filled", "Step 3 filled in");
  await page.getByRole("button", { name: "Start verification" }).click();
  await page.waitForURL(/\/provider\/claims\//, { timeout: 20000 });
  await page.getByRole("heading", { name: /Your claim/ }).waitFor();
  return page.url();
}

/** Uploads one proof file on the claim page and waits until it is listed. */
export async function addProof(page, kind, file, expectedCount) {
  await page.getByRole("radio", { name: kind }).check();
  await page.locator("input[type=file]").setInputFiles(file);
  await page.getByRole("checkbox", { name: /I may share these files/ }).check();
  await page.getByRole("button", { name: "Upload" }).click();
  await page.getByText(`${expectedCount} of 5 files`).waitFor({ timeout: 45000 });
}

/** The kind of photo that someone who has no shop chooses in place of the shop front (ST-120). */
export const WORK_PHOTO = /Photo of your tools, or of you at work/;

/** From the claim page: a document, a photo of the shop (of the tools, `hasNoShop`), and Submit for review. */
export async function submitClaim(page, take = quiet, { hasNoShop = false } = {}) {
  const files = await sampleFiles(page);
  const [kind, photo] = hasNoShop ? [WORK_PHOTO, files.tools] : [/Photo of your shop front/, files.photo];
  await take("claim-new", "The claim page: what is still needed, the documents, Submit and Withdraw", { maxScreens: 3 });
  await page.getByRole("button", { name: "Submit for review" }).click();
  await page.getByText(/Not submitted\. Fix/).waitFor();
  await take("claim-too-early", "Submit before the documents are there: the two missing items", { maxScreens: 3 });
  await addProof(page, "Trade licence", files.licence, 1);
  await take("claim-one-file", "One document added", { maxScreens: 3 });
  await addProof(page, kind, photo, 2);
  await take("claim-two-files", "The photo added: nothing is missing now", { maxScreens: 3 });
  // DEC-100: before it is submitted, withdrawing deletes the files and the note, so the sheet says so.
  await page.getByRole("button", { name: "Withdraw claim" }).click();
  await page.getByText(/We'll delete its files and your note/).waitFor();
  await take("claim-withdraw-asks", "Withdraw before submitting: what is deleted, and that it can't be undone", {
    viewportOnly: true,
  });
  await page.getByRole("button", { name: "Keep my claim" }).click();
  await page.getByRole("dialog").waitFor({ state: "detached" }).catch(() => {});
  await page.getByRole("button", { name: "Submit for review" }).click();
  await page.getByText("Status: Submitted – waiting for review").waitFor({ timeout: 20000 });
  await take("claim-submitted", "Submitted: waiting for review, usually within 3 working days", { maxScreens: 3 });
}
