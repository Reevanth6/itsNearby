// Journey W-08: the rest of the staff console (run after 07). Reports of wrong information, grievances, a
// verified business's new name and website, finding and suspending a business, finding and locking a person, and the
// searches that found nothing.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, done, note, open, openAs, part, shot, signIn } from "./lib.mjs";
import { freshAuthenticatorCode, staffPage } from "./staff.mjs";

const arjun = await open("arjun");
const take = (id, text, options) => shot(arjun, `w08-${id}`, text, options);

await part(1, arjun, async () => {
  // Every queue as it stands.
  for (const [id, address, text] of [
    ["01-console-home", "/admin", "The staff console's home"],
    ["02-reports-queue", "/admin/reports", "Reports of wrong information and possible fraud"],
    ["03-grievances-queue", "/admin/grievances", "Grievances"],
    ["04-names-queue", "/admin/business-renames", "Names to check"],
    ["09-websites-queue", "/admin/business-websites", "Websites to check"],
    ["05-branches-queue", "/admin/branches", "Branches to check, with nothing waiting"],
    ["06-businesses", "/admin/businesses", "Find a business"],
    ["07-people", "/admin/users", "Find a person"],
    ["08-searches", "/admin/zero-results", "Searches that found nothing"],
  ]) {
    await staffPage(arjun, address);
    await arjun.getByRole("heading", { level: 1 }).waitFor();
    await arjun.waitForTimeout(700);
    await take(id, text, { maxScreens: 3 });
    await note(arjun, `w08-${id}`);
  }
});

await part(2, arjun, async () => {
  // A grievance.
  await staffPage(arjun, "/admin/grievances");
  await arjun.getByRole("link", { name: /GRV-/ }).first().click();
  await arjun.waitForURL(/\/admin\/grievances\/.+/);
  await arjun.getByRole("heading", { level: 1 }).waitFor();
  await arjun.waitForTimeout(800);
  await note(arjun, "w08-grievance-case");
  await take("10-grievance-case", "A grievance ticket", { maxScreens: 3.4 });
});

await part(3, arjun, async () => {
  // A new name.
  await staffPage(arjun, "/admin/business-renames");
  await arjun.getByRole("link", { name: /Sri Balaji Electricals & Lights/ }).click();
  await arjun.waitForURL(/\/admin\/business-renames\/.+/);
  await arjun.getByRole("heading", { level: 1 }).waitFor();
  await arjun.waitForTimeout(800);
  await note(arjun, "w08-rename-case");
  await take("20-rename-case", "A new name to check", { maxScreens: 3 });
});

await part(4, arjun, async () => {
  // Find a business.
  await staffPage(arjun, "/admin/businesses");
  await arjun.getByLabel("Business name or id").fill("City Bike");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.waitForTimeout(1500);
  await note(arjun, "w08-business-found");
  await take("30-business-found", "Find a business: the matches", { maxScreens: 3 });
  await arjun.getByRole("link", { name: /City Bike Rentals/ }).first().click();
  await arjun.waitForURL(/\/admin\/businesses\/.+/);
  await arjun.getByRole("heading", { level: 1 }).waitFor();
  await arjun.waitForTimeout(800);
  await note(arjun, "w08-business-page");
  await take("31-business-page", "A business for staff", { maxScreens: 4 });
});

await part(5, arjun, async () => {
  // Find a person.
  await staffPage(arjun, "/admin/users");
  await arjun.getByLabel("Mobile number").fill(PEOPLE.imran.phone);
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.waitForTimeout(1500);
  await note(arjun, "w08-person-found");
  await take("40-person-found", "Find a person by the whole mobile number", { maxScreens: 3 });
  const link = arjun.getByRole("main").getByRole("link").filter({ hasNotText: "Find a business" }).first();
  await link.click();
  await arjun.waitForURL(/\/admin\/users\/.+/);
  await arjun.getByRole("heading", { level: 1 }).waitFor();
  await arjun.waitForTimeout(800);
  await note(arjun, "w08-person-page");
  await take("41-person-page", "A person for staff", { maxScreens: 4 });
});

