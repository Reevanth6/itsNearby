import { callTemplate, pageOf } from "./pages";

// What happened before a fault (ST-088 design §3, DEC-080): the last ten pages and API calls, in
// memory only, each by its template. Nothing leaves the browser unless something fails.

export type Step = { kind: "page" | "call"; what: string; status?: number; at: number };

const MAX_STEPS = 10;
/** A failure older than this didn't cause what just happened. */
const FAILED_CALL_MS = 60_000;
const CORRELATION_HEADER = "X-Correlation-Id";
const ONE_UUID = /^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$/i;

let steps: Step[] = [];
let failedCall: { correlationId: string; at: number } | null = null;

function note(step: Step) {
  steps = [...steps, step].slice(-MAX_STEPS);
}

export function notePage(pathname: string): void {
  note({ kind: "page", what: pageOf(pathname), at: Date.now() });
}

/**
 * `fetch` to our API, noted as a step in the browser: its path without the query and with every
 * id or slug as `{id}`, and how it ended (0: no answer). It answers and throws exactly as `fetch` does.
 */
export async function apiFetch(url: string, init?: RequestInit): Promise<Response> {
  if (typeof window === "undefined") return fetch(url, init);
  try {
    const response = await fetch(url, init);
    noteCall(url, response.status, response.headers?.get(CORRELATION_HEADER) ?? null);
    return response;
  } catch (error) {
    if (!isGivenUp(init?.signal)) noteCall(url, 0, null);
    throw error;
  }
}

/** The page gave the call up (a newer search, another page). One that ran out of time did fail. */
function isGivenUp(signal: AbortSignal | null | undefined): boolean {
  if (signal?.aborted !== true) return false;
  return (signal.reason as { name?: unknown } | undefined)?.name !== "TimeoutError";
}

function noteCall(url: string, status: number, correlationId: string | null) {
  const at = Date.now();
  note({ kind: "call", what: callTemplate(url.replace(/^https?:\/\/[^/]+/, "")), status, at });
  if (status >= 500 && correlationId !== null && ONE_UUID.test(correlationId)) {
    failedCall = { correlationId, at };
  }
}

export const stepsNow = (): readonly Step[] => steps;

/** The correlation id of a call that failed in the last minute, to find it in the API's log. */
export function recentFailedCall(now: number): string | null {
  return failedCall !== null && now - failedCall.at <= FAILED_CALL_MS
    ? failedCall.correlationId
    : null;
}

/** For tests: a new page load. */
export function forgetSteps(): void {
  steps = [];
  failedCall = null;
}
