// Journey W-05: staff's second round (run after 04). The moderator accepts a shop location and approves the
// claim that got its reply. A platform admin, new today, takes the escalated case and the appeal.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, done, note, open, part, shot, signIn } from "./lib.mjs";
import { decide, makeStaff, openCase, setUpAuthenticator, staffPage, takeCase } from "./staff.mjs";

const resumed = process.argv.some((argument) => argument.startsWith("--from="));
const kavya = await open("kavya");
const take = (id, text, options) => shot(kavya, `w05-${id}`, text, options);

await part(1, kavya, async () => {
  // Shop locations to check.
  await staffPage(kavya, "/admin/branches");
  await kavya.getByRole("heading", { name: "Branches to check" }).waitFor();
  await take("01-branches-queue", "Branches to check: shop locations and phone changes");
  await kavya.getByRole("link", { name: "Jayanagar" }).first().click();
  await kavya.getByRole("group", { name: "Decision" }).waitFor();
  await take("02-location-case", "A location to check: current and proposed, the source, a map link, the decision", { maxScreens: 3 });
  await kavya.getByRole("radio", { name: "Accept the location" }).check();
  await kavya.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ label: "The location is right" });
  await kavya.getByRole("button", { name: "Save decision" }).click();
  await kavya.getByRole("button", { name: "Confirm" }).waitFor();
  await take("03-location-confirm", "Save decision asks for a second press: Confirm", { maxScreens: 3 });
  await kavya.getByRole("button", { name: "Confirm" }).click();
  await kavya.waitForTimeout(1500);
  await take("04-location-accepted", "The location accepted", { maxScreens: 3 });
  await note(kavya, "w05-location-accepted");
});

await part(2, kavya, async () => {
  // The claim with the owner's reply.
  await openCase(kavya, SHOPS.meena.name);
  await take("10-case-with-reply", "The case again, with the owner's reply and the new file", { maxScreens: 3.4 });
  await note(kavya, "w05-case-reply");
  await decide(kavya, "Approve", "Documents verified");
  await kavya.getByRole("button", { name: "Record decision" }).click();
  await kavya.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  await take("11-case-reply-approved", "Approved after the reply", { maxScreens: 3 });
});

await part(3, kavya, async () => {
  // The appeal of a case this moderator decided.
  await staffPage(kavya, "/admin/verification");
  await kavya.getByRole("table", { name: "Cases, oldest due first" }).waitFor();
  await take("20-queue-appeal", "The queue now: an appeal and a high-risk case");
  await kavya.getByRole("link", { name: SHOPS.imran.name }).first().click();
  await kavya.getByRole("heading", { name: SHOPS.imran.name }).waitFor();
  await kavya.waitForTimeout(800);
  await take("21-appeal-own-decision", "An appeal of this moderator's own decision", { maxScreens: 3.4 });
  await note(kavya, "w05-appeal-own");
});

const arjun = await open("arjun", { fresh: !resumed });
const takeAdmin = (id, text, options) => shot(arjun, `w05-${id}`, text, options);

await part(4, arjun, async () => {
  // A platform admin's set-up, quietly: the same screens as the moderator's in W-03.
  const answer = await signIn(arjun, PEOPLE.arjun.phone, "/admin/authenticator?returnTo=%2Fadmin%2Fverification");
  const setUpCode = await makeStaff(answer.user.id, "PLATFORM_ADMIN");
  await arjun.reload();
  await setUpAuthenticator(arjun, PEOPLE.arjun.phone, setUpCode);
});

await part(5, arjun, async () => {
  // The escalated case.
  await openCase(arjun, SHOPS.lakshmi.name);
  await takeAdmin("30-escalated-case", "The escalated case for a platform admin, with the moderator's internal note", { maxScreens: 3.4 });
  await decide(arjun, "Approve", "Documents verified", { internal: "A trade licence is enough for the pilot." });
  await arjun.getByRole("button", { name: "Record decision" }).click();
  await arjun.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  await takeAdmin("31-escalated-approved", "The escalated case approved", { maxScreens: 3 });
});

await part(6, arjun, async () => {
  // The appeal.
  await openCase(arjun, SHOPS.imran.name);
  await takeCase(arjun);
  await note(arjun, "w05-appeal-form");
  await takeAdmin("40-appeal-case", "The appeal: the owner's reason, the first decision, and the decision form", { maxScreens: 3.6 });
});

await part(7, arjun, async () => {
  // Uphold the appeal, then decide the claim again.
  await openCase(arjun, SHOPS.imran.name);
  await takeCase(arjun);
  await arjun.getByRole("radio", { name: /Uphold the appeal/ }).check();
  await arjun.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ label: "The decision was wrong" });
  await arjun.getByLabel(/Note to the claimant/).fill("We looked again. A licence in a parent's name is accepted.");
  await takeAdmin("41-appeal-uphold", "Uphold the appeal: the claim is reviewed again", { maxScreens: 3.6 });
  await arjun.getByRole("button", { name: "Record decision" }).click();
  await arjun.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  await arjun.waitForTimeout(800);
  await takeAdmin("42-appeal-upheld", "After upholding: what the case shows", { maxScreens: 3.6 });
  await note(arjun, "w05-appeal-upheld");
});

await part(8, arjun, async () => {
  // The claim approved on its second review.
  await openCase(arjun, SHOPS.imran.name);
  await decide(arjun, "Approve", "Documents verified");
  await arjun.getByRole("button", { name: "Record decision" }).click();
  await arjun.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  await takeAdmin("43-appeal-approved", "Approved on the second review", { maxScreens: 3 });
  await staffPage(arjun, "/admin/verification");
  await arjun.getByRole("heading", { name: "Verification queue" }).waitFor();
  await arjun.waitForTimeout(800);
  await takeAdmin("44-queue-empty", "The queue with nothing left to decide");
});

await done();
