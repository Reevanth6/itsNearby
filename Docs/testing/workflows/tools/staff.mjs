// Steps staff repeat in several journeys.
import fs from "node:fs";
import path from "node:path";
import { SITE, STATE, authenticatorCode, codeFor, ops } from "./lib.mjs";

const quiet = async () => {};
const keyFile = (person) => path.join(STATE, `${person}.authenticator`);

/** Gives the signed-in person a staff role and returns their one-time set-up code (ops' two worker commands). */
export async function makeStaff(id, role) {
  // A second grant is refused; that is fine when a script is run again from a later part.
  await ops("staff-role", "grant", id, role, role === "MODERATOR" ? "NEW_MODERATOR" : "NEW_ADMIN").catch(() => {});
  const printed = await ops("staff-factor", "issue", id, "NEW_STAFF");
  return printed.match(/valid once\): ([A-Z0-9]+)/)[1];
}

/** "Set up an authenticator app", from the set-up code to the first staff page. The key is kept for later. */
export async function setUpAuthenticator(page, phone, setUpCode, take = quiet) {
  await page.getByRole("button", { name: "Set up an authenticator app" }).click();
  await page.getByLabel("Set-up code").waitFor();
  await take("setup-code", "Set-up: the one-time code from an admin, and the mobile number");
  await page.getByLabel("Set-up code").fill(setUpCode);
  await page.getByLabel(/Your mobile number/).fill(phone);
  await page.getByRole("button", { name: "Send WhatsApp code" }).click();
  await page.getByLabel("WhatsApp code").waitFor();
  await take("setup-whatsapp", "Set-up: the WhatsApp code confirms the person");
  // The inbox keeps one code a phone: wait for the new one, not the sign-in's.
  const before = await codeFor(phone).catch(() => "");
  let code = before;
  for (let attempt = 0; attempt < 20 && code === before && attempt > -1; attempt++) {
    await page.waitForTimeout(300);
    code = await codeFor(phone);
    if (attempt >= 6) break;
  }
  await page.getByRole("textbox", { name: "WhatsApp code" }).fill(code);
  await page.getByRole("button", { name: "Continue" }).click();
  await page.getByLabel("Code from the app").waitFor();
  const key = (await page.locator("main code").first().innerText()).split(/\s+/).join("");
  fs.mkdirSync(STATE, { recursive: true });
  fs.writeFileSync(keyFile(page.walk.person), key);
  // The QR code and the key are covered: they are a secret, even on a test stack.
  await page.addStyleTag({ content: "main img, main svg, main canvas, main code { filter: blur(7px); }" });
  await take("setup-scan", "Set-up: the QR code and the key (blurred here), and the first code from the app");
  lastWindow = Math.floor(Date.now() / 30000);
  await page.getByLabel("Code from the app").fill(await authenticatorCode(key));
  await page.getByRole("button", { name: "Finish set-up" }).click();
  await page.waitForURL((url) => !url.pathname.endsWith("/authenticator"), { timeout: 15000 });
}

let lastWindow = 0;

/**
 * A code the console hasn't seen yet: each 30-second code works once, so a second change in the same half
 * minute waits for the next one.
 */
export async function freshAuthenticatorCode(page) {
  const key = fs.readFileSync(keyFile(page.walk.person), "utf8");
  let window = Math.floor(Date.now() / 30000);
  if (window <= lastWindow) {
    await page.waitForTimeout((lastWindow + 1) * 30000 - Date.now() + 700);
    window = lastWindow + 1;
  }
  lastWindow = window;
  return authenticatorCode(key);
}

/**
 * Opens a staff page. When the console asks for the authenticator code again (after 30 minutes without use,
 * or a new sign-in), gives it and comes back.
 */
export async function staffPage(page, address) {
  await page.goto(`${SITE}${address}`);
  await page.waitForLoadState("networkidle").catch(() => {});
  const ask = page.getByRole("link", { name: "Enter your authenticator code" }).first();
  if ((await ask.count()) === 0) return;
  await ask.click();
  await page.getByLabel("Authenticator code").fill(await freshAuthenticatorCode(page));
  await page.getByRole("button", { name: "Continue" }).click();
  await page.waitForURL((url) => !url.pathname.endsWith("/authenticator"), { timeout: 15000 });
  await page.waitForLoadState("networkidle").catch(() => {});
}

/** Opens the verification case of the business from the queue. */
export async function openCase(page, business) {
  await staffPage(page, "/admin/verification");
  await page.getByRole("link", { name: business }).first().click();
  await page.waitForURL(/\/admin\/verification\/.+/);
  await page.getByRole("heading", { name: business }).waitFor();
}

/** Takes the open case, unless this person has it already. */
export async function takeCase(page) {
  const button = page.getByRole("button", { name: "Take case" });
  await page.waitForLoadState("networkidle").catch(() => {});
  if (await button.count()) await button.click();
  await page.getByRole("group", { name: "Decision" }).waitFor();
}

/** Fills the decision form of a taken case: the decision, its reason and the notes. */
export async function decide(page, decision, reason, { toClaimant = "", internal = "" } = {}) {
  await takeCase(page);
  await page.getByRole("radio", { name: decision, exact: true }).check();
  await page.getByRole("combobox", { name: "Reason", exact: true }).selectOption({ label: reason });
  if (toClaimant) await page.getByLabel(/Note to the claimant/).fill(toClaimant);
  if (internal) await page.getByLabel(/Internal note/).fill(internal);
}
