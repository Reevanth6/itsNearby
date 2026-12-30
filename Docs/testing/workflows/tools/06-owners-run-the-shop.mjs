// Journey W-06: the owners' daily work (run after 05). Ravi publishes his branch, sets the live status,
// adds and changes products, prints the QR standee and edits the business. Meena adds a home-visit branch
// and a service. Imran adds a rental. Lakshmi adds a PG and its rooms.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, done, note, open, openAs, part, shot } from "./lib.mjs";
import { staffPage } from "./staff.mjs";

const ravi = await openAs("ravi", PEOPLE.ravi.phone, "/provider");
const take = (id, text, options) => shot(ravi, `w06-${id}`, text, options);

/** The address of the owner's first branch, from the overview's links. */
async function branchOf(page) {
  await page.goto(`${SITE}/provider`);
  await page.getByRole("link", { name: "Branches" }).click();
  await page.getByRole("heading", { name: "Branches" }).waitFor();
  await page.getByRole("main").getByRole("link").filter({ hasNotText: "Add branch" }).first().click();
  await page.waitForURL(/\/branches\/[0-9a-f-]{36}$/);
  return new URL(page.url()).pathname;
}

let branch = "";

await part(1, ravi, async () => {
  // Publish the branch.
  await ravi.getByRole("link", { name: "Branches" }).click();
  await ravi.getByRole("heading", { name: "Branches" }).waitFor();
  await take("01-branches-draft", "Branches: one draft");
  branch = await branchOf(ravi);
  const publish = ravi.getByRole("region", { name: "Before you publish" });
  await publish.scrollIntoViewIfNeeded();
  await take("02-ready-to-publish", "The location was accepted: nothing left to fix", { maxScreens: 5 });
  await publish.getByRole("button", { name: "Publish branch" }).click();
  await ravi.waitForTimeout(2000);
  await take("03-published", "Published: customers can see the branch", { maxScreens: 5 });
  await note(ravi, "w06-published");
  // The customer's page of the branch opens in a tab of its own: Ravi's page stays as it is.
  const newTab = ravi.context().waitForEvent("page");
  await ravi.getByRole("link", { name: "View public listing" }).click();
  const listing = await newTab;
  listing.walk = ravi.walk;
  await listing.setViewportSize(ravi.viewportSize());
  await listing.getByRole("heading", { level: 1, name: SHOPS.ravi.name }).waitFor();
  await shot(listing, "w06-04-public-listing", "The customer's page of the branch, opened from the owner's");
  await listing.close();
});

