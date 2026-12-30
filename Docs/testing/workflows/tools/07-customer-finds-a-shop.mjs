// Journey W-07: a customer finds a shop (run after 06). Asha sets her location, searches, filters, opens a
// product, a shop, a home-visit service, a rental and a PG, signs in to call, reports wrong information,
// and looks at her account.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, askForCode, atPhoneWidth, codeFor, done, giveCode, note, open, part, shot } from "./lib.mjs";

const resumed = process.argv.some((argument) => argument.startsWith("--from="));
const asha = await open("asha", { fresh: !resumed });
const take = (id, text, options) => shot(asha, `w07-${id}`, text, options);

async function search(text) {
  const box = asha.getByRole("combobox", { name: /Search a product/ });
  await box.fill(text);
  await asha.getByRole("button", { name: "Search", exact: true }).click();
  await asha.waitForURL(/\/search/);
  await asha.getByText("Searching…").waitFor({ state: "detached", timeout: 15000 }).catch(() => {});
  // A busy machine refuses a search (503): the page says so. Photograph that once, then try again.
  for (let attempt = 0; attempt < 5; attempt++) {
    const busy = asha.getByRole("button", { name: "Try again" });
    if ((await busy.count()) === 0) break;
    if (!busyTaken) {
      busyTaken = true;
      await take("90-search-busy", "A search refused because the service is busy: Try again");
    }
    await asha.waitForTimeout(1500);
    await busy.click();
    await asha.getByText("Searching…").waitFor({ state: "detached", timeout: 15000 }).catch(() => {});
  }
  await asha.getByText(/\d+ results?|No matches|No business in/).first().waitFor({ timeout: 15000 }).catch(() => {});
}
let busyTaken = false;

// A shop's page is kept for five minutes (DEC-041). Script 06 opened Ravi's before the products were there, so the
// kept page can still say that there are none: load it again until it has them.
async function untilProductsAreListed() {
  const none = asha.getByText("No products or services listed yet.");
  for (let attempt = 0; attempt < 40 && (await none.count()) > 0; attempt++) {
    await asha.waitForTimeout(10_000);
    await asha.reload();
    await asha.getByRole("heading", { level: 1 }).waitFor();
  }
  if ((await none.count()) > 0) throw new Error("The shop's page still lists no products after six minutes.");
}

await part(1, asha, async () => {
  // Location from the phone, then a search.
  await asha.goto(`${SITE}/en`);
  await asha.getByRole("button", { name: /Approximate area|search location/ }).first().click();
  await asha.getByRole("button", { name: "Use current location" }).click();
  await asha.getByRole("button", { name: /Current location/ }).waitFor({ timeout: 15000 });
  await take("01-home-located", "Home after \"Use current location\"");
  await asha.getByRole("combobox", { name: /Search a product/ }).fill("hav");
  await asha.getByRole("listbox", { name: "Suggestions" }).waitFor();
  await take("02-suggestions", "Suggestions: categories, products and places", { viewportOnly: true });
  await search("havells fan");
  await take("03-results", "Results: a product a shop confirmed, with price, stock, distance and badges", { maxScreens: 2.6 });
  await note(asha, "w07-results");
});

await part(2, asha, async () => {
  // Filters and sorting.
  if (!asha.url().includes("/search")) { await asha.goto(`${SITE}/en`); await search("havells fan"); }
  await atPhoneWidth(asha, async () => {
    await asha.getByRole("button", { name: "Filters" }).click();
    await asha.waitForTimeout(500);
    await take("04-filters-phone", "On a phone, Filters opens as a sheet", { only: "phone", viewportOnly: true });
    await note(asha, "w07-filters-phone", "body");
    const close = asha.getByRole("button", { name: /Show results|Close/ }).first();
    await close.click();
  });
  const filters = asha.getByRole("complementary", { name: "Filters" });
  await filters.getByRole("radio", { name: "20 km" }).check();
  await filters.getByRole("checkbox", { name: "Verified businesses only" }).check();
  await filters.getByRole("checkbox", { name: "Fixed price" }).check();
  await filters.getByRole("button", { name: "Show results" }).click();
  await asha.waitForTimeout(1500);
  await take("05-filters-applied", "Filters applied: 20 km, verified only, fixed price", { maxScreens: 2.6 });
  await note(asha, "w07-filtered");
  await search("fan");
  await take("06-results-category-word", "A general word: \"fan\"", { maxScreens: 2.6 });
});

