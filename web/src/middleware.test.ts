// @vitest-environment node
import { NextRequest } from "next/server";
import { describe, expect, it } from "vitest";
import { config, middleware } from "./middleware";

function requestFor(path: string, acceptLanguage?: string): NextRequest {
  const headers = acceptLanguage ? { "accept-language": acceptLanguage } : undefined;
  return new NextRequest(new URL(path, "https://itsnearby.example"), { headers });
}

describe("locale redirect middleware (ARC-07.1)", () => {
  it.each([
    ["/", undefined, "/en"],
    ["/", "kn-IN,kn;q=0.9", "/kn"],
    ["/", "en-IN,kn;q=0.8", "/en"],
    ["/search", "kn", "/kn/search"],
    ["/b/ravi-plumbing", "en", "/en/b/ravi-plumbing"],
    ["/signin", "kn", "/kn/signin"],
  ])("redirects %s (Accept-Language %j) to %s", (path, acceptLanguage, expectedPath) => {
    const response = middleware(requestFor(path, acceptLanguage));

    expect(response.status).toBe(307);
    expect(new URL(response.headers.get("location")!).pathname).toBe(expectedPath);
  });

  it.each([
    ["/search?q=plumber", "/en/search?q=plumber"],
    [
      "/signin?returnTo=%2Fen%2Fb%2Fravi%3Faction%3Dcall",
      "/en/signin?returnTo=%2Fen%2Fb%2Fravi%3Faction%3Dcall",
    ],
  ])("keeps the query when redirecting %s", (path, expected) => {
    const location = new URL(middleware(requestFor(path)).headers.get("location")!);

    expect(`${location.pathname}${location.search}`).toBe(expected);
  });

  it("only runs on customer paths without a locale, never on provider, admin or assets", () => {
    expect(config.matcher).toEqual(["/", "/search", "/signin", "/b/:path*", "/c/:path*"]);
  });
});
