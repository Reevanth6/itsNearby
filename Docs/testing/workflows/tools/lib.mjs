// Helpers for the workflow walkthrough (Docs/testing/workflows/README.md): one browser per person, and a
// screenshot of every step at a desktop and a phone width, with a manifest the pages are written from.
// Run every script from `web/` (it borrows that folder's Playwright):
//   node ../Docs/testing/workflows/tools/<script>.mjs
import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const require = createRequire(path.join(process.cwd(), "walkthrough.cjs"));
const { chromium } = require("@playwright/test");

const here = path.dirname(fileURLToPath(import.meta.url));

export const SITE = process.env.WALK_SITE ?? "http://localhost:3210";
export const API = process.env.WALK_API ?? "http://localhost:5190";
export const OUT = path.resolve(process.env.WALK_OUT ?? path.join(here, "..", "img"));
export const STATE = path.resolve(process.env.WALK_STATE ?? path.join(here, ".state"));

// Jayanagar 4th Block, where the walkthrough's shops are.
export const JAYANAGAR = { latitude: 12.9299, longitude: 77.5826, accuracy: 12 };

// A town outside Bengaluru, near enough that an area of the city is named.
export const HOSUR = { latitude: 12.7409, longitude: 77.8253, accuracy: 12 };

// Both widths are drawn in one browser, by resizing the window, so a step that changes data is done once
// and seen twice. The phone width is Chromium at 412 px, not a phone: no touch, and no on-screen keyboard.
export const DESKTOP = { width: 1280, height: 800 };
export const PHONE = { width: 412, height: 915 };

let browser;
const opened = [];

/** A browser of one person. `person` names the saved sign-in, so a later script goes on as them. */
export async function open(person, { fresh = false, geolocation = JAYANAGAR } = {}) {
  browser ??= await chromium.launch();
  const stateFile = path.join(STATE, `${person}.json`);
  const context = await browser.newContext({
    viewport: DESKTOP,
    deviceScaleFactor: 1,
    locale: "en-IN",
    timezoneId: "Asia/Kolkata",
    geolocation: geolocation ?? undefined,
    permissions: geolocation ? ["geolocation"] : [],
    storageState: !fresh && fs.existsSync(stateFile) ? stateFile : undefined,
  });
  const page = await context.newPage();
  page.walk = { person, stateFile };
  opened.push(page);
  page.on("pageerror", (error) => console.log(`  [page error] ${error.message}`));
  page.on("console", (message) => {
    if (message.type() === "error") console.log(`  [console] ${message.text().slice(0, 200)}`);
  });
  return page;
}

/** Keeps the person's sign-in for the next script. */
export async function keep(page) {
  fs.mkdirSync(STATE, { recursive: true });
  await page.context().storageState({ path: page.walk.stateFile });
}

/**
 * Ends the script. Every sign-in is kept first: the refresh token changes each time it is used, so a script
 * that ends without keeping it leaves the next one signed out.
 */
export async function done() {
  for (const page of opened.splice(0)) {
    if (!page.isClosed()) await keep(page).catch(() => {});
  }
  await browser?.close();
  browser = undefined;
  converter = undefined;
}

async function settle(page) {
  await page.waitForLoadState("networkidle", { timeout: 8000 }).catch(() => {});
  await page.waitForTimeout(300);
}

let converter;

// WebP is about a third smaller than JPEG for these pages; Chromium does the conversion on a canvas.
async function toWebp(png, quality) {
  converter ??= await (await browser.newContext()).newPage();
  const encoded = await converter.evaluate(
    async ({ data, quality }) => {
      const image = new Image();
      image.src = `data:image/png;base64,${data}`;
      await image.decode();
      const canvas = document.createElement("canvas");
      canvas.width = image.naturalWidth;
      canvas.height = image.naturalHeight;
      canvas.getContext("2d").drawImage(image, 0, 0);
      return canvas.toDataURL("image/webp", quality).split(",")[1];
    },
    { data: png.toString("base64"), quality },
  );
  return Buffer.from(encoded, "base64");
}

// A long page is photographed in a window as tall as the page (up to `maxScreens` windows), not stitched:
// stitching draws a bar that sticks to the bottom of the window across the middle of the picture.
// A card that loads late makes the page longer after it was measured, so it is measured again in the tall window.
async function capture(page, file, size, { viewportOnly, maxScreens }, quality) {
  const options = { type: "png", animations: "disabled" };
  const measure = () => page.evaluate(() => document.documentElement.scrollHeight);
  const pageHeight = await measure();
  let png;
  if (viewportOnly || pageHeight <= size.height + 4) {
    png = await page.screenshot(options);
  } else {
    const limit = Math.round(size.height * maxScreens);
    let height = 0;
    for (let needed = Math.min(pageHeight, limit); needed > height; needed = Math.min(await measure(), limit)) {
      height = needed;
      await page.setViewportSize({ width: size.width, height });
      await page.waitForTimeout(200);
    }
    png = await page.screenshot(options);
    await page.setViewportSize(size);
  }
  fs.writeFileSync(file, await toWebp(png, quality));
}

