// Journey W-04: what each owner sees after staff decided (run after 03). Ravi, approved, adds his shop's
// branch, phone and hours. Meena answers the request for more information. Imran, refused, appeals.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, done, note, openAs, part, sampleFiles, shot } from "./lib.mjs";
import { addProof } from "./owner.mjs";

const ravi = await openAs("ravi", PEOPLE.ravi.phone, "/provider");
const take = (id, text, options) => shot(ravi, `w04-${id}`, text, options);
let business = "";

await part(1, ravi, async () => {
  // Approved: the overview, the claim, and no branch yet.
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  business = new URL(ravi.url()).pathname;
  await take("01-overview-approved", "Approved: verified, but customers can't find the business without a branch");
  await ravi.getByRole("link", { name: "Message from our team" }).click();
  await ravi.getByRole("heading", { name: /Your claim/ }).waitFor();
  await take("02-claim-approved", "The claim after approval, with the reviewer's note", { maxScreens: 3 });
  await note(ravi, "w04-claim-approved");
  await ravi.goto(`${SITE}${business}/profile`);
  await ravi.getByRole("heading", { name: "Business profile" }).waitFor();
  await take("03-business-profile", "Business profile: name, description, website, categories, open or closed", { maxScreens: 3 });
  await ravi.goto(`${SITE}${business}/branches`);
  await ravi.getByRole("heading", { name: "Branches" }).waitFor();
  await take("04-branches-none", "Branches: none yet");
});

