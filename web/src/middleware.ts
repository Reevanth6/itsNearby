import { NextResponse, type NextRequest } from "next/server";
import { isKannadaOffered } from "@/lib/offered-locales";
import {
  consolePolicy,
  isConsolePath,
  isEvidenceViewerPath,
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

// Customer pages live under /en or /kn (ARC-07.1). Bare paths redirect to the preferred locale.
// Console pages get their own nonce policy (ST-053 design §30.1 item 2).
export function middleware(req: NextRequest) {
  const { pathname, search } = req.nextUrl;
  if (isConsolePath(pathname)) return withConsolePolicy(req, pathname);
  if (pathname === "/kn" || pathname.startsWith("/kn/")) return kannadaPath(req);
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
  if (!isEnglishOnly && isKannadaOffered()) return NextResponse.next();
  return NextResponse.redirect(new URL(`/en${page}${search}`, req.url), isEnglishOnly ? 308 : 307);
}

/**
 * A fresh nonce per response: Next.js reads it from the request's policy and puts it on every
 * script it renders; the browser runs no other (Next.js "Content Security Policy" guide).
 */
function withConsolePolicy(req: NextRequest, pathname: string): NextResponse {
  const nonce = btoa(crypto.randomUUID());
  const policy = consolePolicy(settings, nonce, isEvidenceViewerPath(pathname));
  const requestHeaders = new Headers(req.headers);
  requestHeaders.set("Content-Security-Policy", policy);
  const response = NextResponse.next({ request: { headers: requestHeaders } });
  response.headers.set("Content-Security-Policy", policy);
  return response;
}

function localeFor(req: NextRequest, pathname: string): "en" | "kn" {
  if (ENGLISH_ONLY_PATHS.has(pathname) || !isKannadaOffered()) return "en";
  return req.headers.get("accept-language")?.toLowerCase().startsWith("kn") ? "kn" : "en";
}

export const config = {
  // "/" and customer paths without a locale, the Kannada paths, and the consoles (for their
  // policy); never assets or APIs.
  matcher: [
    "/",
    "/search",
    "/signin",
    "/b/:path*",
    "/c/:path*",
    "/legal/:path*",
    "/grievance",
    "/account/:path*",
    "/kn",
    "/kn/:path*",
    // In any letter case: next.config's `headers()` matches paths without regard to case, so a
    // `/Provider` it leaves out must get the console policy here, not none (security S-45).
    "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])",
    "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])/:path*",
  ],
};
