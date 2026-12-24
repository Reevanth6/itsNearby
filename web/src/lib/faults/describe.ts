// What a fault says of itself (ST-088 design §3, DEC-080): its type, the kind of failure and the
// name in our code, and the places in our own scripts. The message itself is never kept: it can
// hold what someone typed. The API checks every field again (ClientErrorRules).

import { typedInAddress } from "./pages";

export type FaultFrame = { file: string; line: number; column: number };

export type FaultDescription = {
  name: string;
  reactCode?: number;
  problem?: string;
  symbol?: string;
  frames: FaultFrame[];
};

const OTHER = "other";
const NAMES = new Set([
  "Error",
  "TypeError",
  "ReferenceError",
  "RangeError",
  "SyntaxError",
  "URIError",
  "EvalError",
  "AggregateError",
  "DOMException",
  "ChunkLoadError",
  "ApiError",
]);

/** The engines' own words for a failure, and which part of them is a name in our code. */
const PROBLEMS: readonly { problem: string; says: RegExp }[] = [
  { problem: "read-of-undefined", says: /^Cannot read propert.* \(reading '([^']+)'\)$/ },
  {
    problem: "read-of-undefined",
    says: /^(?:undefined|null) is not an object \(evaluating '(.+)'\)$/,
  },
  { problem: "read-of-undefined", says: /^can't access property "([^"]+)"/ },
  { problem: "read-of-undefined", says: /^(\S+) is (?:undefined|null)$/ },
  { problem: "read-of-undefined", says: /^Cannot destructure property '([^']+)' of / },
  { problem: "set-of-undefined", says: /^Cannot set propert.* \(setting '([^']+)'\)$/ },
  { problem: "not-a-function", says: /^(.+?) is not a function/ },
  { problem: "not-defined", says: /^(\S+) is not defined$/ },
  { problem: "not-defined", says: /^Can't find variable: (\S+)$/ },
  { problem: "not-iterable", says: /^(.+?) is not iterable/ },
  { problem: "chunk-failed", says: /^Loading (?:CSS )?chunk / },
  // Before "load-failed": Chrome's begins with the same words.
  {
    problem: "chunk-failed",
    says: /^(?:Failed to fetch|error loading) dynamically imported module|^Importing a module script failed/,
  },
  { problem: "load-failed", says: /^(?:Failed to fetch|Load failed|NetworkError when )/ },
  { problem: "too-deep", says: /^(?:Maximum call stack size exceeded|too much recursion)/ },
];

/** React's numbers for a page whose server and browser versions differ. */
const HYDRATION_CODES = new Set([418, 419, 421, 422, 423, 425]);
const REACT_CODE = /^Minified React error #(\d{1,4});/;

const MAX_FRAMES = 10;
const MAX_SYMBOL_DIGITS = 4;
const STATIC_FILES = "/_next/static/";
/** Brackets are part of an address here: the consoles' scripts are in a folder `(console)`. */
const PLACE = /(https?:\/\/\S+?):(\d{1,8}):(\d{1,8})/g;
/** As the API has it: a script Next.js built, which ends in its content's hash. */
const OUR_FILE =
  /^chunks\/(app\/([a-zA-Z[\]()-]{1,30}\/){0,10})?[a-z0-9-]{1,24}[.-][0-9a-f]{16}\.js$/;

/** `typed`: what the person may have written, which a report must not hold. */
export function describeFault(error: unknown, typed: readonly string[]): FaultDescription {
  if (!(error instanceof Error)) return { name: OTHER, frames: [] };
  const reactCode = reactCodeOf(error);
  const { problem, symbol } = problemOf(error, typed);
  return {
    name: nameOf(error),
    ...(reactCode > 0 && { reactCode }),
    ...(problem !== undefined && { problem }),
    ...(symbol !== undefined && { symbol }),
    frames: framesOf(error.stack ?? ""),
  };
}

const reactCodeOf = (error: Error) => Number(REACT_CODE.exec(error.message)?.[1] ?? 0);

export function nameOf(error: Error): string {
  // Its own name is the kind of refusal, such as NotAllowedError.
  if (error instanceof DOMException) return "DOMException";
  return NAMES.has(error.name) ? error.name : OTHER;
}

/**
 * The kind of failure, and the name in our code it is about. `typed` is what the person may have
 * written: `labels[query]` on a missing object gives "reading 'plumber'", the word and not a name of
 * ours (security review C-3), so a name found in it is left out.
 */
export function problemOf(
  error: Error,
  typed: readonly string[],
): { problem?: string; symbol?: string } {
  if (HYDRATION_CODES.has(reactCodeOf(error))) return { problem: "hydration" };
  if (error.name === "ChunkLoadError") return { problem: "chunk-failed" };
  for (const { problem, says } of PROBLEMS) {
    const match = says.exec(error.message);
    if (match !== null) return { problem, symbol: symbolOf(match[1], typed) };
  }
  return {};
}

/** The last name of `branch.offers.map`; none for a computed one, or one the person typed. */
function symbolOf(expression: string | undefined, typed: readonly string[]): string | undefined {
  const name = /(?:^|\.)([a-zA-Z_$][a-zA-Z0-9_$]{0,39})$/.exec(expression ?? "")?.[1];
  if (name === undefined || name.replace(/\D/g, "").length > MAX_SYMBOL_DIGITS) return undefined;
  const word = name.toLowerCase();
  return typed.some((text) => text.toLowerCase().includes(word)) ? undefined : name;
}

/** What is typed on this page now: in its address, and in every field. */
export function typedTexts(): string[] {
  const fields = document.querySelectorAll<HTMLInputElement | HTMLTextAreaElement>(
    "input, textarea",
  );
  const { pathname, search, hash } = window.location;
  return [typedInAddress(pathname + search + hash), ...[...fields].map((field) => field.value)];
}

/** The places in our own scripts; a browser extension's, or another site's, say nothing here. */
function framesOf(stack: string): FaultFrame[] {
  const frames: FaultFrame[] = [];
  for (const [, url, line, column] of stack.matchAll(PLACE)) {
    const file = ownFileOf(url as string);
    if (file === null) continue;
    frames.push({ file, line: Number(line), column: Number(column) });
    if (frames.length === MAX_FRAMES) break;
  }
  return frames;
}

function ownFileOf(address: string): string | null {
  try {
    const url = new URL(address);
    if (url.origin !== window.location.origin || !url.pathname.startsWith(STATIC_FILES))
      return null;
    const file = decodeURIComponent(url.pathname.slice(STATIC_FILES.length));
    return OUR_FILE.test(file) ? file : null;
  } catch {
    return null;
  }
}
