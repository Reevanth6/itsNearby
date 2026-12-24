import { reportUnreadableOnServer } from "./server";

// Said where an answer of our API has a shape this page doesn't know (ST-088 design §3, A-4): there
// is no error to catch. It doesn't import the browser's reporter, because server pages use those
// readers too and that brings the browser's session with it; the page's watcher listens instead.

/** Which of our answers (the API's ClientErrorRules.Codes). */
export type AnswerCode =
  | "search"
  | "suggestions"
  | "profile"
  | "offers"
  | "taxonomy"
  | "location"
  | "sign-in"
  | "provider"
  | "claims"
  | "admin"
  | "grievance";

let listener: ((code: AnswerCode) => void) | null = null;

export function onUnreadable(heard: ((code: AnswerCode) => void) | null): void {
  listener = heard;
}

export function reportUnreadable(code: AnswerCode): void {
  if (typeof window === "undefined") reportUnreadableOnServer(code);
  else listener?.(code);
}
