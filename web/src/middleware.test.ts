// @vitest-environment node
import { existsSync, readdirSync } from "node:fs";
import { join, relative, sep } from "node:path";
import * as staticInfo from "next/dist/build/analysis/get-page-static-info";
import type { MiddlewareMatcher } from "next/dist/build/analysis/get-page-static-info";
import { getMiddlewareRouteMatcher } from "next/dist/shared/lib/router/utils/middleware-route-matcher";
import { NextRequest } from "next/server";
import { afterEach, describe, expect, it, vi } from "vitest";
import { middleware, config } from "./middleware";

function requestFor(path: string, acceptLanguage?: string): NextRequest {
  const headers = acceptLanguage ? { "accept-language": acceptLanguage } : undefined;
  return new NextRequest(new URL(path, "https://itsnearby.example"), { headers });
}

/** Next.js's own reading of a matcher, which it exports without a type. */
const { getMiddlewareMatchers } = staticInfo as unknown as {
  getMiddlewareMatchers: (matcher: string[], nextConfig: object) => MiddlewareMatcher[];
};

const NONCE_POLICY = /script-src 'self' 'nonce-[A-Za-z0-9+/=]+' 'strict-dynamic';/;

function policyOf(response: Response): string {
  return response.headers.get("content-security-policy") ?? "";
}

/** The page that answers in place of the address asked for; null for the address's own. */
function rewrittenTo(response: Response): string | null {
  const target = response.headers.get("x-middleware-rewrite");
  return target === null ? null : new URL(target).pathname;
}

afterEach(() => vi.unstubAllEnvs());

