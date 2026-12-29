// Journey W-01: a first-time visitor on a platform with no shops yet (run first, on an empty database).
// Home, choosing an area, categories, an empty search, the legal pages, a grievance, and a wrong address.
import { HOSUR, SITE, done, note, open, shot, steps } from "./lib.mjs";

const page = await open("visitor", { fresh: true, geolocation: null });

await steps(page, async () => {
  // 1. Home, nothing chosen.
  await page.goto(`${SITE}/`);
  await shot(page, "w01-01-home", "Home on the first visit: the area is guessed from the network");

  // 2. The area picker.
  await page.getByRole("button", { name: /Approximate area|Choose your area|location/i }).first().click();
  await shot(page, "w01-02-area-picker", "The area picker opens under the chip", { viewportOnly: true });
  await page.getByRole("searchbox", { name: "Search for an area" }).fill("Jaya");
  await page.getByRole("button", { name: "Jayanagar 4th Block" }).waitFor();
  await shot(page, "w01-03-area-matches", "Typing lists the matching areas", { viewportOnly: true });
  await page.getByRole("button", { name: "Jayanagar 4th Block" }).click();
  await shot(page, "w01-04-area-chosen", "The chosen area is on the chip");
  await note(page, "w01-04");

  // 3. Categories.
  await page.getByRole("link", { name: "Home services" }).click();
  await page.waitForURL(/categories\?cluster=/);
  await shot(page, "w01-05-cluster", "One group of categories");
  await page.goto(`${SITE}/en/categories`);
  await shot(page, "w01-06-all-categories", "All categories", { maxScreens: 3 });
  await note(page, "w01-06");
  await page.goto(`${SITE}/en/categories?cluster=HOME_SERVICES`);
  await note(page, "w01-05");
  await page.getByRole("link", { name: "Carpentry", exact: true }).first().click();
  // The page draws grey placeholders first: wait for the answer before the picture.
  await page.getByText(/No matches|No business in|\d+ results?/).first().waitFor({ timeout: 20000 });
  await shot(page, "w01-07-category-empty", "A category with no shops yet");
  await note(page, "w01-07");

  // 4. Search with nothing to find.
  await page.goto(`${SITE}/en`);
  const box = page.getByRole("combobox", { name: /Search a product/ });
  await box.fill("fan");
  await page.getByRole("listbox", { name: "Suggestions" }).waitFor();
  await shot(page, "w01-08-suggestions", "Suggestions while typing", { viewportOnly: true });
  await box.fill("havells fan");
  await page.getByRole("button", { name: "Search", exact: true }).click();
  await page.waitForURL(/\/search/);
  await page.getByText("Searching…").waitFor({ state: "detached", timeout: 15000 }).catch(() => {});
  await shot(page, "w01-09-no-results", "A search that finds nothing");
  await note(page, "w01-09");

  // 5. Legal pages, by the links at the foot of every page.
  const footer = page.getByRole("contentinfo");
  for (const [id, name, text] of [
    ["w01-10-privacy", "Privacy Notice", "The Privacy Notice"],
    ["w01-11-terms", "Terms of Use", "The Terms of Use"],
    ["w01-12-grievance-officer", "Grievance Officer", "The Grievance Officer's page"],
  ]) {
    await footer.getByRole("link", { name, exact: true }).click();
    await page.getByRole("heading", { level: 1, name, exact: true }).waitFor();
    await shot(page, id, text, { maxScreens: 3 });
    await note(page, id);
  }

  // 6. A grievance.
  await footer.getByRole("link", { name: "Raise or check a grievance" }).click();
  await page.getByRole("heading", { level: 1, name: "Raise or check a grievance" }).waitFor();
  await shot(page, "w01-13-grievance-form", "The grievance form", { maxScreens: 3 });
  const form = page.getByRole("form", { name: "Raise a grievance" });
  await form.getByRole("button", { name: "Send" }).click();
  await shot(page, "w01-14-grievance-errors", "Send with nothing filled in", { maxScreens: 3 });
  await form.getByLabel("What is it about?").selectOption({ label: "Something else" });
  await form.getByLabel("What happened?").fill("The Sign in button did nothing on my phone yesterday evening.");
  await form.getByLabel("Email").fill("visitor@example.com");
  await form.getByRole("button", { name: "Send" }).click();
  await page.getByText(/GRV-/).first().waitFor({ timeout: 15000 });
  await shot(page, "w01-15-grievance-sent", "The ticket number after sending", { maxScreens: 3 });
  await note(page, "w01-15");
  const ticket = (await page.locator("main").innerText()).match(/GRV-[A-Z0-9-]+/)[0];
  const check = page.getByRole("form", { name: "Check a ticket" });
  await check.getByLabel("Ticket number").fill(ticket);
  await check.getByLabel("Email or mobile number you gave").fill("visitor@example.com");
  await check.getByRole("button", { name: "Check" }).click();
  await page.waitForTimeout(1200);
  await shot(page, "w01-16-grievance-status", "Checking the ticket", { maxScreens: 3 });
  await note(page, "w01-16");

  // 7. A wrong address.
  await page.goto(`${SITE}/en/no-such-page`);
  await shot(page, "w01-17-not-found", "A page that doesn't exist");

  // 8. The business side, before signing in.
  await page.goto(`${SITE}/en`);
  await page.getByRole("link", { name: "For businesses" }).click();
  await page.waitForURL(/\/for-business$/);
  await shot(page, "w01-18-for-businesses", "\"For businesses\" as a visitor: what a listing is, and how to start", {
    maxScreens: 5,
  });
});

// 9. Someone in Hosur, a town outside Bengaluru.
const traveller = await open("traveller", { fresh: true, geolocation: HOSUR });

await steps(traveller, async () => {
  await traveller.goto(`${SITE}/en`);
  await traveller.getByRole("button", { name: /Approximate area|Choose your area/ }).first().click();
  await traveller.getByRole("button", { name: "Use current location" }).click();
  await traveller.getByText(/The nearest area we serve is/).waitFor({ timeout: 15000 });
  await shot(traveller, "w01-19-outside-bengaluru", "Outside Bengaluru: the nearest area that is served");
  await note(traveller, "w01-19");
  await traveller.getByRole("button", { name: /^Search near / }).click();
  await traveller.getByText(/The nearest area we serve is/).waitFor({ state: "detached" });
  await shot(traveller, "w01-20-nearest-served", "\"Search near …\" pressed: that area is on the chip");
});

await done();
