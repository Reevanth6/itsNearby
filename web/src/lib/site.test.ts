import { afterEach, describe, expect, it, vi } from "vitest";
import { storefront } from "@/test/profile";
import { closedNoindexDays, isProfileIndexable } from "./profile-robots";
import { absoluteUrl, pageAlternates, siteUrl } from "./site";

// ST-042: the site's address and language links (UX-WEB-01), and DEC-036's noindex for a closed
// branch.
afterEach(() => {
  vi.unstubAllEnvs();
});

describe("site address", () => {
  it("is the local address when WEB_SITE_URL is unset or blank", () => {
    vi.stubEnv("WEB_SITE_URL", "  ");

    expect(siteUrl().toString()).toBe("http://localhost:3000/");
  });

  it("is WEB_SITE_URL, and site paths are absolute under it", () => {
    vi.stubEnv("WEB_SITE_URL", "https://www.example.com");

    expect(absoluteUrl("/kn/b/x")).toBe("https://www.example.com/kn/b/x");
  });

  it("links a page to itself and to both languages (UX-WEB-01)", () => {
    expect(pageAlternates("kn", "/b/x")).toEqual({
      canonical: "/kn/b/x",
      languages: { "en-IN": "/en/b/x", "kn-IN": "/kn/b/x", "x-default": "/en/b/x" },
    });
  });
});

describe("a permanently closed branch's noindex (DEC-036, UX-WEB-03)", () => {
  const now = new Date("2026-12-14T00:00:00Z");

  it("indexes an open or temporarily closed branch whatever its age", () => {
    expect(isProfileIndexable(storefront({ lastUpdatedAt: "2020-01-01T00:00:00Z" }), now)).toBe(
      true,
    );
    expect(
      isProfileIndexable(
        storefront({
          operationalStatus: "TEMPORARILY_CLOSED",
          lastUpdatedAt: "2020-01-01T00:00:00Z",
        }),
        now,
      ),
    ).toBe(true);
  });

  it("indexes a permanently closed branch for 90 days after its last update, then not", () => {
    const closed = (lastUpdatedAt: string) =>
      storefront({ operationalStatus: "PERMANENTLY_CLOSED", lastUpdatedAt });

    expect(isProfileIndexable(closed("2026-09-15T00:00:00Z"), now)).toBe(true); // 90 days
    expect(isProfileIndexable(closed("2026-09-14T23:59:00Z"), now)).toBe(false);
  });

  it.each([
    [undefined, 90],
    ["", 90],
    ["x", 90],
    ["-1", 90],
    ["30", 30],
    ["0", 0],
  ])("reads WEB_CLOSED_NOINDEX_DAYS %j as %d", (setting, days) => {
    vi.stubEnv("WEB_CLOSED_NOINDEX_DAYS", setting);

    expect(closedNoindexDays()).toBe(days);
  });
});