/**
 * A screenshot of the step at both widths, as `img/desktop/<id>.webp` and `img/phone/<id>.webp`, and a line in
 * the manifest. A long page is cut at `maxScreens` heights of the window; `viewportOnly` keeps to what the
 * person sees without scrolling (use it for a sheet or a dialog over the page).
 */
export async function shot(page, id, note, { viewportOnly = false, maxScreens = 2.2, only } = {}) {
  await settle(page);
  const options = { viewportOnly, maxScreens };
  for (const [width, size] of [["desktop", DESKTOP], ["phone", PHONE]]) {
    if (only && only !== width) continue;
    const folder = path.join(OUT, width);
    fs.mkdirSync(folder, { recursive: true });
    if (width === "phone" && page.viewportSize().width !== PHONE.width) {
      await page.setViewportSize(PHONE);
      await page.waitForTimeout(250);
    }
    await capture(page, path.join(folder, `${id}.webp`), size, options, width === "phone" ? 0.62 : 0.55);
  }
  if (only !== "phone") {
    await page.setViewportSize(DESKTOP);
    await page.waitForTimeout(150);
  }
  const line = { id, person: page.walk.person, note, only, url: page.url().replace(SITE, ""), at: new Date().toISOString() };
  fs.appendFileSync(path.join(OUT, "manifest.jsonl"), JSON.stringify(line) + "\n");
  console.log(`  shot ${id}  ${line.url}`);
}

/** The page as a screen reader meets it: roles and names. Printed for whoever writes the next step. */
export async function outline(page, { max = 4000, root = "body" } = {}) {
  await settle(page);
  const text = await page.locator(root).first().ariaSnapshot();
  console.log(`--- ${page.url().replace(SITE, "")}`);
  console.log(text.length > max ? `${text.slice(0, max)}\n… (${text.length - max} more characters)` : text);
}

/** Runs the steps; when one fails, says which and prints the page, so the script can be corrected. */
export async function steps(page, run) {
  try {
    await run();
  } catch (error) {
    console.log(`FAILED: ${error.message.split("\n").slice(0, 6).join("\n")}`);
    await outline(page, { max: 1800, root: "main" }).catch(() => {});
    await shot(page, `failed-${page.walk.person}`, "where the script stopped", { only: "desktop" }).catch(() => {});
    process.exitCode = 1;
  }
}

/** The newest sign-in code sent to the phone, from the Development-only inbox (never real outside local). */
export async function codeFor(phone) {
  for (let attempt = 0; attempt < 20; attempt++) {
    const inbox = await (await fetch(`${API}/dev/otp-inbox`)).json();
    const found = Array.isArray(inbox)
      ? inbox.filter((entry) => JSON.stringify(entry).includes(phone)).at(-1)
      : inbox[`+91${phone}`] ?? inbox[phone];
    const code = typeof found === "string" ? found : found?.code ?? found?.Code;
    if (code) return code;
    await new Promise((resolve) => setTimeout(resolve, 300));
  }
  throw new Error(`no code for ${phone} in the inbox`);
}

/** Step 1 of sign-in, in the sheet or on the page: number, both ticks, Send code. */
export async function askForCode(page, phone) {
  await page.getByLabel("Mobile number").fill(phone);
  await page.getByRole("checkbox", { name: /Terms of Use/ }).check();
  await page.getByRole("checkbox", { name: "I am 18 or older" }).check();
  await page.getByRole("button", { name: "Send code" }).click();
  await page.getByLabel("6-digit code").waitFor();
}

/** Step 2: the code from the inbox. Returns what the API answered (the person's id is in it). */
export async function giveCode(page, phone) {
  await page.getByLabel("6-digit code").fill(await codeFor(phone));
  const answer = page.waitForResponse(
    (response) => response.url().endsWith("/v1/auth/otp/verify") && response.status() === 200,
    { timeout: 15000 },
  );
  await page.getByRole("button", { name: "Verify and sign in" }).click();
  return (await answer).json();
}

/** Signs the person in on the sign-in page and lands on `returnTo`. */
export async function signIn(page, phone, returnTo = "/en") {
  await page.goto(`${SITE}/en/signin?returnTo=${encodeURIComponent(returnTo)}`);
  await askForCode(page, phone);
  const answer = await giveCode(page, phone);
  await page.waitForURL((url) => !url.pathname.endsWith("/signin"), { timeout: 15000 });
  await keep(page);
  return answer;
}

/** Opens the person's browser, signing in first when no sign-in is kept or the kept one has ended. */
export async function openAs(person, phone, returnTo = "/en", options = {}) {
  const page = await open(person, options);
  await page.goto(`${SITE}${returnTo}`);
  await settle(page);
  const isGuest =
    (await page.getByRole("link", { name: /^Sign in/ }).count()) > 0 ||
    page.url().includes("/signin");
  if (isGuest) {
    await signIn(page, phone, returnTo);
    // The page renews the session as it loads: leaving before it is done loses the new cookie, and signs out.
    await settle(page);
    await keep(page);
  }
  return page;
}

