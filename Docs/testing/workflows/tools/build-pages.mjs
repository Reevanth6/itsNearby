// Writes the journey pages (../W-01-….md, ../A-01-….md) from the step text in journeys/*.txt and the pictures
// the walkthrough scripts took (../img). It refuses to write when a picture has no step or a step no picture,
// so a screen can't be in the folder and missing from the pages.
//
//   node Docs/testing/workflows/tools/build-pages.mjs           write the pages and the README's list
//   node Docs/testing/workflows/tools/build-pages.mjs --check   write nothing; fail if they would change
//
// A journey file: `key: value` lines (title, file, who, before, script, about, client), then sections that
// start with `== Heading`, then one line a step:  picture id | what to do | what to see | known problems
// An empty "what to see" takes the note the script gave the picture.
import fs from "node:fs";
import path from "node:path";
import { fileURLToPath } from "node:url";

const here = path.dirname(fileURLToPath(import.meta.url));
const root = path.join(here, "..");
const isCheck = process.argv.includes("--check");
const problems = [];

/** The pictures of the web journeys, by id: who, the script's note, the address, and whether one width only. */
function webPictures() {
  const pictures = new Map();
  const file = path.join(root, "img", "manifest.jsonl");
  for (const line of fs.readFileSync(file, "utf8").split("\n").filter(Boolean)) {
    const row = JSON.parse(line);
    pictures.set(row.id, row);
  }
  return pictures;
}

/** The pictures of the Android journeys, by id. */
function androidPictures() {
  const pictures = new Map();
  const folder = path.join(root, "img", "android");
  for (const name of fs.readdirSync(folder).filter((file) => file.endsWith(".json"))) {
    for (const row of JSON.parse(fs.readFileSync(path.join(folder, name), "utf8"))) pictures.set(row.id, row);
  }
  return pictures;
}

function readJourney(file) {
  const journey = { source: path.basename(file), sections: [] };
  for (const raw of fs.readFileSync(file, "utf8").split("\n")) {
    const line = raw.trim();
    if (line === "") continue;
    if (line.startsWith("== ")) {
      journey.sections.push({ heading: line.slice(3).trim(), steps: [] });
    } else if (journey.sections.length === 0) {
      const at = line.indexOf(":");
      journey[line.slice(0, at).trim()] = line.slice(at + 1).trim();
    } else {
      const [id, action = "", see = "", known = ""] = line.split("|").map((part) => part.trim());
      journey.sections.at(-1).steps.push({ id, action, see, known });
    }
  }
  for (const key of ["title", "file", "who", "before", "script", "about"]) {
    if (!journey[key]) problems.push(`${journey.source}: no "${key}:" line`);
  }
  return journey;
}

