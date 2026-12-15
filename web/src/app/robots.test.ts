import { afterEach, describe, expect, it, vi } from "vitest";
import robots from "./robots";

// ST-042 (design §7): crawlers find the sitemap, and skip the consoles.
afterEach(() => {
  vi.unstubAllEnvs();
});

describe("robots.txt", () => {
  it("points at the sitemap and keeps crawlers out of the consoles", () => {
    vi.stubEnv("WEB_SITE_URL", "https://www.example.com");

    expect(robots()).toEqual({
      rules: { userAgent: "*", allow: "/", disallow: ["/provider", "/admin"] },
      sitemap: "https://www.example.com/sitemap.xml",
    });
  });
});
