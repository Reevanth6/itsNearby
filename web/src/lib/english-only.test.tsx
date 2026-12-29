import { render, screen } from "@testing-library/react";
import { NextRequest } from "next/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { browserLocale, ProviderLocaleProvider } from "@/components/provider/ProviderLocale";
import { LanguageSwitch } from "@/components/provider/ProviderParts";
import { SiteHeader } from "@/components/SiteHeader";
import type { Session } from "@/lib/auth";
import { isKannadaOffered, isOfferedLocale, offeredLocales } from "@/lib/offered-locales";
import { pageAlternates } from "@/lib/site";
import { urlsetXml } from "@/lib/sitemap-xml";
import { middleware } from "@/middleware";
import { BRAND_NAME } from "./brand";

// ST-096 (DEC-071): what ships. English is the only language linked, redirected to
// and indexed, and an old Kannada link opens its English page. The other tests offer both
// languages.

const auth = vi.hoisted(() => ({
  session: { status: "guest", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("@/components/AccountNav", () => ({ AccountNav: () => <a href="#signin">Sign in</a> }));

const get = (path: string, language = "kn-IN,kn;q=0.9") =>
  middleware(
    new NextRequest(new URL(path, "https://itsnearby.example"), {
      headers: { "accept-language": language },
    }),
  );

beforeEach(() => vi.stubEnv("NEXT_PUBLIC_LANGUAGES", undefined));
afterEach(() => {
  vi.unstubAllEnvs();
  vi.restoreAllMocks();
});

describe("the languages offered", () => {
  it.each([undefined, "", "en", "kn", "kn,en"])("is English alone for the setting %j", (value) => {
    vi.stubEnv("NEXT_PUBLIC_LANGUAGES", value);
    expect(isKannadaOffered()).toBe(false);
    expect(offeredLocales()).toEqual(["en"]);
    expect([isOfferedLocale("en"), isOfferedLocale("kn")]).toEqual([true, false]);
  });

  it("is both when the build says so", () => {
    vi.stubEnv("NEXT_PUBLIC_LANGUAGES", "en,kn");
    expect(offeredLocales()).toEqual(["en", "kn"]);
  });
});

describe("a Kannada address", () => {
  it.each([
    ["/kn", "/en"],
    ["/kn/", "/en/"],
    ["/kn/search?q=plumber", "/en/search?q=plumber"],
    ["/kn/b/ravi-plumbing-1", "/en/b/ravi-plumbing-1"],
    ["/kn/signin?returnTo=%2Fkn%2Fsearch", "/en/signin?returnTo=%2Fkn%2Fsearch"],
  ])("%s opens %s, for now only (307)", (path, target) => {
    const response = get(path);
    expect(response.status).toBe(307);
    expect(response.headers.get("location")).toBe(`https://itsnearby.example${target}`);
  });

  it.each(["/kn//evil.example", "/kn/\\evil.example", "/kn/https://evil.example"])(
    "%s never leaves the site",
    (path) => {
      expect(new URL(get(path).headers.get("location")!).host).toBe("itsnearby.example");
    },
  );

  it("a Kannada browser is sent to English", () => {
    expect(new URL(get("/").headers.get("location")!).pathname).toBe("/en");
    expect(new URL(get("/search?q=x").headers.get("location")!).pathname).toBe("/en/search");
  });
});

describe("what a page shows and tells search engines", () => {
  it("the customer header has no language switch", () => {
    render(<SiteHeader locale="en" path="/search" />);
    expect(screen.getAllByRole("link").map((link) => link.textContent)).toEqual([
      BRAND_NAME,
      "For businesses",
      "Sign in",
    ]);
    expect(screen.getByRole("navigation", { name: "Main menu" })).toHaveTextContent(
      /^For businessesSign in$/,
    );
  });

  it.each([
    ["/legal/privacy", 0],
    ["/legal/terms", 0],
    ["/legal/grievance-officer", 0],
    ["/grievance", 0],
    ["/categories", 1],
  ])("with both languages on, the header of %s has %i switch (BUG-052)", (path, count) => {
    vi.stubEnv("NEXT_PUBLIC_LANGUAGES", "en,kn");
    render(<SiteHeader locale="en" path={path} />);
    expect(screen.queryAllByRole("link", { name: "ಕನ್ನಡ" })).toHaveLength(count);
  });

  it("links no Kannada page as an alternate, nor lists one in the sitemap", () => {
    expect(pageAlternates("en", "/b/x")).toEqual({
      canonical: "/en/b/x",
      languages: { "en-IN": "/en/b/x", "x-default": "/en/b/x" },
    });
    const xml = urlsetXml([{ path: "/b/x" }], "https://www.example.com");
    expect(xml).toContain("<loc>https://www.example.com/en/b/x</loc>");
    expect(xml).not.toContain("/kn/");
    expect(xml).not.toContain("kn-IN");
  });
});

describe("the provider pages", () => {
  const signedIn: Session = {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "kn" },
  };

  it.each([
    ["a guest", { status: "guest", user: null }],
    ["an account that chose Kannada", signedIn],
  ])("are in English for %s with a Kannada browser, with no switch", (_, session) => {
    auth.session = session;
    vi.spyOn(navigator, "languages", "get").mockReturnValue(["kn-IN", "en-IN"]);
    render(
      <ProviderLocaleProvider>
        <LanguageSwitch />
        <p>page</p>
      </ProviderLocaleProvider>,
    );
    expect(screen.getByText("page")).toBeVisible();
    expect(document.documentElement.lang).toBe("en");
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("read past a language that isn't offered", () => {
    expect(browserLocale(["kn-IN", "en-IN"])).toBe("en");
    expect(browserLocale(["kn"])).toBe("en");
  });
});
