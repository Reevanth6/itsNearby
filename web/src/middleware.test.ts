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

  it("runs on unlocalised customer paths, English-only Kannada pages and consoles", () => {
    expect(config.matcher).toEqual([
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
      "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])",
      "/:console([Pp][Rr][Oo][Vv][Ii][Dd][Ee][Rr]|[Aa][Dd][Mm][Ii][Nn])/:path*",
    ]);
  });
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

describe("the consoles' policy (ST-053 design §30.1 item 2)", () => {
  function policyOf(response: Response): string {
    return response.headers.get("content-security-policy") ?? "";
  }

  it.each(["/provider", "/provider/claims/c-1", "/admin/verification"])(
    "gives %s a nonce policy, on the response and to the renderer, without a redirect",
    (path) => {
      const response = middleware(requestFor(path, "kn"));
      expect(response.headers.get("location")).toBeNull();
      const policy = policyOf(response);
      expect(policy).toMatch(/script-src 'self' 'nonce-[A-Za-z0-9+/=]+' 'strict-dynamic'/);
      expect(response.headers.get("x-middleware-request-content-security-policy")).toBe(policy);
    },
  );

  it("makes a new nonce for every response", () => {
    const first = policyOf(middleware(requestFor("/provider")));
    expect(policyOf(middleware(requestFor("/provider")))).not.toBe(first);
  });

  it("S-46: only the admin case page lets its blob frame hold a PDF and sit in its page", () => {
    const viewer = policyOf(middleware(requestFor("/admin/verification/case-1")));
    expect(viewer).toContain("object-src blob:");
    expect(viewer).toContain("frame-ancestors 'self'");
    for (const path of ["/admin", "/admin/branches", "/admin/verification", "/provider"]) {
      expect(policyOf(middleware(requestFor(path)))).toContain("object-src 'none'");
      expect(policyOf(middleware(requestFor(path)))).toContain("frame-ancestors 'none'");
    }
  });

  it("S-45: gives a console path in another letter case the console policy", () => {
    expect(policyOf(middleware(requestFor("/Provider")))).toMatch(/'nonce-/);
    expect(policyOf(middleware(requestFor("/ADMIN/Verification/x")))).toContain("object-src blob:");
  });

  it("treats a path that only starts like a console as a customer path", () => {
    expect(middleware(requestFor("/providers", "en")).headers.get("location")).toContain(
      "/en/providers",
    );
  });
});
