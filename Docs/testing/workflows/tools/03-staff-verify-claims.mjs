// Journey W-03: a new moderator's first day (run after 02). No role yet, the authenticator set-up, the
// verification queue, and the four decisions: approve, ask for more information, reject, escalate.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, done, note, open, part, shot, signIn } from "./lib.mjs";
import { decide, makeStaff, openCase, setUpAuthenticator, staffPage, takeCase } from "./staff.mjs";

const resumed = process.argv.some((argument) => argument.startsWith("--from="));
const kavya = await open("kavya", { fresh: !resumed });
const take = (id, text, options) => shot(kavya, `w03-${id}`, text, options);
const record = async () => {
  await kavya.getByRole("button", { name: "Record decision" }).click();
  await kavya.getByText("The decision was saved.").waitFor({ timeout: 15000 });
};

await part(1, kavya, async () => {
  // The console before signing in, and signed in without a role.
  await kavya.goto(`${SITE}/admin`);
  await take("01-console-visitor", "The staff console as a visitor: the menu shows, nothing says to sign in");
  await kavya.goto(`${SITE}/admin/verification`);
  await take("02-queue-visitor", "A queue as a visitor: a Sign in link");
  const answer = await signIn(kavya, PEOPLE.kavya.phone, "/admin/verification");
  await kavya.getByRole("alert").first().waitFor();
  await take("03-queue-no-role", "Signed in without a staff role");

  // Ops give the role and the set-up code (two worker commands, not a screen).
  const setUpCode = await makeStaff(answer.user.id, "MODERATOR");
  await kavya.reload();
  await kavya.getByRole("link", { name: "Enter your authenticator code" }).first().waitFor();
  await take("04-queue-needs-code", "With the role: the queue asks for the authenticator code");
  await kavya.getByRole("link", { name: "Enter your authenticator code" }).first().click();
  await kavya.getByLabel("Authenticator code").waitFor();
  await take("05-authenticator", "\"Confirm it's you\": the code, or set-up for new staff");
  await setUpAuthenticator(kavya, PEOPLE.kavya.phone, setUpCode, (id, text, options) =>
    take(`0${6 + ["setup-code", "setup-whatsapp", "setup-scan"].indexOf(id)}-${id}`, text, options),
  );
});

await part(2, kavya, async () => {
  // The console and the queue.
  await staffPage(kavya, "/admin/verification");
  await kavya.getByRole("table", { name: "Cases, oldest due first" }).waitFor();
  await take("10-queue", "The verification queue: four claims, oldest due first");
  await kavya.getByRole("combobox", { name: "Taken by" }).selectOption({ label: "Mine" });
  await kavya.waitForTimeout(800);
  await take("11-queue-mine-empty", "\"Taken by: Mine\" before any case is taken");
  await staffPage(kavya, "/admin");
  await take("12-console-home", "The console's home for staff");
  await kavya.getByRole("button", { name: "Account" }).click();
  await kavya.getByRole("button", { name: "Sign out", exact: true }).waitFor();
  await take("13-account-menu", "The staff member's Account menu", { viewportOnly: true });
});

await part(3, kavya, async () => {
  // Ravi's claim: read, open a file, take, approve.
  await openCase(kavya, SHOPS.ravi.name);
  await take("20-case", "A case: the claim, the claimant, risk signals, evidence, history", { maxScreens: 3 });
  await note(kavya, "w03-case");
  const popup = kavya.waitForEvent("popup", { timeout: 8000 }).catch(() => null);
  await kavya.getByRole("button", { name: "Open file: Trade licence" }).click();
  const file = await popup;
  await kavya.waitForTimeout(1500);
  await take("21-case-file-opened", "After Open file", { maxScreens: 3 });
  await note(kavya, "w03-case-file");
  if (file) await file.close();
  await kavya.getByRole("button", { name: "Take case" }).click();
  await kavya.getByRole("group", { name: "Decision" }).waitFor();
  await take("22-case-taken", "The case taken: the decision form appears", { maxScreens: 3.4 });
  await kavya.getByRole("button", { name: "Record decision" }).click();
  await kavya.waitForTimeout(600);
  await take("23-decision-no-reason", "Record decision without a reason", { maxScreens: 3.4 });
  await decide(kavya, "Approve", "Documents verified", { toClaimant: "Welcome to StepNear." });
  await kavya.getByRole("combobox", { name: "Trade licence" }).selectOption({ label: "Accepted" });
  await take("24-decision-approve", "Approve, with a reason, a note to the claimant and the evidence marked", { maxScreens: 3.4 });
  await record();
  await take("25-case-approved", "Decided: approved", { maxScreens: 3 });
});

await part(4, kavya, async () => {
  // Meena's claim: more information.
  await openCase(kavya, SHOPS.meena.name);
  await takeCase(kavya);
  await kavya.getByRole("radio", { name: "Ask for more information" }).check();
  await kavya.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ label: "More evidence needed" });
  await kavya.getByLabel(/Note to the claimant/).fill("Please add a visiting card or a bill that shows the business name.");
  await take("30-decision-ask", "Ask for more information: its own reasons, and the note is required", { maxScreens: 3.4 });
  await record();
  await take("31-case-asked", "Decided: waiting for the claimant's reply", { maxScreens: 3 });
});

await part(5, kavya, async () => {
  // Imran's claim: rejected.
  await openCase(kavya, SHOPS.imran.name);
  await takeCase(kavya);
  await kavya.getByRole("radio", { name: "Reject", exact: true }).check();
  await note(kavya, "w03-reject");
  const reasons = await kavya.getByRole("combobox", { name: "Reason", exact: true }).locator("option").allInnerTexts();
  console.log(`  reject reasons: ${reasons.join(" | ")}`);
  await kavya.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ index: 1 });
  await kavya.getByLabel(/Note to the claimant/).fill("The licence is for another business name. You can appeal within 30 days.");
  await take("40-decision-reject", "Reject: its reasons and the note to the claimant", { maxScreens: 3.4 });
  await record();
  await take("41-case-rejected", "Decided: rejected", { maxScreens: 3 });
});

await part(6, kavya, async () => {
  // Lakshmi's claim: escalated to a platform admin.
  await openCase(kavya, SHOPS.lakshmi.name);
  const form = kavya.getByRole("form", { name: "Escalate to a platform admin" });
  await form.getByRole("button", { name: "Escalate" }).click();
  await kavya.waitForTimeout(500);
  await take("50-escalate-empty", "Escalate with nothing chosen", { maxScreens: 3.4 });
  await form.getByLabel("Escalation reason").selectOption({ label: "Policy question" });
  await form.getByLabel(/Why escalate/).fill("A PG for women: is the trade licence enough, or is a PG registration needed?");
  await take("51-escalate-filled", "Escalate: a reason and an internal note", { maxScreens: 3.4 });
  await form.getByRole("button", { name: "Escalate" }).click();
  await kavya.waitForTimeout(1500);
  await note(kavya, "w03-escalated");
  await take("52-case-escalated", "After escalating: the case is in the High risk queue", { maxScreens: 3 });
  await staffPage(kavya, "/admin/verification");
  await kavya.getByRole("table", { name: "Cases, oldest due first" }).waitFor();
  await take("53-queue-after", "The queue after four decisions");
});

await done();