/** An address without the ids that differ on every run. */
function plainAddress(address) {
  return address
    .replace(/-[0-9a-f]{8}-[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/g, "-{id}")
    .replace(/[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}/g, "{id}")
    .replace(/([?&](?:lat|lon)=)[0-9.]+/g, "$1…");
}

/** "UX-13, BUG-046" with each name a link. */
function knownLinks(known) {
  return known
    .split(",")
    .map((name) => name.trim())
    .filter(Boolean)
    .map((name) =>
      name.startsWith("UX-")
        ? `[${name}](ux-review.md#${name.toLowerCase()})`
        : `[${name}](../../delivery/bugs.md)`,
    )
    .join(", ");
}

function pictureExists(...parts) {
  return fs.existsSync(path.join(root, "img", ...parts));
}

function stepText(journey, step, number, pictures) {
  const picture = pictures.get(step.id);
  const lines = [`### Step ${number}`, ""];
  lines.push(`- **Do:** ${step.action}`);
  lines.push(`- **See:** ${step.see || picture.note}`);
  if (journey.client === "android") {
    lines.push(`- **Picture:** \`${step.id}\``);
  } else {
    lines.push(`- **Address:** \`${plainAddress(picture.url)}\` · **As:** ${picture.person} · **Picture:** \`${step.id}\``);
  }
  if (step.known) lines.push(`- **Known problems:** ${knownLinks(step.known)}`);
  lines.push("");
  if (journey.client === "android") {
    if (!pictureExists("android", `${step.id}.webp`)) problems.push(`${step.id}: no picture in img/android`);
    lines.push(`<img src="img/android/${step.id}.webp" width="300" alt="${step.id}">`);
  } else {
    const hasDesktop = picture.only !== "phone";
    const hasPhone = picture.only !== "desktop";
    if (hasDesktop && !pictureExists("desktop", `${step.id}.webp`)) problems.push(`${step.id}: no picture in img/desktop`);
    if (hasPhone && !pictureExists("phone", `${step.id}.webp`)) problems.push(`${step.id}: no picture in img/phone`);
    const desktop = hasDesktop ? `<img src="img/desktop/${step.id}.webp" width="620" alt="${step.id}, desktop">` : "Only a phone-width window has this.";
    const phone = hasPhone ? `<img src="img/phone/${step.id}.webp" width="230" alt="${step.id}, phone width">` : "Only a wide window has this.";
    lines.push("| Desktop, 1280 px wide | Phone width, 412 px |", "|---|---|", `| ${desktop} | ${phone} |`);
  }
  lines.push("");
  return lines.join("\n");
}

function pageText(journey, pictures) {
  const script = journey.script.includes("/") ? journey.script : `Docs/testing/workflows/tools/${journey.script}`;
  const out = [
    `<!-- Written by tools/build-pages.mjs from tools/journeys/${journey.source} and the pictures in img/. Change those and run it again; don't edit this page. -->`,
    "",
    `# ${journey.title}`,
    "",
    journey.about,
    "",
    `- **Who:** ${journey.who}`,
    `- **Before:** ${journey.before}`,
    `- **Script that takes the pictures:** \`${script}\``,
    "",
    "[All journeys](README.md) · [What the review found](ux-review.md)",
    "",
  ];
  let number = 0;
  for (const section of journey.sections) {
    out.push(`## ${section.heading}`, "");
    for (const step of section.steps) {
      number += 1;
      if (!pictures.has(step.id)) {
        problems.push(`${journey.source}: step ${step.id} has no picture in the list`);
        continue;
      }
      if (!step.action) problems.push(`${journey.source}: step ${step.id} doesn't say what to do`);
      out.push(stepText(journey, step, number, pictures));
    }
  }
  return { text: out.join("\n").replace(/\n{3,}/g, "\n\n").trimEnd() + "\n", steps: number };
}

/** What would be written: [file, text], kept until every check has passed. */
const outputs = [];

const web = webPictures();
const android = androidPictures();
const journeys = fs
  .readdirSync(path.join(here, "journeys"))
  .filter((name) => name.endsWith(".txt"))
  // The web journeys first (w01 …), then the app's (a01 …).
  .sort((left, right) => (left[0] === right[0] ? left.localeCompare(right) : left[0] === "w" ? -1 : 1))
  .map((name) => readJourney(path.join(here, "journeys", name)));

// Every picture belongs to exactly one step.
const used = new Map();
for (const journey of journeys) {
  for (const step of journey.sections.flatMap((section) => section.steps)) {
    if (used.has(step.id)) problems.push(`${step.id} is in ${used.get(step.id)} and in ${journey.source}`);
    used.set(step.id, journey.source);
  }
}
for (const id of [...web.keys(), ...android.keys()]) {
  if (!used.has(id)) problems.push(`picture ${id} is in no journey: add a line for it to tools/journeys/`);
}

const rows = [];
for (const journey of journeys) {
  const { text, steps } = pageText(journey, journey.client === "android" ? android : web);
  outputs.push([path.join(root, `${journey.file}.md`), text]);
  const [name, ...rest] = journey.title.split(" · ");
  rows.push(`| [${name}](${journey.file}.md) | ${rest.join(" · ")} | ${journey.who} | ${steps} |`);
}

/** The README with the text between two marks replaced, or the README as it was when a mark is missing. */
function withBlock(text, name, block) {
  const start = `<!-- ${name}:start -->`;
  const end = `<!-- ${name}:end -->`;
  if (!text.includes(start) || !text.includes(end)) {
    problems.push(`README.md has no ${start} … ${end} block`);
    return text;
  }
  return `${text.slice(0, text.indexOf(start) + start.length)}\n${block}\n${text.slice(text.indexOf(end))}`;
}

/** Each web address the journeys opened, with the steps taken on it: where to look for a screen. */
function screensTable() {
  const steps = new Map();
  for (const [id, picture] of web) {
    const address = plainAddress(picture.url).replace(/\?.*$/, "");
    steps.set(address, [...(steps.get(address) ?? []), id.split("-").slice(0, 2).join("-")]);
  }
  const rows = [...steps.entries()]
    .sort(([left], [right]) => left.localeCompare(right))
    .map(([address, ids]) => `| \`${address}\` | ${ids.join(", ")} |`);
  return ["| Address | Steps |", "|---|---|", ...rows].join("\n");
}

// The README's two lists, between their marks.
const readme = path.join(root, "README.md");
if (fs.existsSync(readme)) {
  const journeysTable = ["| Journey | What it covers | Who | Steps |", "|---|---|---|---|", ...rows].join("\n");
  let text = fs.readFileSync(readme, "utf8");
  text = withBlock(text, "journeys", journeysTable);
  text = withBlock(text, "screens", screensTable());
  outputs.push([readme, text]);
} else {
  problems.push("README.md is missing");
}

const stale = outputs.filter(([file, text]) => !fs.existsSync(file) || fs.readFileSync(file, "utf8") !== text);
if (isCheck) {
  for (const [file] of stale) problems.push(`${path.relative(root, file)} is out of date: run build-pages.mjs`);
}
if (problems.length > 0) {
  console.error(problems.map((problem) => `  ${problem}`).join("\n"));
  console.error(`${problems.length} problem(s). Nothing was written.`);
  process.exit(1);
}
for (const [file, text] of stale) fs.writeFileSync(file, text);
console.log(
  `${journeys.length} journeys, ${used.size} steps: every picture has a step and every step a picture. ` +
    (isCheck ? "The pages are up to date." : `${stale.length} file(s) written.`),
);
