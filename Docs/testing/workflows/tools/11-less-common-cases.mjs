// Journey W-11: what the main journeys don't reach (run after 10, on their data). The category pages search
// engines land on, a shop's full list, claiming a business that is already listed and withdrawing the claim,
// a shop that closes for a while or is hidden, a changed phone number that staff check, and a fraud report.
import fs from "node:fs";
import path from "node:path";
import { PEOPLE, SHOPS } from "./cast.mjs";
import { OUT, SITE, done, note, open, openAs, part, shot, signIn } from "./lib.mjs";
import { staffPage } from "./staff.mjs";

/** Where an earlier journey's step was taken, from the list of steps. */
function addressOf(id) {
  const lines = fs.readFileSync(path.join(OUT, "manifest.jsonl"), "utf8").trim().split("\n").map((line) => JSON.parse(line));
  return lines.filter((line) => line.id === id).at(-1).url;
}

const guest = await open("guest", { fresh: true });
await part(1, guest, async () => {
  // The pages a search engine sends people to.
  await guest.goto(`${SITE}/en/c/plumbing`);
  await guest.getByRole("heading", { level: 1 }).waitFor();
  await shot(guest, "w11-01-category-page", "A category's own page for the whole city", { maxScreens: 3 });
  await note(guest, "w11-01");
  await guest.goto(`${SITE}/en/c/plumbing/jayanagar-9th-block`);
  await guest.getByRole("heading", { level: 1 }).waitFor();
  await shot(guest, "w11-02-category-area-page", "The category in one area", { maxScreens: 3 });
  await note(guest, "w11-02");
  // Everything a shop sells, on its own page.
  await guest.goto(`${SITE}${addressOf("w07-21-shop-page")}/offers`);
  await guest.getByRole("heading", { level: 1 }).waitFor();
  await shot(guest, "w11-03-shop-all-items", "Everything a shop sells, on one page", { maxScreens: 3 });
  await note(guest, "w11-03");
});

const divya = await openAs("divya", PEOPLE.divya.phone, "/provider");
await part(2, divya, async () => {
  // A business that is already listed: the search finds it, and someone else asks to manage it.
  await divya.goto(`${SITE}/provider/onboarding`);
  await divya.getByLabel("Business name").waitFor();
  await divya.getByLabel("Business name").fill("Sri Balaji Electricals");
  await divya.getByRole("button", { name: "Search", exact: true }).click();
  await divya.getByText("Is it one of these?").waitFor({ timeout: 15000 });
  await shot(divya, "w11-10-find-found", "The search finds a business that already has a verified owner");
});

const nisha = await openAs("nisha", PEOPLE.nisha.phone, "/provider");
await part(3, nisha, async () => {
  // Withdrawing a claim.
  await nisha.goto(`${SITE}/provider`);
  await nisha.getByRole("heading", { level: 1 }).waitFor();
  await nisha.getByRole("main").getByRole("link", { name: /Nisha Tailors/ }).first().click();
  await nisha.getByRole("button", { name: "Withdraw claim" }).waitFor({ timeout: 15000 });
  await nisha.getByRole("button", { name: "Withdraw claim" }).click();
  await nisha.getByRole("dialog").waitFor();
  await shot(nisha, "w11-20-withdraw-confirm", "Withdraw claim asks first", { viewportOnly: true });
  await nisha.getByRole("button", { name: "Withdraw", exact: true }).click();
  await nisha.waitForTimeout(2500);
  await shot(nisha, "w11-21-withdrawn", "The claim withdrawn", { maxScreens: 3 });
  await note(nisha, "w11-21");
});

const ravi = await openAs("ravi", PEOPLE.ravi.phone, "/provider");
const arjun = await open("arjun");
let branch = "";

/** Opens Ravi's branch page and returns its address. */
async function openBranch() {
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("link", { name: "Branches" }).click();
  await ravi.getByRole("heading", { name: "Branches" }).waitFor();
  await ravi.getByRole("main").getByRole("link").filter({ hasNotText: "Add branch" }).first().click();
  await ravi.waitForURL(/\/branches\/[0-9a-f-]{36}$/);
  return new URL(ravi.url()).pathname;
}

/** A customer's page is kept for up to 5 minutes (DEC-041): reload until it says `text`, at most 7 minutes. */
async function untilCustomersSee(page, address, text) {
  const started = Date.now();
  for (;;) {
    await page.goto(`${SITE}${address}`);
    await page.getByRole("heading", { level: 1 }).waitFor();
    if ((await page.getByText(text).count()) > 0) break;
    if (Date.now() - started > 7 * 60_000) throw new Error(`customers still don't see "${text}"`);
    await page.waitForTimeout(20_000);
  }
  console.log(`  customers saw it after ${Math.round((Date.now() - started) / 1000)} s`);
}

