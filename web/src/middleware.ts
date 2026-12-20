import { NextResponse, type NextRequest } from "next/server";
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
  if (pathname.startsWith("/kn/")) {
    const englishOnly = pathname.slice("/kn".length);
    // 308: permanent. Another /kn/legal/… path goes on to the router, which answers 404.
    return ENGLISH_ONLY_PATHS.has(englishOnly)
      ? NextResponse.redirect(new URL(`/en${englishOnly}${search}`, req.url), 308)
      : NextResponse.next();
  }
  return NextResponse.redirect(
    // Keep the query: /search?q=… and /signin?returnTo=… must survive the redirect.
    new URL(`/${localeFor(req, pathname)}${pathname === "/" ? "" : pathname}${search}`, req.url),
  );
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
  if (ENGLISH_ONLY_PATHS.has(pathname)) return "en";
  return req.headers.get("accept-language")?.toLowerCase().startsWith("kn") ? "kn" : "en";
}

export const config = {
  // "/" and customer paths without a locale, the Kannada paths of the English-only pages, and the
  // consoles (for their policy); never assets or APIs.
  matcher: [
    "/",
    "/search",
    "/signin",
    "/b/:path*",
    "/c/:path*",
    "/legal/:path*",
    "/grievance",
    "/kn/legal/:path*",
    "/kn/grievance",
    // In any letter case: next.config's `headers()` matches paths without regard to case, so a
    // `/Provider` it leaves out must get the console policy here, not none (security S-45).
    "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])",
    "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])/:path*",
  ],
};
