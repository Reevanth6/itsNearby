import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { GET as indexRoute } from "@/app/sitemap.xml/route";
import { GET as partRoute } from "@/app/sitemaps/[part]/route";
import type { SitemapEntry } from "./sitemap-entries";

// ST-042 (design §7): /sitemap.xml and its parts, as the routes answer them.
const sitemapEntries = vi.hoisted(() => vi.fn<() => Promise<SitemapEntry[]>>());
vi.mock("@/lib/sitemap-entries", () => ({ sitemapEntries, SITEMAP_REVALIDATE_SECONDS: 3600 }));

const part = (name: string) =>
  partRoute(new Request("https://x/"), { params: Promise.resolve({ part: name }) });
const many = Array.from({ length: 25_001 }, (_, index) => ({ path: `/p${index}` }));

beforeEach(() => {
  sitemapEntries.mockReset().mockResolvedValue([{ path: "" }, { path: "/c/plumbing" }]);
  vi.stubEnv("WEB_SITE_URL", "https://www.example.com/");
});

afterEach(() => {
  vi.unstubAllEnvs();
});

describe("the sitemap index", () => {
  it("lists one part per 25 000 pages, as XML cached for an hour", async () => {
    sitemapEntries.mockResolvedValue(many);

    const response = await indexRoute();

    expect(response.status).toBe(200);
    expect(response.headers.get("Content-Type")).toBe("application/xml; charset=utf-8");
    expect(response.headers.get("Cache-Control")).toBe("public, max-age=3600");
    const xml = await response.text();
    expect(xml).toContain("<loc>https://www.example.com/sitemaps/0.xml</loc>");
    expect(xml).toContain("<loc>https://www.example.com/sitemaps/1.xml</loc>");
    expect(xml).not.toContain("sitemaps/2.xml");
  });

  it("answers 503 with Retry-After when the API can't, never an empty sitemap", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => undefined);
    sitemapEntries.mockRejectedValue(new Error("branches"));

    const response = await indexRoute();

    expect(response.status).toBe(503);
    expect(response.headers.get("Retry-After")).toBe("3600");
    expect(warn).toHaveBeenCalledWith("Sitemap unavailable", "branches");

    sitemapEntries.mockRejectedValue("odd");
    expect((await part("0.xml")).status).toBe(503);
    expect(warn).toHaveBeenLastCalledWith("Sitemap unavailable", "odd");
  });
});

describe("a sitemap part", () => {
  it("lists its pages in both languages", async () => {
    const response = await part("0.xml");

    expect(response.status).toBe(200);
    const xml = await response.text();
    expect(xml).toContain("<loc>https://www.example.com/kn/c/plumbing</loc>");
    expect(xml).toContain("<loc>https://www.example.com/en</loc>");
  });

  it.each(["1.xml", "0", "x.xml", "-1.xml", "0.xml.gz"])("is 404 for %j", async (name) => {
    expect((await part(name)).status).toBe(404);
  });

  it("gives the second part when there is one", async () => {
    sitemapEntries.mockResolvedValue(many);

    expect(await (await part("1.xml")).text()).toContain("/en/p25000</loc>");
  });
});
