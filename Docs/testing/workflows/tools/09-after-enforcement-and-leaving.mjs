// Journey W-09: the other side of staff's actions, and leaving (run after 08). A suspended owner's pages, the
// suspended shop for a customer, a locked person at sign-in, an owner answering a report, staff undoing both
// actions, and a customer deleting her account.
import fs from "node:fs";
import path from "node:path";
import { PEOPLE, SHOPS } from "./cast.mjs";
import { OUT, SITE, askForCode, codeFor, done, giveCode, note, open, openAs, part, shot, signIn } from "./lib.mjs";
import { freshAuthenticatorCode, staffPage } from "./staff.mjs";

const imran = await openAs("imran", PEOPLE.imran.phone, "/provider");
await part(1, imran, async () => {
  // The suspended owner.
  await imran.getByRole("heading", { level: 1 }).waitFor();
  await imran.waitForTimeout(800);
  await shot(imran, "w09-01-suspended-overview", "A suspended business for its owner", { maxScreens: 3 });
  await note(imran, "w09-suspended-overview");
  await imran.getByRole("link", { name: "Branches" }).click();
  await imran.getByRole("link", { name: "JP Nagar" }).first().click();
  await imran.getByRole("heading", { name: "JP Nagar" }).waitFor();
  await imran.waitForTimeout(800);
  await shot(imran, "w09-02-suspended-branch", "The branch's page while suspended", { maxScreens: 5 });
  await note(imran, "w09-suspended-branch");
  await imran.getByRole("link", { name: "Products and services" }).click();
  await imran.getByRole("heading", { name: /Products and services/ }).waitFor();
  await imran.waitForTimeout(800);
  await shot(imran, "w09-03-suspended-catalog", "Products and services while suspended", { maxScreens: 3 });
});

const guest = await open("guest", { fresh: true });
await part(2, guest, async () => {
  // The suspended shop for a customer: gone from search, and its page says so.
  await guest.goto(`${SITE}/en`);
  await guest.getByRole("button", { name: /Approximate area|search location/ }).first().click();
  await guest.getByRole("button", { name: "Use current location" }).click();
  await guest.getByRole("button", { name: /Current location/ }).waitFor({ timeout: 15000 });
  await guest.getByRole("combobox", { name: /Search a product/ }).fill("scooter on rent");
  await guest.getByRole("button", { name: "Search", exact: true }).click();
  await guest.waitForURL(/\/search/);
  await guest.getByText(/\d+ results?|No matches|No business in/).first().waitFor({ timeout: 20000 });
  await shot(guest, "w09-10-search-after-suspension", "The suspended shop is gone from search", { maxScreens: 2.6 });
  // The shop's own address, as W-07 opened it (from the manifest of that run).
  const lines = fs.readFileSync(path.join(OUT, "manifest.jsonl"), "utf8").trim().split("\n").map((line) => JSON.parse(line));
  const page = lines.filter((line) => line.id === "w07-31-rental-page").at(-1);
  await guest.goto(`${SITE}${page.url}`);
  await guest.waitForLoadState("networkidle");
  await shot(guest, "w09-11-suspended-shop-page", "The suspended shop's page for a customer");
  await note(guest, "w09-suspended-page", "body");
});

const troll = await open("troll", { fresh: true });
await part(3, troll, async () => {
  // A locked person tries to sign in.
  await troll.goto(`${SITE}/en/signin`);
  await askForCode(troll, "9999900041").catch(() => {});
  await troll.waitForTimeout(800);
  await note(troll, "w09-locked-1", "body");
  await shot(troll, "w09-20-locked-sign-in", "A locked person asks for a code", { viewportOnly: true });
  const code = troll.getByLabel("6-digit code");
  if (await code.count()) {
    await code.fill(await codeFor("9999900041"));
    await troll.getByRole("button", { name: "Verify and sign in" }).click();
    await troll.waitForTimeout(1500);
    await note(troll, "w09-locked-2", "body");
    await shot(troll, "w09-21-locked-refused", "A locked person gives the right code", { viewportOnly: true });
  }
});

const ravi = await openAs("ravi", PEOPLE.ravi.phone, "/provider");
await part(4, ravi, async () => {
  // The owner is asked about a report.
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  await ravi.waitForTimeout(1000);
  await note(ravi, "w09-owner-report");
  await shot(ravi, "w09-30-owner-report", "The owner's overview with a customer's report to answer", { maxScreens: 3.4 });
});

await part(5, ravi, async () => {
  // The owner answers.
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("button", { name: "It is right" }).click();
  await ravi.waitForTimeout(1500);
  await note(ravi, "w09-owner-answered");
  await shot(ravi, "w09-31-owner-answered", "\"It is right\" pressed", { maxScreens: 3.4 });
});

