import { apiBaseUrl } from "@/lib/api";
import { currentAccessToken } from "@/lib/auth";
import { describeFault, typedTexts, type FaultDescription } from "./describe";
import { pageOf } from "./pages";
import { releaseId } from "./release";
import { recentFailedCall, stepsNow } from "./steps";
import { onUnreadable, type AnswerCode } from "./unreadable";

// Tells our API that something failed in this browser (ST-088 design §3, §4; DEC-080, ADR-18): what
// and where, never the message, an address or who it was. It never throws and never reports itself.

export type FaultKind = "render" | "script" | "promise" | "unreadable-answer";

const MAX_REPORTS_PER_PAGE = 5;
const SMALL_BELOW_PX = 640;
const MEDIUM_BELOW_PX = 1024;
const MAX_SECONDS = 86_400;

/** Off until the page's watcher starts, so nothing is sent from the server or a component's test. */
let isWatching = false;
let sent = new Set<string>();

export function startReporting(): void {
  isWatching = true;
  onUnreadable(reportAnswer);
}

export function stopReporting(): void {
  isWatching = false;
  onUnreadable(null);
  sent = new Set();
}

/** A new page may report again; what failed on the last one is told once. */
export function startPage(): void {
  sent = new Set();
}

/**
 * A fault that was thrown. One with none of our places in it (an extension's, say) isn't ours to
 * hear, except on our error screen, which only our own pages reach. `typedBefore` is what was typed
 * on a page that is gone by now.
 */
export function reportFault(
  kind: Exclude<FaultKind, "unreadable-answer">,
  error: unknown,
  typedBefore: readonly string[] = [],
): void {
  attempt(() => {
    // The server has reported its own (instrumentation.ts); the browser gets only its digest.
    if (error instanceof Error && "digest" in error) return;
    if (error instanceof Error && error.name === "AbortError") return;
    const fault = describeFault(error, [...typedBefore, ...typedTexts()]);
    if (kind !== "render" && fault.frames.length === 0) return;
    send(kind, fault);
  });
}

/** An answer of our API in a shape this page doesn't know: there is no error to describe. */
function reportAnswer(code: AnswerCode): void {
  attempt(() => send("unreadable-answer", { name: "other", frames: [] }, code));
}

function attempt(report: () => void) {
  if (!isWatching) return;
  try {
    report();
  } catch {
    // Reporting must not add a second failure to the first.
  }
}

function send(kind: FaultKind, fault: FaultDescription, code?: AnswerCode) {
  const route = pageOf(window.location.pathname);
  const key = JSON.stringify([kind, route, code, fault]);
  if (!navigator.onLine || sent.has(key) || sent.size >= MAX_REPORTS_PER_PAGE) return;
  sent.add(key);
  const now = Date.now();
  const correlationId = recentFailedCall(now);
  const locale = document.documentElement.lang;
  const body = {
    kind,
    route,
    release: releaseId(process.env.NEXT_PUBLIC_RELEASE),
    ...fault,
    ...(code !== undefined && { code }),
    ...(correlationId !== null && { correlationId }),
    steps: stepsNow().map(({ kind: step, what, status, at }) => ({
      kind: step,
      what,
      ...(status !== undefined && { status }),
      secondsBefore: Math.min(MAX_SECONDS, Math.max(0, Math.round((now - at) / 1000))),
    })),
    screen: screenSize(window.innerWidth),
    ...((locale === "en" || locale === "kn") && { locale }),
    isOnline: true,
    isSignedIn: currentAccessToken() !== null,
  };
  // No cookie and no token: the report isn't to say who it was. keepalive outlives the page.
  fetch(`${apiBaseUrl()}/v1/events/client-error`, {
    method: "POST",
    keepalive: true,
    credentials: "omit",
    headers: { "Content-Type": "application/json" },
    body: JSON.stringify(body),
  }).catch(() => undefined);
}

function screenSize(width: number): "small" | "medium" | "large" {
  if (width < SMALL_BELOW_PX) return "small";
  return width < MEDIUM_BELOW_PX ? "medium" : "large";
}
