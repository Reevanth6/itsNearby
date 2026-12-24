import { nameOf, problemOf } from "./describe";
import { callTemplate, PAGES, readable, typedInAddress, UNKNOWN_PAGE } from "./pages";
import { releaseId } from "./release";
import type { AnswerCode } from "./unreadable";

// The web server's own faults (ST-088 design §4, architect A-3): a page it couldn't render, or an
// answer of our API it couldn't get. They go straight to Grafana's OTLP address, not through our
// API, which may be what is down, in the browser's allow-listed shape: never the message, an
// address or a visitor. Always one JSON line on the console too. No more than one a minute for each.

export type ServerFault = {
  kind: "server" | "api-call" | "unreadable-answer";
  route?: string;
  name?: string;
  problem?: string;
  symbol?: string;
  /** What Next.js was rendering, from its own list. */
  during?: string;
  /** The API path, its ids as {id}. */
  call?: string;
  /** 0: no answer. */
  status?: number;
  /** Which of our answers couldn't be read. */
  code?: AnswerCode;
};

const EVERY_MS = 60_000;
const MAX_KEPT = 200;
const MAX_WAITING = 200;
const SEND_EVERY_MS = 2_000;
const SEND_TIMEOUT_MS = 5_000;
const RENDERING = new Set(["render", "route", "action", "middleware", "proxy"]);
const WARNING = 13; // OpenTelemetry's severity number

type Kept = {
  /** When each line was last told. */
  lastTold: Map<string, number>;
  waiting: { line: string; at: number }[];
  timer?: unknown;
};
/** On globalThis, as Next.js gives instrumentation.ts a copy of this module of its own. */
const shared = globalThis as { itsNearbyFaults?: Kept };
const kept = (): Kept => (shared.itsNearbyFaults ??= { lastTold: new Map(), waiting: [] });

/** From `onRequestError`: `path` is the address asked for, only looked through, never sent. */
export function reportServerError(error: unknown, path: string, routePath: string, type: string) {
  const failure = error instanceof Error ? error : new Error();
  report({
    kind: "server",
    route: pageOfRoute(routePath),
    name: nameOf(failure),
    ...problemOf(failure, [typedInAddress(path)]),
    during: RENDERING.has(type) ? type : "other",
  });
}

/** A read the page went on without: it shows "couldn't load", and nobody else would know. */
export function reportFailedRead(path: string, status: number): void {
  report({ kind: "api-call", call: callTemplate(path), status });
}

/** An answer of our API in a shape the page doesn't know, read while drawing it here. */
export function reportUnreadableOnServer(code: AnswerCode): void {
  report({ kind: "unreadable-answer", code });
}

/** For tests: a server that has just started. */
export function forgetServerFaults(): void {
  clearInterval(shared.itsNearbyFaults?.timer as number | undefined);
  shared.itsNearbyFaults = undefined;
}

function report(fault: ServerFault) {
  const line = JSON.stringify(fault);
  const now = Date.now();
  const { lastTold, waiting } = kept();
  if (now - (lastTold.get(line) ?? Number.NEGATIVE_INFINITY) < EVERY_MS) return;
  if (lastTold.size >= MAX_KEPT) lastTold.clear(); // bounded; at worst a line comes twice
  lastTold.set(line, now);
  console.warn("Web server fault", line);
  // Only kept here: a request made while a page is drawn would turn a static page into a dynamic
  // one, and Next.js would stop drawing it (review M-2). `startSending`'s timer sends it.
  if (waiting.length < MAX_WAITING) waiting.push({ line, at: now });
}

/**
 * When the web server starts, outside any page's drawing. In each of Next.js's runtimes, as the
 * middleware's has a memory of its own, and its faults wait there.
 */
export function startSending(): void {
  if (!process.env.OTEL_EXPORTER_OTLP_ENDPOINT || kept().timer !== undefined) return;
  const timer: unknown = setInterval(() => void sendWaiting(), SEND_EVERY_MS);
  kept().timer = timer;
  // It must not keep a server that is stopping alive. The middleware's timer is a plain number.
  (timer as { unref?: () => void }).unref?.();
}

async function sendWaiting(): Promise<void> {
  const lines = kept().waiting.splice(0);
  if (lines.length === 0) return;
  const endpoint = process.env.OTEL_EXPORTER_OTLP_ENDPOINT as string;
  try {
    const response = await fetch(`${endpoint.replace(/\/$/, "")}/v1/logs`, {
      method: "POST",
      cache: "no-store",
      headers: {
        "Content-Type": "application/json",
        ...headersFrom(process.env.OTEL_EXPORTER_OTLP_HEADERS),
      },
      body: JSON.stringify(logRecords(lines)),
      signal: AbortSignal.timeout(SEND_TIMEOUT_MS),
    });
    // A wrong key answers 401, which `fetch` doesn't throw. The lines are on the console already.
    if (!response.ok) console.warn("Web server faults not sent", response.status);
    await response.body?.cancel();
  } catch (error) {
    console.warn("Web server faults not sent", error instanceof Error ? error.name : "");
  }
}

/** The lines in OTLP's JSON encoding. */
function logRecords(lines: Kept["waiting"]) {
  const text = (value: string) => ({ stringValue: value });
  return {
    resourceLogs: [
      {
        resource: {
          attributes: [
            { key: "service.name", value: text("itsnearby-web") },
            { key: "service.version", value: text(releaseId(process.env.NEXT_PUBLIC_RELEASE)) },
          ],
        },
        scopeLogs: [
          {
            scope: { name: "itsnearby.web" },
            logRecords: lines.map(({ line, at }) => ({
              timeUnixNano: `${at}000000`,
              severityNumber: WARNING,
              severityText: "WARN",
              body: text(`Web server fault ${line}`),
            })),
          },
        ],
      },
    ],
  };
}

/** OpenTelemetry's `key=value,key=value`, the values percent-encoded. */
function headersFrom(setting: string | undefined): Record<string, string> {
  const pairs = (setting ?? "").split(",").filter((pair) => pair.includes("="));
  return Object.fromEntries(
    pairs.map((pair) => {
      const at = pair.indexOf("=");
      return [pair.slice(0, at).trim(), readable(pair.slice(at + 1).trim())];
    }),
  );
}

/** `/(console)/admin/page` or `/[locale]/search` as the template our lists hold. */
function pageOfRoute(routePath: string): string {
  const parts = routePath
    .split("/")
    .filter((part) => part !== "" && !part.startsWith("(") && part !== "page");
  const page = `/${parts.join("/")}`;
  return (PAGES as readonly string[]).includes(page) ? page : UNKNOWN_PAGE;
}
