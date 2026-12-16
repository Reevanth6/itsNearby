import { NextResponse, type NextRequest } from "next/server";

// The legal pages and the grievance page are English only in R0 (Kannada deferred, DEC-047 Q1).
// Only these exact paths move: the target is fixed here, never taken from the request (architect 14).
const ENGLISH_ONLY_PATHS = new Set([
  "/legal/privacy",
  "/legal/terms",
  "/legal/grievance-officer",
  "/grievance",
]);

// Customer pages live under /en or /kn (ARC-07.1). Bare paths redirect to the preferred locale.
export function middleware(req: NextRequest) {
  const { pathname, search } = req.nextUrl;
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

function localeFor(req: NextRequest, pathname: string): "en" | "kn" {
  if (ENGLISH_ONLY_PATHS.has(pathname)) return "en";
  return req.headers.get("accept-language")?.toLowerCase().startsWith("kn") ? "kn" : "en";
}

export const config = {
  // Only "/" and customer paths without a locale, and the Kannada paths of the English-only pages;
  // never provider, admin, assets or APIs.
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
  ],
};