const arjun = await open("arjun");
await part(6, arjun, async () => {
  // Staff see the answer, lift the suspension and unlock the account.
  await staffPage(arjun, "/admin/reports");
  await arjun.waitForTimeout(800);
  await shot(arjun, "w09-40-reports-after-answer", "Reports after the shop answered", { maxScreens: 3 });
  await note(arjun, "w09-reports-after");
  await staffPage(arjun, "/admin/businesses");
  await arjun.getByLabel("Business name or id").fill("City Bike");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.getByRole("link", { name: /City Bike Rentals/ }).first().click();
  await arjun.getByRole("button", { name: "Lift the suspension" }).click();
  await arjun.waitForTimeout(700);
  await note(arjun, "w09-lift-form");
  await shot(arjun, "w09-41-lift-form", "Lift the suspension: what it asks", { maxScreens: 4 });
});

await part(7, arjun, async () => {
  // Lift the suspension; unlock the account.
  await staffPage(arjun, "/admin/reports");
  await arjun.getByRole("button", { name: "Closed" }).click();
  await arjun.waitForTimeout(1000);
  await shot(arjun, "w09-42-reports-closed", "Closed reports: how each ended", { maxScreens: 3 });
  await staffPage(arjun, "/admin/businesses");
  await arjun.getByLabel("Business name or id").fill("City Bike");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.getByRole("link", { name: /City Bike Rentals/ }).first().click();
  await arjun.getByRole("button", { name: "Lift the suspension" }).click();
  const lift = arjun.getByRole("region", { name: "Lift the suspension" });
  await lift.getByLabel("Reason").selectOption({ label: "The problem is solved" });
  await lift.getByLabel(/Note for other staff/).fill("The owner showed the registration papers of every scooter.");
  await lift.getByLabel("Code from your authenticator app").fill(await freshAuthenticatorCode(arjun));
  await lift.getByRole("button", { name: "Lift the suspension" }).click();
  await arjun.waitForTimeout(2000);
  await shot(arjun, "w09-43-suspension-lifted", "The suspension lifted: the business is as it was", { maxScreens: 4 });
  await staffPage(arjun, "/admin/users");
  await arjun.getByLabel("Mobile number").fill("9999900041");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.getByRole("main").getByRole("link", { name: /\+91/ }).click();
  await arjun.getByRole("button", { name: "Unlock this account" }).click();
  await arjun.waitForTimeout(600);
  const unlock = arjun.getByRole("region", { name: /Unlock/ });
  await unlock.getByLabel("Reason").selectOption({ index: 1 });
  await unlock.getByLabel(/Note for other staff/).fill("The person explained the claims; they were for family shops.");
  await unlock.getByLabel("Code from your authenticator app").fill(await freshAuthenticatorCode(arjun));
  await shot(arjun, "w09-44-unlock-form", "Unlock this account: reason, note and code", { maxScreens: 4 });
  await unlock.getByRole("button", { name: /^Unlock/ }).click();
  await arjun.waitForTimeout(2000);
  await shot(arjun, "w09-45-unlocked", "The account unlocked", { maxScreens: 4 });
});

const asha = await openAs("asha", PEOPLE.asha.phone, "/en/account");
await part(8, asha, async () => {
  // Deleting the account.
  await asha.getByRole("heading", { name: "Your data", exact: true }).waitFor();
  await asha.locator("details", { hasText: "What stays, and for how long" }).locator("summary").click();
  await asha.waitForTimeout(400);
  await shot(asha, "w09-50-delete-what-stays", "Delete your account: what goes, and what stays for how long", { maxScreens: 3.4 });
  await asha.getByRole("button", { name: "Delete my account" }).click();
  await asha.waitForTimeout(1200);
  await note(asha, "w09-delete-1", "body");
  await shot(asha, "w09-51-delete-confirm", "Delete my account asks to confirm", { viewportOnly: true });
});

await part(9, asha, async () => {
  // The code, and the last page.
  if (!asha.url().includes("/account")) await asha.goto(`${SITE}/en/account`);
  if ((await asha.getByRole("dialog").count()) === 0) await asha.getByRole("button", { name: "Delete my account" }).click();
  await asha.getByRole("button", { name: "Send me a code to delete it" }).click();
  await asha.getByLabel("6-digit code").waitFor();
  await shot(asha, "w09-52-delete-code", "A fresh code deletes the account", { viewportOnly: true });
  await note(asha, "w09-delete-2", "body");
  await asha.waitForTimeout(800);
  await asha.getByLabel("6-digit code").fill(await codeFor(PEOPLE.asha.phone));
  await asha.getByRole("dialog").getByRole("button").filter({ hasText: /Delete/ }).click();
  await asha.waitForURL(/\/account\/deleted/, { timeout: 20000 });
  await shot(asha, "w09-53-deleted", "The account is deleted");
});

await done();