await part(6, arjun, async () => {
  // Reports that are with the shop.
  await staffPage(arjun, "/admin/reports");
  await arjun.getByRole("button", { name: /With the shop/ }).click();
  await arjun.waitForTimeout(1000);
  await note(arjun, "w08-reports-with-shop");
  await take("50-reports-with-shop", "Reports the shop was asked to check", { maxScreens: 3 });
  const item = arjun.getByRole("main").getByRole("link").first();
  if (await item.count()) {
    await item.click();
    await arjun.waitForURL(/\/admin\/reports\/.+/);
    await arjun.getByText("Price confirmed by the shop").waitFor({ timeout: 15000 });
    await arjun.waitForTimeout(800);
    await note(arjun, "w08-report-case");
    await take("51-report-case", "A report for staff", { maxScreens: 3.4 });
  }
});

await part(7, arjun, async () => {
  // The grievance: take, acknowledge, resolve.
  await staffPage(arjun, "/admin/grievances");
  await arjun.getByRole("link", { name: /GRV-/ }).first().click();
  await arjun.getByRole("heading", { level: 1 }).waitFor();
  const takeTicket = arjun.getByRole("button", { name: "Take ticket" });
  if (await takeTicket.count()) await takeTicket.click();
  await arjun.waitForTimeout(800);
  const acknowledge = arjun.getByRole("button", { name: "Acknowledge" });
  if (await acknowledge.count()) await acknowledge.click();
  await arjun.waitForTimeout(1200);
  await take("11-grievance-acknowledged", "The ticket taken and acknowledged", { maxScreens: 3.4 });
  const form = arjun.getByRole("form", { name: "Decision" });
  await form.getByLabel("Reason").selectOption({ label: "Resolved another way" });
  await form.getByLabel("Note to the complainant").fill("Thank you. Sign-in on phones was fixed on 27 December. Please try again.");
  await take("12-grievance-decision", "The decision: outcome, reason and a note to the complainant", { maxScreens: 3.4 });
  await form.getByRole("button", { name: "Save the decision" }).click();
  await arjun.waitForTimeout(1500);
  await note(arjun, "w08-grievance-done");
  await take("13-grievance-resolved", "The ticket resolved", { maxScreens: 3.4 });
});

await part(8, arjun, async () => {
  // The new name: approve.
  await staffPage(arjun, "/admin/business-renames");
  await arjun.getByRole("link", { name: /Sri Balaji Electricals & Lights/ }).click();
  await arjun.getByRole("radio", { name: "Approve the new name" }).check();
  const reason = arjun.getByRole("combobox", { name: "Reason", exact: true });
  console.log(`  rename reasons: ${(await reason.locator("option").allInnerTexts()).join(" | ")}`);
  await reason.selectOption({ index: 1 });
  await arjun.getByRole("button", { name: "Save decision" }).click();
  await arjun.waitForTimeout(800);
  await take("21-rename-confirm", "Approve the new name: Save decision, then Confirm", { maxScreens: 3 });
  const confirm = arjun.getByRole("button", { name: "Confirm" });
  if (await confirm.count()) await confirm.click();
  await arjun.waitForTimeout(1500);
  await note(arjun, "w08-rename-done");
  await take("22-rename-approved", "The new name approved", { maxScreens: 3 });
});