await part(3, asha, async () => {
  // A place among the typed words is named under the box before the search.
  await asha.goto(`${SITE}/en`);
  await asha.getByRole("combobox", { name: /Search a product/ }).fill("wire in jayanagar");
  await asha.getByRole("button", { name: "Use my location instead" }).waitFor({ timeout: 15000 });
  await take("07-typed-place", "While typing: the place the search would start from", { viewportOnly: true });
  // Other kinds of results.
  await asha.goto(`${SITE}/en`);
  await search("plumber");
  await take("10-results-service", "A home-visit service: \"Serves your area\", no address and no distance", { maxScreens: 2.6 });
  await search("scooter on rent");
  await take("11-results-rental", "Something on rent: rent per day, available now, what to bring", { maxScreens: 2.6 });
  await search("house for rent");
  await take("12-results-house", "A house search: PGs are shown, and a line says single houses aren't listed", { maxScreens: 2.6 });
  await search("wire in jayanagar");
  await take("13-results-place-in-query", "A place in the search: \"Near Jayanagar, from your search\"", { maxScreens: 2.6 });
  await search("xyzzy gadget");
  await take("14-results-none", "Nothing found within 50 km");
  await search("best electrical shop");
  await asha.getByText("Showing results for “electrical shop”").waitFor({ timeout: 15000 });
  await take("15-results-other-words", "Nothing found for the typed words: other words were searched, and the page says so", { maxScreens: 2.6 });
  await search("electrical shop");
  await take("16-results-shop", "A search for a shop: the shop itself, not its products", { maxScreens: 2.6 });
});

await part(4, asha, async () => {
  // A product's page, then the shop's page.
  await asha.goto(`${SITE}/en`);
  await search("havells fan");
  await asha.getByRole("link", { name: "Havells Pacer ceiling fan 1200 mm" }).first().click();
  await asha.getByRole("heading", { name: "Havells Pacer ceiling fan 1200 mm" }).waitFor();
  await take("20-product-page", "A product's page: price, stock, who sells it, Sign in to call", { maxScreens: 2.6 });
  await asha.getByRole("link", { name: /Sri Balaji Electricals/ }).first().click();
  await asha.getByRole("heading", { name: SHOPS.ravi.name }).waitFor();
  await untilProductsAreListed();
  await take("21-shop-page", "A shop's page as a guest: status, contact, address, products, hours", { maxScreens: 3 });
  await note(asha, "w07-shop");
  // Only a narrow window folds the week away behind "Show all days".
  await atPhoneWidth(asha, async () => {
    await asha.getByRole("button", { name: "Show all days" }).click();
    await asha.waitForTimeout(300);
    await take("22-shop-hours-open", "On a phone, \"Show all days\" opens the week", { maxScreens: 3.4, only: "phone" });
  });
  const all = asha.getByRole("link", { name: /See all/ });
  if (await all.count()) {
    await all.first().click();
    await asha.waitForLoadState("networkidle");
    await take("23-shop-all-products", "All the shop's products and services", { maxScreens: 3 });
    await asha.goBack();
  }
});