describe("locale redirect middleware (ARC-07.1)", () => {
  it.each([
    ["/", undefined, "/en"],
    ["/", "kn-IN,kn;q=0.9", "/kn"],
    ["/", "en-IN,kn;q=0.8", "/en"],
    ["/search", "kn", "/kn/search"],
    ["/b/ravi-plumbing", "en", "/en/b/ravi-plumbing"],
    ["/signin", "kn", "/kn/signin"],
    ["/for-business", "en", "/en/for-business"],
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

  it.each(["/searching", "/bangalore", "/search/x", "/fr", "/providers"])(
    "leaves %s, which only starts like one, to the page that says it isn't there",
    (path) => {
      const response = middleware(requestFor(path, "en"));

      expect(response.headers.get("location")).toBeNull();
      expect(rewrittenTo(response)).toBe("/en/404");
      expect(policyOf(response)).toMatch(NONCE_POLICY);
    },
  );
});

describe("English-only legal and grievance pages (ST-080, DEC-047 Q1)", () => {
  it.each(["/kn/legal/privacy", "/kn/legal/terms", "/kn/legal/grievance-officer", "/kn/grievance"])(
    "moves %s to its English page with a 308",
    (path) => {
      const response = middleware(requestFor(`${path}?from=app`, "kn"));

      expect(response.status).toBe(308);
      const location = new URL(response.headers.get("location")!);
      expect(`${location.origin}${location.pathname}${location.search}`).toBe(
        `https://itsnearby.example/en${path.slice(3)}?from=app`,
      );
    },
  );

  it.each(["/kn/legal/other", "/kn/legal/privacy/extra", "/kn/legal//evil.example"])(
    "leaves %s to the router (404), never redirecting to a path it was given",
    (path) => {
      const response = middleware(requestFor(path, "kn"));

      expect(response.headers.get("location")).toBeNull();
    },
  );

  it.each(["/legal/terms", "/grievance"])(
    "sends bare %s to English whatever the language",
    (path) => {
      const response = middleware(requestFor(path, "kn-IN"));

      expect(new URL(response.headers.get("location")!).pathname).toBe(`/en${path}`);
    },
  );
});

describe("a page's policy (ST-092; ST-053 design §30.1 item 2)", () => {
  it.each([
    ["/en", null],
    ["/en/b/ravi-plumbing-1", null],
    ["/provider", null],
    ["/provider/claims/c-1", null],
    ["/admin/typo", null], // which console pages there are is the router's to know
    ["/Provider", "/en/404"], // S-45: a console path in another letter case, which no page has
    ["/fr/search", "/en/404"],
    ["/api/other", "/en/404"],
    ["/Robots.txt", "/en/404"],
    ["/a/b/c", "/en/404"],
  ])("gives %s a nonce, on the response and to the renderer; drawn from %s", (path, drawnFrom) => {
    const response = middleware(requestFor(path, "en"));
    expect(response.headers.get("location")).toBeNull();
    expect(rewrittenTo(response)).toBe(drawnFrom);
    const policy = policyOf(response);
    expect(policy).toMatch(NONCE_POLICY);
    expect(response.headers.get("x-middleware-request-content-security-policy")).toBe(policy);
  });

  it("gives a Kannada page one too, once Kannada is offered", () => {
    vi.stubEnv("NEXT_PUBLIC_LANGUAGES", "en,kn");
    const response = middleware(requestFor("/kn/search", "kn"));
    expect(response.headers.get("location")).toBeNull();
    expect(policyOf(response)).toMatch(NONCE_POLICY);
  });

  it("makes a new nonce for every response", () => {
    const first = policyOf(middleware(requestFor("/en")));
    expect(policyOf(middleware(requestFor("/en")))).not.toBe(first);
  });

  it("never uses a nonce that the visitor sends", () => {
    const request = requestFor("/en");
    request.headers.set("content-security-policy", "script-src 'nonce-chosen'");
    const response = middleware(request);
    expect(response.headers.get("x-middleware-request-content-security-policy")).toBe(
      policyOf(response),
    );
    expect(policyOf(response)).not.toContain("chosen");
  });

  it("S-46: only the admin case page lets its blob frame hold a PDF and sit in its page", () => {
    for (const path of ["/admin/verification/case-1", "/ADMIN/Verification/x"]) {
      const viewer = policyOf(middleware(requestFor(path)));
      expect(viewer).toContain("object-src blob:");
      expect(viewer).toContain("frame-ancestors 'self'");
    }
    for (const path of ["/admin", "/admin/branches", "/admin/verification", "/provider", "/en"]) {
      expect(policyOf(middleware(requestFor(path)))).toContain("object-src 'none'");
      expect(policyOf(middleware(requestFor(path)))).toContain("frame-ancestors 'none'");
    }
  });
});

// Read from the disk, so a page, a route or a file that someone adds is in it without being named
// here.
describe("every address of the site (ST-092 design §4)", () => {
  const app = join(import.meta.dirname, "app");
  const publicFiles = join(import.meta.dirname, "..", "public");
  // Next.js's own reading of the matcher.
  const matches = getMiddlewareRouteMatcher(getMiddlewareMatchers(config.matcher, {}));
  const isRun = (path: string) => matches(path, requestFor(path) as never, {});

  const inApp = readdirSync(app, { recursive: true, withFileTypes: true })
    .filter((entry) => entry.isFile())
    .map((entry) => ({
      name: entry.name,
      path: relative(app, entry.parentPath)
        .split(sep)
        .filter((part) => part !== "" && !part.startsWith("("))
        .map((part) => (part === "[part]" ? "1.xml" : part.replace(/^\[locale\]$/, "en")))
        .map((part) => part.replace(/^\[.*\]$/, "x"))
        .join("/"),
    }));
  const pages = inApp.filter(({ name }) => name === "page.tsx").map(({ path }) => `/${path}`);
  /** Route handlers, and the metadata files that Next.js serves: `robots.ts` at `/robots.txt`. */
  const files = [
    ...inApp.filter(({ name }) => name === "route.ts").map(({ path }) => `/${path}`),
    ...inApp
      .filter(({ name }) => /^(robots\.ts|(apple-)?icon\.\w+)$/.test(name))
      .map(({ name, path }) => `/${path}${name.replace("robots.ts", "robots.txt")}`),
    ...readdirSync(publicFiles, { recursive: true, withFileTypes: true })
      .filter((entry) => entry.isFile())
      .map((entry) => join(entry.parentPath, entry.name))
      .map((file) => `/${relative(publicFiles, file).split(sep).join("/")}`),
  ];

  it("finds them", () => {
    expect(existsSync(publicFiles)).toBe(true);
    expect(pages).toEqual(expect.arrayContaining(["/en", "/en/b/x", "/provider", "/admin"]));
    expect(files.sort()).toEqual([
      "/api/revalidate",
      "/apple-icon.png",
      "/brand/pin.svg",
      "/brand/share-card.png",
      "/icon.svg",
      "/robots.txt",
      "/sitemap.xml",
      "/sitemaps/1.xml",
    ]);
  });

  it.each(pages)("%s is a page: the middleware runs, and gives it a nonce", (path) => {
    expect(isRun(path)).toBe(true);
    expect(policyOf(middleware(requestFor(path, "en")))).toMatch(NONCE_POLICY);
  });

  it.each(files)("%s isn't: it keeps the closed policy of next.config.ts", (path) => {
    const response = middleware(requestFor(path, "en"));
    expect(response.headers.get("x-middleware-next")).toBe("1");
    expect(policyOf(response)).toBe("");
  });

  it("leaves out the built scripts alone", () => {
    expect(isRun("/_next/static/chunks/main.js")).toBe(false);
    for (const path of ["/", "/kn", "/PROVIDER/x", "/api/other", "/_next", "/_next/static"])
      expect(isRun(path), path).toBe(true);
  });
});