await part(9, arjun, async () => {
  // The shop's website: look at it, and show it to customers.
  await staffPage(arjun, "/admin/business-websites");
  await arjun.getByRole("link", { name: /Sri Balaji Electricals/ }).click();
  await arjun.waitForURL(/\/admin\/business-websites\/.+/);
  await arjun.getByRole("radio", { name: "Show this website to customers" }).waitFor();
  await note(arjun, "w08-website-case");
  await take("60-website-case", "A website to check", { maxScreens: 3 });
  await arjun.getByRole("radio", { name: "Show this website to customers" }).check();
  await arjun.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ index: 1 });
  await arjun.getByRole("button", { name: "Save decision" }).click();
  await arjun.getByRole("button", { name: "Confirm" }).waitFor();
  await take("61-website-confirm", "Show the website: Save decision, then Confirm", { maxScreens: 3 });
  await arjun.getByRole("button", { name: "Confirm" }).click();
  await arjun.getByRole("heading", { name: "Decision saved" }).waitFor();
  await take("62-website-approved", "The website approved", { maxScreens: 3 });
});

const asha = await openAs("asha", PEOPLE.asha.phone, "/en");
await part(10, asha, async () => {
  // A customer's page of the shop, reached as in W-07: the product, then its shop.
  await asha.goto(`${SITE}/en/search?q=havells+fan`);
  await asha.getByRole("heading", { level: 3, name: /Havells Pacer/ }).getByRole("link").click();
  await asha.waitForURL(/\/o\//);
  await asha.getByRole("link", { name: /Sri Balaji Electricals/ }).first().click();
  await asha.waitForURL(/\/en\/b\/[^/]+$/);
  await asha.getByRole("link", { name: /^Website/ }).waitFor();
  await shot(asha, "w08-63-website-for-customers", "The shop's page with its website, signed in", { maxScreens: 3 });
  await note(asha, "w08-website-for-customers");
});

await part(11, arjun, async () => {
  // Suspend a business: a reason, a note for staff and a fresh authenticator code.
  await staffPage(arjun, "/admin/businesses");
  await arjun.getByLabel("Business name or id").fill("City Bike");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.getByRole("link", { name: /City Bike Rentals/ }).first().click();
  await arjun.getByRole("button", { name: "Suspend this business" }).click();
  const form = arjun.getByRole("region", { name: "Suspend this business" });
  await form.getByRole("button", { name: "Suspend", exact: true }).click();
  await arjun.waitForTimeout(600);
  await take("32-suspend-empty", "Suspend with nothing filled in", { maxScreens: 4 });
  await form.getByLabel("Reason").selectOption({ label: "Sells something we don't allow" });
  await form.getByLabel(/Note for other staff/).fill("Two reports say the scooters have no papers. Suspended while we check.");
  await form.getByLabel("Code from your authenticator app").fill(await freshAuthenticatorCode(arjun));
  await take("33-suspend-filled", "Suspend: reason, note and code", { maxScreens: 4 });
  await form.getByRole("button", { name: "Suspend", exact: true }).click();
  await arjun.waitForTimeout(2000);
  await note(arjun, "w08-suspended");
  await take("34-suspended", "The business suspended", { maxScreens: 4 });
});

await part(12, arjun, async () => {
  // Lock a person. A made-up account signs in once, so there is someone to lock.
  const troll = await open("troll", { fresh: true });
  await signIn(troll, "9999900041", "/en");
  await troll.context().close();
  await staffPage(arjun, "/admin/users");
  await arjun.getByLabel("Mobile number").fill("9999900041");
  await arjun.getByRole("button", { name: "Search", exact: true }).click();
  await arjun.getByRole("main").getByRole("link", { name: /\+91/ }).click();
  await arjun.getByRole("button", { name: "Lock this account" }).click();
  const form = arjun.getByRole("region", { name: "Lock this account" });
  await form.getByLabel("Reason").selectOption({ label: "Fraud" });
  await form.getByLabel(/Note for other staff/).fill("Made three false claims in a day.");
  await form.getByLabel("Code from your authenticator app").fill(await freshAuthenticatorCode(arjun));
  await take("42-lock-filled", "Lock this account: reason, note and code", { maxScreens: 4 });
  await form.getByRole("button", { name: "Lock", exact: true }).click();
  await arjun.waitForTimeout(2000);
  await note(arjun, "w08-locked");
  await take("43-locked", "The account locked", { maxScreens: 4 });
});

await done();
