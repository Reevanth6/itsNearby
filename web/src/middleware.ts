import { NextResponse, type NextRequest } from "next/server";
import { isKannadaOffered } from "@/lib/offered-locales";
import {
  isEvidenceViewerPath,
  isFile,
  pagePolicy,
  type HeaderSettings,
} from "@/lib/security-headers";

// The legal pages and the grievance page are English only in R0 (Kannada deferred, DEC-047 Q1).
// Only these exact paths move: the target is fixed here, never taken from the request (architect 14).
const ENGLISH_ONLY_PATHS = new Set([
  "/legal/privacy",
  "/legal/terms",
  "/legal/grievance-officer",
  "/grievance",
]);

const settings: HeaderSettings = {
  apiBaseUrl: process.env.NEXT_PUBLIC_API_BASE_URL,
  uploadOrigin: process.env.NEXT_PUBLIC_EVIDENCE_UPLOAD_ORIGIN,
  isDevelopment: process.env.NODE_ENV === "development",
};

/** Customer paths without a language: bookmarks, typed addresses and old links (ARC-07.1). */
const PATH_WITHOUT_LANGUAGE = /^\/($|(search|signin|grievance)$|(account|b|c|legal)(\/|$))/;

/** Where every page is: a language, or a console, by its exact name. */
const PAGE_PATH = /^\/(en|kn|provider|admin)(\/|$)/;

/** No page has it, so `[locale]/[...rest]` answers it: 404, in English. */
const UNKNOWN_ADDRESS = "/en/404";

// Runs for every address but the built scripts, and decides here, not in its matcher: a file keeps
// the closed policy of next.config.ts, a path without its language moves, and anything else is a
// page or an address that isn't one, which a page says (ST-092 design §4).
export function middleware(req: NextRequest) {
  const { pathname, search } = req.nextUrl;
  if (isFile(pathname)) return NextResponse.next();
  if (pathname === "/kn" || pathname.startsWith("/kn/")) return kannadaPath(req);
  if (PAGE_PATH.test(pathname)) return asPage(req);
  // Before any page starts: one that sends its frame first, as the search does, has answered 200.
  if (!PATH_WITHOUT_LANGUAGE.test(pathname)) return asPage(req, UNKNOWN_ADDRESS);
  return NextResponse.redirect(
    // Keep the query: /search?q=… and /signin?returnTo=… must survive the redirect.
    new URL(`/${localeFor(req, pathname)}${pathname === "/" ? "" : pathname}${search}`, req.url),
  );
}

/**
 * While Kannada isn't offered every /kn page moves to the same page in English, so old and shared
 * links work (ST-096): 307, since browsers would keep a 308 after Kannada is back. The target
 * starts with /en, so it can't leave the site whatever the path holds.
 */
function kannadaPath(req: NextRequest): NextResponse {
  const { pathname, search } = req.nextUrl;
  const page = pathname.slice("/kn".length);
  const isEnglishOnly = ENGLISH_ONLY_PATHS.has(page);
  if (!isEnglishOnly && isKannadaOffered()) return asPage(req);
  return NextResponse.redirect(new URL(`/en${page}${search}`, req.url), isEnglishOnly ? 308 : 307);
}

/**
 * The page at the request's address, or at `insteadOf` it while the visitor's address stays.
 *
 * A fresh nonce per response: Next.js reads it from the request's policy and puts it on every
 * script it renders; the browser runs no other (Next.js "Content Security Policy" guide). A policy
 * that a visitor sends is written over.
 */
function asPage(req: NextRequest, insteadOf?: string): NextResponse {
  const nonce = btoa(crypto.randomUUID());
  const policy = pagePolicy(settings, nonce, isEvidenceViewerPath(req.nextUrl.pathname));
  const requestHeaders = new Headers(req.headers);
  requestHeaders.set("Content-Security-Policy", policy);
  const init = { request: { headers: requestHeaders } };
  const response =
    insteadOf === undefined
      ? NextResponse.next(init)
      : NextResponse.rewrite(new URL(insteadOf, req.url), init);
  response.headers.set("Content-Security-Policy", policy);
  return response;
}

function localeFor(req: NextRequest, pathname: string): "en" | "kn" {
  if (ENGLISH_ONLY_PATHS.has(pathname) || !isKannadaOffered()) return "en";
  return req.headers.get("accept-language")?.toLowerCase().startsWith("kn") ? "kn" : "en";
}

export const config = {
  // Everything but the built scripts and styles. What the browser fetches ahead isn't left out, as
  // Next.js's guide has it: a page drawn from that would have no nonce.
  matcher: ["/((?!_next/static/|_next/image).*)"],
};