await part(2, ravi, async () => {
  // Live status, from the overview and from its own page.
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  await take("10-overview-today", "The overview with a published branch: live status, attention, products", { maxScreens: 3 });
  await ravi.getByRole("button", { name: "Busy", exact: true }).click();
  await ravi.waitForTimeout(1500);
  await take("11-live-status-set", "Busy pressed: when it ends and how to clear it", { maxScreens: 3 });
  await note(ravi, "w06-live-set");
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}/status`);
  await ravi.getByRole("heading", { name: /Live status/ }).waitFor();
  await take("12-live-status-page", "The branch's Live status page");
  await ravi.getByRole("button", { name: "Available", exact: true }).click();
  await ravi.waitForTimeout(1500);
  await take("13-live-status-available", "Changed to Available");
  // "For how long" is closed until it is pressed: the lengths the owner can choose.
  await ravi.locator("summary").filter({ hasText: "For how long" }).click();
  await ravi.waitForTimeout(300);
  await take("14-live-status-durations", "\"For how long\" opened: the lengths to choose from");
});

await part(3, ravi, async () => {
  // The first product.
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}/catalog`);
  await ravi.getByRole("heading", { name: /Products and services/ }).waitFor();
  await take("20-catalog-empty", "Products and services: none yet");
  await ravi.getByRole("link", { name: "Add your first product or service" }).click();
  await ravi.getByRole("button", { name: "Choose Fans" }).waitFor();
  await take("21-offer-category", "Add a product or service: the category comes first");
  await ravi.getByRole("button", { name: "Choose Fans" }).click();
  await ravi.getByRole("radio", { name: "Fixed price" }).waitFor();
  await take("22-offer-form", "The form for a product: price, stock, name, description, brand and model", { maxScreens: 4 });
  await ravi.getByRole("button", { name: "Save and publish" }).click();
  await ravi.waitForTimeout(800);
  await take("23-offer-form-errors", "Save and publish with nothing filled in", { maxScreens: 4 });
  await ravi.getByRole("radio", { name: "Fixed price" }).check();
  await ravi.getByLabel("Price (₹) (Required)").fill("2499");
  await ravi.getByLabel("MRP (₹, optional)").fill("2890");
  await ravi.getByLabel("Stock now").selectOption({ label: "In stock" });
  await ravi.getByLabel("Name (Required)").fill("Havells Pacer ceiling fan 1200 mm");
  await ravi.getByLabel("Description (optional)").fill("3 blades, brown. 2-year warranty from Havells.");
  await ravi.getByLabel("Brand (optional)").fill("Havells");
  await ravi.getByLabel("Model (optional)").fill("Pacer 1200");
  await take("24-offer-form-filled", "A fixed-price product filled in", { maxScreens: 4.4 });
  await ravi.getByRole("button", { name: "Save and publish" }).click();
  await ravi.getByText(/is published\./).waitFor({ timeout: 20000 });
  await take("25-catalog-one", "Published: the list, with the price and stock each confirmed just now", { maxScreens: 3 });
});

await part(4, ravi, async () => {
  // A second item, saved as a draft, then published from the list.
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}/catalog`);
  await ravi.getByRole("table").waitFor();
  if ((await ravi.getByRole("link", { name: /Finolex/ }).count()) === 0) {
    await ravi.goto(`${SITE}${branch}/catalog/new`);
    await ravi.getByRole("button", { name: "Choose Cables & wires" }).click();
    await ravi.getByRole("radio", { name: "Starting price" }).check();
    await ravi.getByLabel("Starting from (₹) (Required)").fill("18");
    await ravi.getByLabel("Per (optional)").fill("metre");
    await ravi.getByLabel("Stock now").selectOption({ label: "Low stock" });
    await ravi.getByLabel("Name (Required)").fill("Finolex copper wire 1.5 sq mm");
    await ravi.getByLabel("Brand (optional)").fill("Finolex");
    await take("30-offer-starting-price", "A starting price with a unit: from ₹18 per metre", { maxScreens: 4.4 });
    await ravi.getByRole("button", { name: "Save as draft" }).click();
    await ravi.getByRole("table").waitFor({ timeout: 20000 });
    await take("31-catalog-with-draft", "The list with a draft: customers don't see it", { maxScreens: 3 });
  }
  const row = ravi.getByRole("row", { name: /Finolex/ });
  await row.locator("details.catalog-more summary").click();
  await ravi.waitForTimeout(400);
  await take("32-more-menu", "\"More\" on a row: where Publish for a draft is", { maxScreens: 3 });
  await row.getByRole("button", { name: "Publish" }).click();
  await ravi.waitForTimeout(1500);
  await take("33-draft-published", "The draft published from the list", { maxScreens: 3 });
  await note(ravi, "w06-catalog-two");
});

await part(5, ravi, async () => {
  // Day-to-day changes: stock, price, the filters, and the edit page.
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}/catalog`);
  await ravi.getByRole("table").waitFor();
  const fan = ravi.getByRole("row", { name: /Havells Pacer/ });
  await fan.getByRole("combobox").selectOption({ label: "Out of stock" });
  await fan.getByRole("button", { name: "Save stock" }).click();
  await ravi.waitForTimeout(1200);
  await take("40-stock-changed", "Stock changed from the list: Out of stock, confirmed now", { maxScreens: 3 });
  await ravi.locator("details", { hasText: "Filters" }).first().locator("summary").first().click();
  await ravi.waitForTimeout(400);
  await note(ravi, "w06-filters");
  await take("41-catalog-filters", "The list's filters", { maxScreens: 3 });
  await fan.getByRole("link", { name: "Change price" }).click();
  await ravi.getByRole("button", { name: /^Save/ }).first().waitFor({ timeout: 20000 });
  await note(ravi, "w06-offer-edit");
  await take("42-offer-edit", "The item's own page, opened at its price", { maxScreens: 4.4 });
});