await part(4, ravi, async () => {
  // Closed for a while: the owner says why, and what a customer then sees.
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  await ravi.getByRole("link", { name: "Business profile" }).click();
  await ravi.getByRole("heading", { name: "Business profile" }).waitFor();
  await ravi.getByRole("radio", { name: "Temporarily closed" }).check();
  await ravi.getByRole("radio", { name: "Holiday" }).check();
  await ravi.getByRole("button", { name: "Save business status" }).click();
  await ravi.getByRole("button", { name: "Save business status" }).and(ravi.locator(":disabled")).waitFor({ timeout: 15000 });
  await shot(ravi, "w11-30-temporarily-closed-saved", "Temporarily closed for a holiday, saved", { maxScreens: 3 });
  await untilCustomersSee(divya, addressOf("w07-21-shop-page"), /Temporarily closed/i);
  await shot(divya, "w11-31-temporarily-closed-customer", "A temporarily closed shop for a customer", { maxScreens: 3 });
  await ravi.getByRole("radio", { name: "Open for business" }).check();
  await ravi.getByRole("button", { name: "Save business status" }).click();
  await ravi.getByRole("status").filter({ hasText: "Saved" }).first().waitFor({ timeout: 15000 });
});

await part(5, ravi, async () => {
  // Hidden from customers, and published again.
  branch = await openBranch();
  await ravi.getByRole("button", { name: "Hide from customers" }).click();
  await ravi.getByRole("dialog").waitFor();
  await shot(ravi, "w11-40-hide-dialog", "Hide from customers asks why", { viewportOnly: true });
  await ravi.getByRole("radio", { name: "Updating its details" }).check();
  await ravi.getByRole("button", { name: "Hide branch" }).click();
  await ravi.waitForTimeout(2500);
  await shot(ravi, "w11-41-branch-hidden", "The branch hidden: what its page says now", { maxScreens: 5 });
  await note(ravi, "w11-41");
  await ravi.getByRole("button", { name: "Publish branch" }).click();
  await ravi.waitForTimeout(2500);
  await note(ravi, "w11-42");
});

await part(6, ravi, async () => {
  // A new phone number on a published branch.
  branch ||= await openBranch();
  await ravi.goto(`${SITE}${branch}`);
  const contacts = ravi.getByRole("region", { name: "Contacts" });
  await contacts.getByRole("textbox", { name: "Phone number 1" }).fill("9845099999");
  await contacts.getByRole("button", { name: "Save" }).click();
  await contacts.getByRole("status").filter({ hasText: "Saved" }).waitFor({ timeout: 15000 });
  await contacts.scrollIntoViewIfNeeded();
  await shot(ravi, "w11-50-phone-changed", "A new phone number saved on a published branch", { maxScreens: 5 });
});

await part(7, divya, async () => {
  // A possible fraud goes straight to staff, not to the shop.
  await divya.goto(`${SITE}${addressOf("w07-31-rental-page")}`);
  await divya.getByRole("heading", { level: 1 }).waitFor();
  await divya.getByRole("link", { name: "Report wrong info" }).click();
  await divya.getByRole("heading", { name: "What is wrong?" }).waitFor();
  await divya.getByRole("radio", { name: "This may be a fraud" }).check();
  await divya.waitForTimeout(400);
  const more = divya.getByRole("textbox").first();
  if (await more.count()) await more.fill("They ask for the deposit by UPI before showing the scooter.");
  await shot(divya, "w11-60-report-fraud", "Report: this may be a fraud", { maxScreens: 3 });
  await note(divya, "w11-60");
  await divya.getByRole("button", { name: "Send report" }).click();
  await divya.getByRole("heading", { name: "Thank you" }).waitFor({ timeout: 15000 });
  await shot(divya, "w11-61-report-fraud-sent", "After sending a fraud report");
  await note(divya, "w11-61");
});

await part(8, arjun, async () => {
  await staffPage(arjun, "/admin/reports");
  await arjun.getByRole("heading", { name: "Reports" }).waitFor();
  await shot(arjun, "w11-62-reports-needs-you", "Reports: a possible fraud needs staff at once");
  await arjun.getByRole("main").getByRole("table").getByRole("link").first().click();
  await arjun.getByRole("heading", { name: "Your decision" }).waitFor({ timeout: 15000 });
  await shot(arjun, "w11-63-fraud-case", "The fraud report for staff", { maxScreens: 3 });
  await arjun.getByRole("radio", { name: "Nothing is wrong" }).check();
  await arjun.getByLabel(/Note for staff/).fill("Called the shop: the deposit is taken at the counter, as its page says.");
  await arjun.getByRole("button", { name: "Close the report" }).click();
  await arjun.waitForTimeout(2500);
  await shot(arjun, "w11-64-fraud-case-closed", "The report closed by staff", { maxScreens: 3 });
});

// Last, as nobody goes on from these sign-ins.
await part(9, ravi, async () => {
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  await signOut(ravi);
  await ravi.getByRole("link", { name: "Sign in to manage your business" }).waitFor();
  await shot(ravi, "w11-70-owner-signed-out", "An owner signed out: nothing of the business is left");
});

await part(10, arjun, async () => {
  await staffPage(arjun, "/admin/grievances");
  await arjun.getByRole("heading", { name: "Grievances" }).waitFor();
  await signOut(arjun);
  await arjun.getByRole("main").getByRole("link", { name: "Sign in" }).waitFor();
  await shot(arjun, "w11-71-staff-signed-out", "A staff member signed out: nothing of the list is left");
});

async function signOut(page) {
  await page.getByRole("button", { name: "Account" }).click();
  await page.getByRole("button", { name: "Sign out", exact: true }).click();
}

await done();
