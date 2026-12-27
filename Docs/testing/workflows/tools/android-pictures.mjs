// Turns the Android walkthrough's PNGs into WebP, as the web pictures are (about a third of the size).
//   node ../Docs/testing/workflows/tools/android-pictures.mjs <folder with the PNGs> [<folder for the WebPs>]
import { createRequire } from "node:module";
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const require = createRequire(path.join(process.cwd(), "walkthrough.cjs"));
const { chromium } = require("@playwright/test");
const here = path.dirname(fileURLToPath(import.meta.url));
const from = path.resolve(process.argv[2] ?? path.join(here, "..", "img", "android"));
const to = path.resolve(process.argv[3] ?? from);

const browser = await chromium.launch();
const page = await browser.newPage();
fs.mkdirSync(to, { recursive: true });
for (const name of fs.readdirSync(from).filter((file) => file.endsWith(".png"))) {
  const data = fs.readFileSync(path.join(from, name)).toString("base64");
  const encoded = await page.evaluate(async (png) => {
    const image = new Image();
    image.src = `data:image/png;base64,${png}`;
    await image.decode();
    const canvas = document.createElement("canvas");
    canvas.width = image.naturalWidth;
    canvas.height = image.naturalHeight;
    canvas.getContext("2d").drawImage(image, 0, 0);
    return canvas.toDataURL("image/webp", 0.62).split(",")[1];
  }, data);
  fs.writeFileSync(path.join(to, name.replace(/\.png$/, ".webp")), Buffer.from(encoded, "base64"));
  if (to === from) fs.unlinkSync(path.join(from, name));
}
for (const name of fs.readdirSync(from).filter((file) => file.endsWith(".json"))) {
  if (to !== from) fs.copyFileSync(path.join(from, name), path.join(to, name));
}
await browser.close();
console.log(`pictures in ${to}`);