await part(5, asha, async () => {
  // The three other kinds of shop page.
  for (const [id, query, name, text] of [
    ["30-service-page", "plumber", /Meena Home Plumbing/, "A home-visit business: the areas served, never an address"],
    ["31-rental-page", "scooter on rent", /City Bike Rentals/, "A rental shop's page"],
    ["32-pg-page", "pg", /Green Nest PG/, "A PG's page: rooms, who can stay, \"Call for the address\""],
  ]) {
    await asha.goto(`${SITE}/en`);
    await search(query);
    await asha.getByRole("heading", { name: "Businesses and services" }).waitFor();
    await asha.getByRole("heading", { level: 3, name }).getByRole("link").last().click();
    await asha.waitForURL(/\/en\/b\/[^/]+$/, { timeout: 20000 });
    await asha.getByRole("heading", { level: 1 }).waitFor();
    await take(id, text, { maxScreens: 3 });
  }
  await note(asha, "w07-pg");
  await asha.getByRole("link", { name: "Double sharing room with food" }).first().click();
  await asha.waitForURL(/\/o\//, { timeout: 20000 });
  await asha.getByRole("heading", { level: 1 }).waitFor();
  await take("33-room-page", "A room type's page", { maxScreens: 3 });
});

await part(6, asha, async () => {
  // Sign in to call, over the shop's page.
  await asha.goto(`${SITE}/en`);
  await search("havells fan");
  await asha.getByRole("link", { name: /Sign in to call Sri Balaji/ }).first().click();
  await asha.getByLabel("Mobile number").waitFor();
  await take("40-sign-in-to-call", "\"Sign in to call\" opens sign-in over the results", { viewportOnly: true });
  await note(asha, "w07-signin-sheet", "body");
  await asha.getByLabel("Mobile number").fill(PEOPLE.asha.phone);
  await asha.getByRole("checkbox", { name: /Terms of Use/ }).check();
  await asha.getByRole("button", { name: "Send code" }).click();
  await asha.waitForTimeout(600);
  await take("41-sign-in-under-18", "Without the 18+ tick no code is sent", { viewportOnly: true });
  await askForCode(asha, PEOPLE.asha.phone);
  await take("42-sign-in-code", "The code step, still over the results", { viewportOnly: true });
  await giveCode(asha, PEOPLE.asha.phone);
  await asha.getByRole("button", { name: "Account" }).waitFor({ timeout: 15000 });
  await asha.waitForTimeout(1200);
  await take("43-signed-in-results", "Signed in: the same results, now with Call and Directions", { maxScreens: 2.6 });
  await note(asha, "w07-signed-results");
});

await part(7, asha, async () => {
  // Signed in: the shop's number, and the two report forms.
  await asha.goto(`${SITE}/en`);
  await search("havells fan");
  await asha.getByRole("heading", { level: 3, name: /Havells Pacer/ }).getByRole("link").click();
  await asha.waitForURL(/\/o\//);
  await asha.getByRole("link", { name: /Sri Balaji Electricals/ }).first().click();
  await asha.waitForURL(/\/en\/b\/[^/]+$/);
  await asha.getByRole("heading", { level: 1 }).waitFor();
  await take("50-shop-signed-in", "The shop's page signed in: Call with the number, WhatsApp, Directions", { maxScreens: 3 });
  await asha.getByRole("link", { name: "Report wrong info" }).click();
  await asha.waitForURL(/\/report/);
  await asha.getByRole("heading", { level: 1 }).waitFor();
  await take("51-report-shop-form", "Report wrong info about a shop: what can be wrong", { maxScreens: 3 });
  await asha.getByRole("link", { name: "Cancel" }).click();
  await asha.waitForURL(/\/en\/b\/[^/]+$/);
});

await part(8, asha, async () => {
  // A report about an item's price, sent.
  await asha.goto(`${SITE}/en`);
  await search("havells fan");
  await asha.getByRole("heading", { level: 3, name: /Havells Pacer/ }).getByRole("link").click();
  await asha.waitForURL(/\/o\//);
  await asha.getByRole("link", { name: "Report wrong info" }).click();
  await asha.waitForURL(/\/report/);
  await asha.getByRole("button", { name: "Send report" }).click();
  await asha.waitForTimeout(600);
  await take("52-report-nothing-chosen", "Send report with nothing chosen", { maxScreens: 3 });
  await asha.getByRole("radio", { name: "The price" }).check();
  await asha.getByRole("textbox", { name: /What should it be/ }).fill("2299");
  await take("53-report-price", "A report about an item: the price, and what it should be", { maxScreens: 3 });
  await asha.getByRole("button", { name: "Send report" }).click();
  await asha.getByRole("heading", { name: "Thank you" }).waitFor({ timeout: 15000 });
  await take("54-report-sent", "After sending: the shop is asked first, and staff after 3 days", { maxScreens: 3 });
});

await part(9, asha, async () => {
  // The account.
  await asha.goto(`${SITE}/en`);
  await asha.getByRole("button", { name: "Account" }).click();
  await asha.waitForTimeout(500);
  await note(asha, "w07-account-menu", "body");
  await take("60-account-menu", "The Account menu", { viewportOnly: true });
  await asha.goto(`${SITE}/en/account`);
  await asha.getByRole("heading", { level: 1 }).waitFor();
  await asha.waitForTimeout(800);
  await note(asha, "w07-account");
  await take("61-account-page", "The account page", { maxScreens: 3.4 });
});

await part(10, asha, async () => {
  // Download my data: a fresh code first, then the file.
  await asha.goto(`${SITE}/en/account`);
  await asha.getByRole("button", { name: "Get my data" }).click();
  const dialog = asha.getByRole("dialog", { name: "Confirm it's you" });
  await dialog.waitFor();
  await take("62-data-confirm", "\"Get my data\" asks for a fresh code first", { viewportOnly: true });
  await asha.waitForTimeout(800);
  await dialog.getByLabel("6-digit code").fill(await codeFor(PEOPLE.asha.phone));
  await dialog.getByRole("button", { name: "Get my file" }).click();
  await asha.waitForTimeout(6000);
  await note(asha, "w07-data-2");
  await take("63-data-ready", "After the code: the file", { maxScreens: 3.4 });
});

await part(11, asha, async () => {
  // Back from a shop keeps the results; then sign out.
  await asha.goto(`${SITE}/en`);
  await asha.getByRole("region", { name: "Your recent searches" }).waitFor();
  await take("70-home-recent-searches", "Home signed in: recent searches");
  await search("fan");
  await asha.getByRole("heading", { level: 3, name: /Havells Pacer/ }).getByRole("link").click();
  await asha.waitForURL(/\/o\//);
  await asha.getByRole("button", { name: "Back to results" }).click();
  await asha.waitForURL(/\/search/);
  await take("71-back-to-results", "\"Back to results\" returns to the same list", { maxScreens: 2.6 });
  await asha.getByRole("button", { name: "Account" }).click();
  await asha.getByRole("button", { name: "Sign out", exact: true }).click();
  await asha.getByRole("link", { name: "Sign in" }).waitFor({ timeout: 15000 });
  await take("72-signed-out", "Signed out: a guest again, on the same page", { maxScreens: 2.6 });
});

await done();