await part(2, ravi, async () => {
  // Add the shop's branch.
  business ||= new URL(ravi.url()).pathname.match(/\/provider\/b\/[^/]+/)[0];
  await ravi.goto(`${SITE}${business}/branches/new`);
  await ravi.getByLabel("Branch name", { exact: true }).waitFor();
  await take("10-branch-form", "Add branch: name, how customers reach you, address, area, pincode, location", { maxScreens: 3 });
  await ravi.getByRole("button", { name: "Add branch" }).click();
  await ravi.waitForTimeout(700);
  await take("11-branch-form-errors", "Add branch with nothing filled in", { maxScreens: 3 });
  await ravi.getByRole("radio", { name: "Service at the customer's place" }).check();
  await ravi.waitForTimeout(400);
  await take("12-branch-form-service", "\"Service at the customer's place\" changes the form", { maxScreens: 3 });
  await note(ravi, "w04-branch-service");
  await ravi.getByRole("radio", { name: "Shop – customers visit" }).check();
  await ravi.getByLabel("Branch name", { exact: true }).fill("Jayanagar");
  await ravi.getByLabel("Shop or door number, building and street").fill("No. 14, 11th Main Road, 4th Block");
  await ravi.getByLabel("Landmark (optional)").fill("Next to the bus stand");
  await ravi.getByRole("searchbox", { name: "Search for an area" }).fill("Jayanagar");
  await ravi.getByRole("button", { name: "Jayanagar 4th Block" }).waitFor();
  await take("13-branch-area", "Typing the area lists the matches", { maxScreens: 3 });
  await ravi.getByRole("button", { name: "Jayanagar 4th Block" }).click();
  await ravi.getByLabel("Pincode").fill("560011");
  await ravi.getByRole("button", { name: /I'm at this branch now/ }).click();
  await ravi.waitForTimeout(1500);
  await take("14-branch-located", "\"I'm at this branch now\" takes the phone's location", { maxScreens: 3 });
  await ravi.getByRole("button", { name: "Add branch" }).click();
  await ravi.waitForURL(/\/branches\/[0-9a-f-]{36}$/, { timeout: 20000 });
  await ravi.getByRole("heading", { name: "Jayanagar" }).waitFor();
  await take("15-branch-page", "The branch's page: name, type, location, contacts, before you publish, preview", { maxScreens: 5 });
  await note(ravi, "w04-branch-page");
});

await part(3, ravi, async () => {
  // Contacts, and publishing too early.
  if (!/\/branches\/[0-9a-f-]{36}$/.test(ravi.url())) await openBranch();
  const contacts = ravi.getByRole("region", { name: "Contacts" });
  await contacts.getByLabel("Phone number 1").fill("98450");
  await contacts.getByRole("button", { name: "Save" }).click();
  await ravi.waitForTimeout(700);
  await contacts.scrollIntoViewIfNeeded();
  await take("20-contacts-refused", "A phone number that is too short", { maxScreens: 5 });
  await contacts.getByLabel("Phone number 1").fill(SHOPS.ravi.phone);
  await contacts.getByLabel("WhatsApp number").selectOption({ index: 1 });
  await contacts.getByLabel("Email (optional)").fill("shop@sribalaji.example");
  await contacts.getByRole("button", { name: "Save" }).click();
  await contacts.getByRole("status").filter({ hasText: "Saved" }).waitFor();
  await ravi.getByRole("button", { name: "Publish branch" }).click();
  await ravi.getByText("This branch can't be published yet:").waitFor();
  await take("21-publish-too-early", "Publish while staff still check the location", { maxScreens: 5 });
});

await part(4, ravi, async () => {
  // Hours and a holiday.
  if (!/\/branches\/[0-9a-f-]{36}/.test(ravi.url())) await openBranch();
  await ravi.getByRole("link", { name: "Hours and holidays" }).click();
  await ravi.getByRole("heading", { name: /Hours and holidays/ }).waitFor();
  await take("30-hours-empty", "Hours and holidays: every day starts as Closed", { maxScreens: 3 });
  const monday = ravi.getByRole("group", { name: "Monday", exact: true });
  await monday.getByRole("radio", { name: "Set times" }).check();
  await monday.getByLabel("Opens").fill("09:30");
  await monday.getByLabel("Closes").fill("21:00");
  await ravi.getByRole("button", { name: "Copy Monday to all days" }).click();
  await ravi.getByRole("group", { name: "Sunday", exact: true }).getByRole("radio", { name: "Closed" }).check();
  await take("31-hours-filled", "Monday's times copied to all days, Sunday closed", { maxScreens: 4 });
  const save = ravi.getByRole("button", { name: "Save Opening hours" });
  if (await save.isEnabled()) await save.click();
  await ravi.waitForTimeout(1200);
  const holiday = ravi.getByRole("form", { name: "Add a holiday or special hours" });
  await holiday.getByLabel("From", { exact: true }).fill("2027-01-14");
  await holiday.getByLabel("To", { exact: true }).fill("2027-01-15");
  await holiday.getByLabel(/Note for customers/).fill("Closed for Sankranti");
  await holiday.getByRole("button", { name: "Add" }).click();
  await ravi.waitForTimeout(1200);
  await take("32-hours-saved", "Hours saved, and a holiday added", { maxScreens: 4 });
  await note(ravi, "w04-hours");
});

const meena = await openAs("meena", PEOPLE.meena.phone, "/provider");
await part(5, meena, async () => {
  // More information asked.
  await meena.getByRole("link", { name: new RegExp(SHOPS.meena.name) }).first().click();
  await meena.getByRole("heading", { name: /Your claim/ }).waitFor();
  await shot(meena, "w04-40-claim-more-info", "More information asked: the reviewer's note and where to answer", { maxScreens: 3.4 });
  const files = await sampleFiles(meena);
  if (await meena.getByText("0 of 5 new files").count()) {
    await meena.getByRole("radio", { name: "GST certificate" }).check();
    await meena.locator("input[type=file]").setInputFiles(files.licence);
    await meena.getByRole("checkbox", { name: /I may share these files/ }).check();
    await meena.getByRole("button", { name: "Upload" }).click();
  }
  await meena.getByText("1 of 5 new files").waitFor({ timeout: 45000 });
  await meena.getByRole("textbox", { name: "Your reply" }).fill("I have added my GST certificate. It has the business name on it.");
  await shot(meena, "w04-41-claim-reply", "A new file added and the reply written", { maxScreens: 3.4 });
  await meena.getByRole("region", { name: "Your reply" }).getByRole("button", { name: "Send" }).click();
  await meena.getByText(/Status: (Submitted|Being reviewed|Reply sent)/).waitFor({ timeout: 20000 });
  await shot(meena, "w04-42-claim-replied", "The reply sent: the claim waits for review again", { maxScreens: 3 });
  await note(meena, "w04-claim-replied");
});

const imran = await openAs("imran", PEOPLE.imran.phone, "/provider");
await part(6, imran, async () => {
  // Refused.
  await imran.getByRole("link", { name: new RegExp(SHOPS.imran.name) }).first().click();
  await imran.getByRole("heading", { name: /Your claim/ }).waitFor();
  await shot(imran, "w04-50-claim-refused", "Refused: the reason, the note and the appeal", { maxScreens: 3.4 });
  const appeal = imran.getByRole("region", { name: "Send appeal" });
  await appeal.getByRole("textbox", { name: "Why should we look again?" }).fill("Please check.");
  await appeal.getByRole("button", { name: "Send appeal" }).click();
  await imran.waitForTimeout(700);
  await shot(imran, "w04-51-appeal-too-short", "An appeal under 20 characters", { maxScreens: 3.4 });
  await appeal.getByRole("textbox", { name: "Why should we look again?" }).fill(
    "The licence is in my father's name. He started the shop and I have run it since 2021. I can bring him to a call.",
  );
  await appeal.getByRole("button", { name: "Send appeal" }).click();
  await imran.getByText(/Status: .*[Aa]ppeal/).waitFor({ timeout: 20000 });
  await shot(imran, "w04-52-appeal-sent", "The appeal sent", { maxScreens: 3 });
  await note(imran, "w04-appeal-sent");
});

await done();

async function openBranch() {
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("link", { name: "Branches" }).click();
  await ravi.getByRole("link", { name: "Jayanagar" }).first().click();
  await ravi.getByRole("heading", { name: "Jayanagar" }).waitFor();
}
