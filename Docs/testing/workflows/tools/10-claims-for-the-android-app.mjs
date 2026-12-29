// Journey W-10: two claims left open for the Android walkthrough (run after 09, before the app's A-02).
// Nisha's claim is asked for more information and Farid's is refused, quietly: the same screens as W-02 to
// W-04. The app then shows each on a phone, with the reply and the appeal.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { done, open, part, signIn } from "./lib.mjs";
import { addBusiness, submitClaim } from "./owner.mjs";
import { decide, openCase } from "./staff.mjs";

// `--only=farid` repeats one owner after a failure.
const only = process.argv.find((argument) => argument.startsWith("--only="))?.slice(7);

for (const who of ["nisha", "farid"].filter((name) => !only || name === only)) {
  const page = await open(who, { fresh: true });
  await part(1, page, async () => {
    await signIn(page, PEOPLE[who].phone, "/provider");
    await page.getByRole("heading", { level: 1 }).waitFor();
    await addBusiness(page, SHOPS[who]);
    await submitClaim(page);
    console.log(`  ${who}: claim sent`);
  });
}

const kavya = await open("kavya");
await part(2, kavya, async () => {
  await openCase(kavya, SHOPS.nisha.name);
  await decide(kavya, "Ask for more information", "A document can't be read", {
    toClaimant: "The licence photo is too dark to read. Please send a clearer one.",
  });
  await kavya.getByRole("button", { name: "Record decision" }).click();
  await kavya.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  await openCase(kavya, SHOPS.farid.name);
  await decide(kavya, "Reject", "Not enough evidence", {
    toClaimant: "The papers don't show this shop's name. You can appeal within 30 days.",
  });
  await kavya.getByRole("button", { name: "Record decision" }).click();
  await kavya.getByText("The decision was saved.").waitFor({ timeout: 15000 });
  console.log("  staff: one asked for more, one refused");
});

await done();
