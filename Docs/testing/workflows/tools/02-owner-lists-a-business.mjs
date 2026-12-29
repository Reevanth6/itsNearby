// Journey W-02: four owners sign in, add their business and send it for verification (run after 01).
// Ravi's steps are photographed one by one; Meena, Imran and Lakshmi take the same steps quietly, for the
// later journeys (more information asked, a refusal and its appeal, a PG). Meena has no shop and sends a
// photo of her tools: that one step is photographed.
import { PEOPLE, SHOPS } from "./cast.mjs";
import { SITE, askForCode, codeFor, done, giveCode, note, open, shot, signIn, steps } from "./lib.mjs";
import { WORK_PHOTO, addBusiness, submitClaim } from "./owner.mjs";

// `--only=meena` repeats one of the quiet owners after a failure.
const only = process.argv.find((part) => part.startsWith("--only="))?.slice(7);

const ravi = await open("ravi", { fresh: !only });
if (!only) await steps(ravi, async () => {
  const take = (id, text, options) => shot(ravi, `w02-${id}`, text, options);

  // 1. From "For businesses" to signing in, over the page that says what a listing is.
  const inSheet = { viewportOnly: true };
  await ravi.goto(`${SITE}/en`);
  await ravi.getByRole("link", { name: "For businesses" }).click();
  await ravi.getByRole("link", { name: "List your business", exact: true }).first().click();
  await ravi.getByLabel("Mobile number").waitFor();
  await take("01-sign-in", "Sign-in opens over the page: mobile number, the two ticks, Send code", inSheet);

  // 2. What sign-in refuses.
  await ravi.getByRole("button", { name: "Send code" }).click();
  await take("02-sign-in-empty", "Send code with nothing filled in", inSheet);
  await ravi.getByLabel("Mobile number").fill("12345");
  await ravi.getByRole("checkbox", { name: /Terms of Use/ }).check();
  await ravi.getByRole("button", { name: "Send code" }).click();
  await take("03-sign-in-refused", "A number that isn't a mobile number, and no 18+ tick", inSheet);

  // 3. The code.
  await askForCode(ravi, PEOPLE.ravi.phone);
  await take("04-code", "The code step: where it was sent, Resend with its countdown, Change number", inSheet);
  await ravi.getByLabel("6-digit code").fill("000000");
  await ravi.getByRole("button", { name: "Verify and sign in" }).click();
  await ravi.getByRole("alert").filter({ hasText: /Incorrect code/ }).waitFor();
  await take("05-code-wrong", "A wrong code says how many attempts are left", inSheet);
  await giveCode(ravi, PEOPLE.ravi.phone);
  await ravi.waitForURL(/\/provider\/onboarding$/);
  await ravi.getByRole("heading", { name: "Find your business" }).waitFor();

  // Signed in, "For businesses" leads to the person's own businesses.
  await ravi.goto(`${SITE}/en`);
  await ravi.getByRole("button", { name: "Account" }).waitFor();
  await ravi.getByRole("link", { name: "For businesses" }).click();
  await ravi.waitForURL(/\/provider$/);
  await ravi.getByRole("heading", { name: "Create or claim your business" }).waitFor();
  await take("06-no-business", "Signed in, with no business yet");

  // 4. The wizard and the claim.
  const claim = await addBusiness(ravi, SHOPS.ravi, (id, text, options) => take(`1${wizardOrder(id)}-${id}`, text, options));
  await note(ravi, "w02-claim");
  await submitClaim(ravi, (id, text, options) => take(`2${claimOrder(id)}-${id}`, text, options));
  console.log(`  claim ${claim.replace(SITE, "")}`);

  // 5. Back on the owner's home.
  await ravi.goto(`${SITE}/provider`);
  await ravi.getByRole("heading", { name: "Choose a business" }).waitFor();
  await take("30-home-with-claim", "The owner's home: the claim and the draft business");
  await ravi.getByRole("link", { name: SHOPS.ravi.name, exact: true }).click();
  await ravi.getByRole("heading", { name: "Overview" }).waitFor();
  await take("31-overview-waiting", "The business's overview while the claim waits");
  await ravi.getByRole("button", { name: "Account" }).click();
  await ravi.getByRole("button", { name: "Sign out", exact: true }).waitFor();
  await take("32-account-menu", "The owner's Account menu", { viewportOnly: true });
});

for (const who of ["meena", "imran", "lakshmi"].filter((name) => !only || name === only)) {
  const page = await open(who, { fresh: true });
  await steps(page, async () => {
    await signIn(page, PEOPLE[who].phone, "/provider");
    await page.getByRole("heading", { level: 1 }).waitFor();
    await addBusiness(page, SHOPS[who]);
    const { hasNoShop } = SHOPS[who];
    if (hasNoShop) {
      await page.getByRole("radio", { name: WORK_PHOTO }).check();
      await page.getByText(/anything that shows where you or a customer lives/).waitFor();
      await shot(page, "w02-40-work-photo", "Someone who has no shop: a photo of the tools", { maxScreens: 3 });
    }
    await submitClaim(page, undefined, { hasNoShop });
    console.log(`  ${who}: claim sent`);
  });
}

await done();

function wizardOrder(id) {
  return ["find-empty", "find-none", "basics-empty", "basics-filled", "relationship-empty", "relationship-filled"].indexOf(id);
}

function claimOrder(id) {
  return ["claim-new", "claim-too-early", "claim-one-file", "claim-two-files", "claim-withdraw-asks", "claim-submitted"].indexOf(id);
}