/**
 * Made-up files to upload as proof: a shop-board photo, a photo of tools for someone who has no shop, and a
 * one-page licence, drawn here so that no real document is ever in the repository.
 */
export async function sampleFiles(page) {
  const folder = path.join(STATE, "files");
  const photo = path.join(folder, "shop-board.jpg");
  const tools = path.join(folder, "tools.jpg");
  const licence = path.join(folder, "trade-licence.pdf");
  const files = { photo, tools, licence };
  if (Object.values(files).every((file) => fs.existsSync(file))) return files;
  fs.mkdirSync(folder, { recursive: true });
  const sheet = await page.context().newPage();
  await sheet.setViewportSize({ width: 900, height: 600 });
  await sheet.setContent(
    `<body style="margin:0;display:grid;place-items:center;height:100vh;background:#f4b400;font:700 64px sans-serif">
       <div style="text-align:center">SRI BALAJI ELECTRICALS<br><span style="font:400 28px sans-serif">
       Sample shop board for the walkthrough</span></div></body>`,
  );
  await sheet.screenshot({ path: photo, type: "jpeg", quality: 80 });
  await sheet.setContent(
    `<body style="margin:0;display:grid;place-items:center;height:100vh;background:#8fb8a8;font:700 64px sans-serif">
       <div style="text-align:center">WRENCH, PIPES, TAPS<br><span style="font:400 28px sans-serif">
       Sample photo of tools for the walkthrough</span></div></body>`,
  );
  await sheet.screenshot({ path: tools, type: "jpeg", quality: 80 });
  await sheet.setContent(
    `<body style="font:16px sans-serif;padding:48px"><h1>Sample trade licence</h1>
       <p>Made for the workflow walkthrough. Not a real document.</p></body>`,
  );
  await sheet.pdf({ path: licence, format: "A4" });
  await sheet.close();
  return files;
}

/** The 6-digit code an authenticator app shows for a base32 secret (RFC 6238: SHA-1, 30 s). */
export async function authenticatorCode(secret, at = Date.now()) {
  const { createHmac } = await import("node:crypto");
  const alphabet = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
  let bits = "";
  for (const letter of secret.replace(/[\s=-]/g, "").toUpperCase()) {
    bits += alphabet.indexOf(letter).toString(2).padStart(5, "0");
  }
  const key = Buffer.from(bits.match(/.{8}/g).map((byte) => parseInt(byte, 2)));
  const counter = Buffer.alloc(8);
  counter.writeBigUInt64BE(BigInt(Math.floor(at / 30000)));
  const digest = createHmac("sha1", key).update(counter).digest();
  const offset = digest[digest.length - 1] & 15;
  const number = (digest.readUInt32BE(offset) & 0x7fffffff) % 1_000_000;
  return String(number).padStart(6, "0");
}

/** With WALK_DEBUG=1, writes the page's outline to `<out>/outlines/<name>.txt` for whoever writes the next step. */
export async function note(page, name, root = "main") {
  if (!process.env.WALK_DEBUG) return;
  await settle(page);
  const folder = path.join(OUT, "outlines");
  fs.mkdirSync(folder, { recursive: true });
  const text = await page.locator(root).first().ariaSnapshot().catch((error) => `no ${root}: ${error.message}`);
  fs.writeFileSync(path.join(folder, `${name}.txt`), `${page.url()}\n${text}\n`);
}

/** Runs an ops command of the worker (`staff-role`, `staff-factor`) and returns what it printed. */
export async function ops(...parts) {
  const { execFileSync } = await import("node:child_process");
  const folder = process.env.WALK_WORKER_DIR;
  if (!folder) throw new Error("set WALK_WORKER_DIR to the built worker's folder (README, 'Before you run')");
  return execFileSync("dotnet", ["ItsNearby.Worker.dll", ...parts], { cwd: folder, encoding: "utf8" });
}

const FROM = Number(process.argv.find((part) => part.startsWith("--from="))?.slice(7) ?? 0);
let stopped = false;

/**
 * One numbered part of a journey. `--from=3` starts a script at its part 3, after a failure there: the parts
 * before it changed data and can't be repeated. A part that fails prints the page and stops the script.
 */
export async function part(number, page, run) {
  if (stopped) return;
  if (number < FROM) {
    console.log(`  (part ${number} skipped)`);
    return;
  }
  try {
    await run();
  } catch (error) {
    stopped = true;
    console.log(`FAILED in part ${number}: ${error.message.split("\n").slice(0, 6).join("\n")}`);
    await outline(page, { max: 1800, root: "main" }).catch(() => {});
    await shot(page, `failed-${page.walk.person}`, "where the script stopped", { only: "desktop" }).catch(() => {});
    process.exitCode = 1;
  }
}

/** Does the steps at the phone width, for what only a narrow window has (a Filters button, a menu). */
export async function atPhoneWidth(page, run) {
  await page.setViewportSize(PHONE);
  await page.waitForTimeout(300);
  try {
    await run();
  } finally {
    await page.setViewportSize(DESKTOP);
    await page.waitForTimeout(200);
  }
}