await part(6, ravi, async () => {
  // The QR standee.
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}`);
  await ravi.getByRole("region", { name: "QR standee" }).scrollIntoViewIfNeeded();
  await note(ravi, "w06-branch-published-page");
  await ravi.goto(`${SITE}${branch}/standee`);
  await ravi.getByRole("heading", { name: /QR standee/ }).waitFor();
  await take("50-standee-a5", "The QR standee, A5 for the counter", { maxScreens: 2.6 });
  await ravi.getByRole("radio", { name: "A4, for the wall" }).check();
  await take("51-standee-a4", "The QR standee, A4 for the wall", { maxScreens: 2.6 });
});

await part(7, ravi, async () => {
  // The business: a new name and a website wait for staff; closing for a while.
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("link", { name: "Business profile" }).click();
  await ravi.getByRole("heading", { name: "Business profile" }).waitFor();
  await ravi.getByLabel("Business name").fill("Sri Balaji Electricals & Lights");
  await ravi.getByRole("button", { name: "Save", exact: true }).click();
  await ravi.waitForTimeout(1500);
  await take("60-rename-waiting", "A verified business's new name waits for staff", { maxScreens: 3 });
  await note(ravi, "w06-rename");
  await ravi.getByLabel("Website (starts with https://)").fill(SHOPS.ravi.website);
  await ravi.getByRole("button", { name: "Save", exact: true }).click();
  await ravi.getByRole("button", { name: "Take the link back" }).waitFor();
  await take("63-website-waiting", "The shop's website waits for staff", { maxScreens: 3 });
  await note(ravi, "w06-website");
  await ravi.getByRole("radio", { name: "Temporarily closed" }).check();
  await ravi.waitForTimeout(400);
  await note(ravi, "w06-temp-closed");
  await take("61-temporarily-closed", "\"Temporarily closed\" chosen, before saving", { maxScreens: 3 });
  await ravi.getByRole("radio", { name: "Permanently closed" }).check();
  await ravi.getByRole("button", { name: "Save business status" }).click();
  await ravi.waitForTimeout(700);
  await take("62-permanently-closed-confirm", "\"Permanently closed\" asks before it saves", { viewportOnly: true });
  await note(ravi, "w06-perm-closed", "body");
});

// The three other owners. Each stands somewhere else in south Bengaluru.
const PLACES = {
  meena: { latitude: 12.9186, longitude: 77.5935, accuracy: 15 },
  imran: { latitude: 12.9063, longitude: 77.5857, accuracy: 10 },
  lakshmi: { latitude: 12.9367, longitude: 77.5855, accuracy: 9 },
};

const meena = await openAs("meena", PEOPLE.meena.phone, "/provider", { geolocation: PLACES.meena });
await part(8, meena, async () => {
  // A branch that works at the customer's place: the address stays private.
  await meena.getByRole("link", { name: "Branches" }).click();
  await meena.getByRole("link", { name: "Add branch" }).click();
  await meena.getByLabel("Branch name", { exact: true }).fill("South Bengaluru");
  await meena.getByRole("radio", { name: "Service at the customer's place" }).check();
  await meena.getByLabel("House or flat number, building and street").fill("22, 3rd Cross, 9th Block");
  await meena.getByRole("searchbox", { name: "Search for an area" }).fill("Jayanagar 9th");
  await meena.getByRole("button", { name: "Jayanagar 9th Block" }).click();
  await meena.getByLabel("Pincode").fill("560069");
  await shot(meena, "w06-70-service-branch-form", "A home-visit branch: the address is private, customers see the areas served", { maxScreens: 3 });
  await meena.getByRole("button", { name: "Add branch" }).click();
  await meena.waitForURL(/\/branches\/[0-9a-f-]{36}$/, { timeout: 20000 });
  await meena.getByRole("heading", { name: "South Bengaluru" }).waitFor();
  await note(meena, "w06-service-branch");
  await shot(meena, "w06-71-service-branch-page", "The home-visit branch's page: areas served and the private address", { maxScreens: 5.5 });
});

await part(9, meena, async () => {
  // Areas served, a phone, publishing, and a service.
  if (!/\/branches\/[0-9a-f-]{36}$/.test(meena.url())) await branchOf(meena);
  const areas = meena.getByRole("region", { name: "Areas you serve" });
  await areas.getByLabel(/Distance around your locality/).fill("8");
  await areas.getByRole("button", { name: "Save" }).click();
  await areas.getByRole("status").filter({ hasText: /Saved/ }).waitFor({ timeout: 15000 });
  const contacts = meena.getByRole("region", { name: "Contacts" });
  await contacts.getByLabel("Phone number 1").fill(SHOPS.meena.phone);
  await contacts.getByRole("button", { name: "Save" }).click();
  await contacts.getByRole("status").filter({ hasText: "Saved" }).waitFor();
  await areas.scrollIntoViewIfNeeded();
  await shot(meena, "w06-72-service-areas-saved", "Areas served: the locality and 8 km around it", { maxScreens: 5.5 });
  await meena.getByRole("button", { name: "Publish branch" }).click();
  await meena.waitForTimeout(2000);
  await note(meena, "w06-service-published");
  await shot(meena, "w06-73-service-published", "After Publish on a home-visit branch", { maxScreens: 5.5 });
  const branchPath = new URL(meena.url()).pathname;
  await meena.goto(`${SITE}${branchPath}/catalog/new`);
  await meena.getByRole("button", { name: "Choose Plumbing" }).click();
  await meena.getByRole("radio", { name: "Starting price" }).waitFor();
  await note(meena, "w06-service-form");
  await shot(meena, "w06-74-service-form", "The form for a service", { maxScreens: 4.4 });
});

await part(10, meena, async () => {
  // The service itself.
  const branchPath = await branchOf(meena);
  await meena.goto(`${SITE}${branchPath}/catalog/new`);
  await meena.getByRole("button", { name: "Choose Plumbing" }).click();
  await meena.getByRole("radio", { name: "Starting price" }).check();
  await meena.getByLabel("Starting from (₹) (Required)").fill("300");
  await meena.getByLabel("Per (optional)").fill("visit");
  await meena.getByLabel("Name (Required)").fill("Tap and pipe leak repair");
  await meena.getByLabel("Description (optional)").fill("Leaking taps, pipes and flush tanks fixed at your home. Parts are extra.");
  await shot(meena, "w06-75-service-filled", "A service from ₹300 per visit", { maxScreens: 4.4 });
  await meena.getByRole("button", { name: "Save and publish" }).click();
  await meena.getByText(/is published\./).waitFor({ timeout: 20000 });
  await shot(meena, "w06-76-service-list", "The service in the list: no stock column for a service", { maxScreens: 3 });
  // Emergency service, with hours of its own beside the opening hours (BUG-039).
  await meena.goto(`${SITE}${branchPath}/hours`);
  await meena.getByRole("button", { name: "Add emergency hours" }).click();
  const emergency = meena.getByRole("region", { name: "Emergency hours" });
  await emergency.getByRole("group", { name: "Monday", exact: true }).getByRole("radio", { name: "Open 24 hours" }).check();
  await emergency.getByRole("button", { name: "Copy Monday to all days" }).click();
  await meena.getByRole("button", { name: "Save Emergency hours" }).click();
  await meena.getByRole("status").filter({ hasText: "Saved" }).first().waitFor();
  await emergency.scrollIntoViewIfNeeded();
  await shot(meena, "w06-77-emergency-hours", "Emergency hours of the plumber: every day, 24 hours", { maxScreens: 5 });
});

/** A shop branch at the owner's own place, with a phone: quiet, as Ravi's in W-04. Returns its address. */
async function quietShopBranch(page, name, street, area, pincode, phone) {
  await page.goto(`${SITE}/provider`);
  await page.getByRole("link", { name: "Branches" }).click();
  await page.getByRole("heading", { name: "Branches" }).waitFor();
  await page.waitForLoadState("networkidle");
  const existing = page.getByRole("main").getByRole("link", { name });
  if (await existing.count()) {
    await existing.first().click();
    await page.waitForURL(/\/branches\/[0-9a-f-]{36}$/);
    return new URL(page.url()).pathname;
  }
  await page.getByRole("link", { name: "Add branch" }).click();
  await page.getByLabel("Branch name", { exact: true }).fill(name);
  await page.getByLabel("Shop or door number, building and street").fill(street);
  await page.getByRole("searchbox", { name: "Search for an area" }).fill(area);
  await page.getByRole("button", { name: area, exact: true }).click();
  await page.getByLabel("Pincode").fill(pincode);
  await page.getByRole("button", { name: /I'm at this branch now/ }).click();
  await page.waitForTimeout(1500);
  await page.getByRole("button", { name: "Add branch" }).click();
  await page.waitForURL(/\/branches\/[0-9a-f-]{36}$/, { timeout: 20000 });
  const contacts = page.getByRole("region", { name: "Contacts" });
  await contacts.getByLabel("Phone number 1").fill(phone);
  await contacts.getByRole("button", { name: "Save" }).click();
  await contacts.getByRole("status").filter({ hasText: "Saved" }).waitFor();
  return new URL(page.url()).pathname;
}

const imran = await openAs("imran", PEOPLE.imran.phone, "/provider", { geolocation: PLACES.imran });
let rental = "";

await part(11, imran, async () => {
  // The rental shop's branch, and staff accept its location (as in W-05, quietly).
  rental = await quietShopBranch(imran, "JP Nagar", "45, 15th Cross, 2nd Phase", "JP Nagar 2nd Phase", "560078", SHOPS.imran.phone);
  const kavya = await open("kavya");
  await staffPage(kavya, "/admin/branches");
  const waiting = kavya.getByRole("link", { name: "JP Nagar" });
  if (await waiting.count()) {
    await waiting.first().click();
    await kavya.getByRole("radio", { name: "Accept the location" }).check();
    await kavya.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ label: "The location is right" });
    await kavya.getByRole("button", { name: "Save decision" }).click();
    await kavya.getByRole("button", { name: "Confirm" }).click();
    await kavya.waitForTimeout(1500);
  }
  // Open all day, every day: one shop that is open whenever the walkthrough runs.
  await imran.goto(`${SITE}${rental}/hours`);
  await imran.getByRole("group", { name: "Monday", exact: true }).getByRole("radio", { name: "Open 24 hours" }).check();
  await imran.getByRole("button", { name: "Copy Monday to all days" }).click();
  const save = imran.getByRole("button", { name: "Save Opening hours" });
  if (await save.isEnabled()) await save.click();
  await imran.waitForTimeout(1200);
  await imran.goto(`${SITE}${rental}`);
  const publish = imran.getByRole("button", { name: "Publish branch" });
  await publish.waitFor();
  await publish.click();
  await imran.getByText("Now: Published").waitFor({ timeout: 15000 });
});

await part(12, imran, async () => {
  // Something on rent.
  rental ||= await quietShopBranch(imran, "JP Nagar");
  await imran.goto(`${SITE}${rental}/catalog/new`);
  await imran.getByRole("button", { name: "Choose Self-drive rentals" }).click();
  await imran.getByRole("radio", { name: "Day", exact: true }).waitFor();
  await shot(imran, "w06-80-rental-form", "The form for something on rent: rent per period, shortest rental, deposit, what to bring", { maxScreens: 4.6 });
  await imran.getByLabel("Name (Required)").fill("Honda Activa 6G scooter");
  await imran.getByRole("radio", { name: "Day", exact: true }).check();
  await imran.getByLabel("Rent (₹) (Required)").fill("450");
  await imran.getByLabel("Shortest rental (optional)").fill("1");
  await imran.getByLabel("Counted in").selectOption({ label: "Days" });
  await imran.getByLabel("Deposit (optional)").fill("2000");
  await imran.getByRole("checkbox", { name: "Driving licence" }).check();
  await imran.getByRole("checkbox", { name: /ID proof/ }).check();
  await imran.getByLabel("Description (optional)").fill("Petrol not included. Helmet given. 110 cc, 2025 model.");
  await shot(imran, "w06-81-rental-filled", "A scooter at ₹450 a day, ₹2,000 deposit, licence and ID needed", { maxScreens: 4.6 });
  await imran.getByRole("button", { name: "Save and publish" }).click();
  await imran.getByText(/is published\./).waitFor({ timeout: 20000 });
  await note(imran, "w06-rental-list");
  await shot(imran, "w06-82-rental-list", "The rental in the list: is it available now?", { maxScreens: 3 });
});

const lakshmi = await openAs("lakshmi", PEOPLE.lakshmi.phone, "/provider", { geolocation: PLACES.lakshmi });

await part(13, lakshmi, async () => {
  // A PG: the branch form asks what customers see of the address.
  await lakshmi.getByRole("link", { name: "Branches" }).click();
  await lakshmi.getByRole("link", { name: "Add branch" }).click();
  await lakshmi.getByRole("group", { name: "What do customers see of your address?" }).waitFor();
  await shot(lakshmi, "w06-90-pg-branch-form", "A PG's branch: the address with directions, or only the area", { maxScreens: 3 });
  await lakshmi.getByRole("radio", { name: /Only the area/ }).check();
  await lakshmi.getByLabel("Branch name", { exact: true }).fill("Jayanagar 3rd Block");
  await lakshmi.getByLabel("House or flat number, building and street").fill("7, 28th Cross, 3rd Block");
  await lakshmi.getByRole("searchbox", { name: "Search for an area" }).fill("Jayanagar 3rd");
  await lakshmi.getByRole("button", { name: "Jayanagar 3rd Block", exact: true }).click();
  await lakshmi.getByLabel("Pincode").fill("560011");
  await shot(lakshmi, "w06-91-pg-branch-area-only", "\"Only the area\": the address becomes private", { maxScreens: 3 });
  await lakshmi.getByRole("button", { name: "Add branch" }).click();
  await lakshmi.waitForURL(/\/branches\/[0-9a-f-]{36}$/, { timeout: 20000 });
  await note(lakshmi, "w06-pg-branch");
  await shot(lakshmi, "w06-92-pg-branch-page", "The PG's branch page: where people find you", { maxScreens: 5.5 });
});

await part(14, lakshmi, async () => {
  // Where people find the PG, its phone, publishing, and a room type.
  if (!/\/branches\/[0-9a-f-]{36}$/.test(lakshmi.url())) await branchOf(lakshmi);
  const areas = lakshmi.getByRole("region", { name: "Where people find you" });
  await areas.getByLabel(/Distance around your locality/).fill("5");
  await areas.getByRole("button", { name: "Save" }).click();
  await areas.getByRole("status").filter({ hasText: /Saved/ }).waitFor({ timeout: 15000 });
  const contacts = lakshmi.getByRole("region", { name: "Contacts" });
  await contacts.getByLabel("Phone number 1").fill(SHOPS.lakshmi.phone);
  await contacts.getByRole("button", { name: "Save" }).click();
  await contacts.getByRole("status").filter({ hasText: "Saved" }).waitFor();
  await lakshmi.getByRole("button", { name: "Publish branch" }).click();
  await lakshmi.getByText("Now: Published").waitFor({ timeout: 15000 });
  await shot(lakshmi, "w06-93-pg-published", "The PG published: its preview shows the area, never the address", { maxScreens: 5.5 });
  const pg = new URL(lakshmi.url()).pathname;
  await lakshmi.goto(`${SITE}${pg}/catalog/new`);
  await lakshmi.getByRole("button", { name: /Choose PG, hostels/ }).click();
  await lakshmi.getByRole("radio", { name: "Double" }).waitFor();
  await shot(lakshmi, "w06-94-room-form", "A room type: sharing, who can stay, rent for one person, what is included", { maxScreens: 5 });
  await lakshmi.getByRole("radio", { name: "Double" }).check();
  await lakshmi.getByRole("radio", { name: "Women", exact: true }).check();
  await lakshmi.getByLabel("Name (Required)").fill("Double sharing room with food");
  await lakshmi.getByRole("radio", { name: "Month", exact: true }).check();
  await lakshmi.getByLabel("Rent (₹) (Required)").fill("9500");
  await lakshmi.getByLabel("Shortest stay (optional)").fill("3");
  await lakshmi.getByLabel("Counted in").selectOption({ label: "Months" });
  await lakshmi.getByLabel("Deposit (optional)").fill("10000");
  await lakshmi.getByRole("checkbox", { name: "Food" }).check();
  await lakshmi.getByRole("checkbox", { name: "Wi-Fi" }).check();
  await shot(lakshmi, "w06-95-room-filled", "A double sharing room for women at ₹9,500 a month", { maxScreens: 5 });
  await lakshmi.getByRole("button", { name: "Save and publish" }).click();
  await lakshmi.getByText(/is published\./).waitFor({ timeout: 20000 });
  await shot(lakshmi, "w06-96-room-list", "The room type in the list", { maxScreens: 3 });
});

await part(15, imran, async () => {
  // Whether the scooter can be had: now, from a date, or not.
  rental ||= await quietShopBranch(imran, "JP Nagar");
  await imran.goto(`${SITE}${rental}/catalog`);
  const row = imran.getByRole("row", { name: /Honda Activa/ });
  await row.getByRole("button", { name: "From a date" }).click();
  await imran.waitForTimeout(600);
  await note(imran, "w06-rental-date");
  await shot(imran, "w06-83-rental-from-date", "\"From a date\" asks for the date", { maxScreens: 3 });
  await row.getByRole("button", { name: "Available now" }).click();
  await imran.waitForTimeout(1500);
  await shot(imran, "w06-84-rental-available", "Available now: confirmed, and until when customers see it", { maxScreens: 3 });
  await imran.goto(`${SITE}/provider`);
  await imran.getByRole("heading", { name: "Overview" }).waitFor();
  await shot(imran, "w06-85-rental-overview", "The rental owner's overview", { maxScreens: 3 });
});

await part(16, ravi, async () => {
  // Archiving a branch asks why, and can't be undone. Ravi keeps his.
  branch ||= await branchOf(ravi);
  await ravi.goto(`${SITE}${branch}`);
  await ravi.getByRole("button", { name: "Archive branch" }).click();
  await ravi.getByRole("dialog").waitFor();
  await take("97-archive-dialog", "Archive branch: a reason, and it can't be undone", { viewportOnly: true });
  await ravi.getByRole("button", { name: "Keep it as it is" }).click();
});

await done();
