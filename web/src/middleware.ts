import { NextResponse, type NextRequest } from "next/server";

// Customer pages live under /en or /kn (ARC-07.1). Bare paths redirect to the preferred locale.
export function middleware(req: NextRequest) {
  const lang = req.headers.get("accept-language")?.toLowerCase().startsWith("kn") ? "kn" : "en";
  return NextResponse.redirect(
    new URL(`/${lang}${req.nextUrl.pathname === "/" ? "" : req.nextUrl.pathname}`, req.url),
  );
}

export const config = {
  // Only redirect "/" and customer paths without a locale; leave provider, admin, assets and APIs alone.
  matcher: ["/", "/search", "/b/:path*", "/c/:path*"],
};
