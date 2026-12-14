import { describe, expect, it } from "vitest";
import { PAGES_PER_PART, partCount, partOf, sitemapIndexXml, urlsetXml } from "./sitemap-xml";

// ST-042 (design §7, UX-WEB-01): the sitemap's XML, each page in both languages with hreflang.
const origin = "https://www.example.com";
const pages = (count: number) =>
  Array.from({ length: count }, (_, index) => ({ path: `/p${index}` }));

describe("sitemap parts (50 000 URLs each at most)", () => {
  it("fills parts of 25 000 pages, always at least one", () => {
    expect(PAGES_PER_PART).toBe(25_000);
    expect(partCount([])).toBe(1);
    expect(partCount(pages(25_000))).toBe(1);
    expect(partCount(pages(25_001))).toBe(2);
  });

  it("gives a part's pages, or null for a part that isn't there", () => {
    const entries = pages(25_001);

    expect(partOf(entries, 0)).toHaveLength(25_000);
    expect(partOf(entries, 1)).toEqual([{ path: "/p25000" }]);
    expect(partOf([], 0)).toEqual([]);
    for (const index of [2, -1, 0.5]) expect(partOf(entries, index)).toBeNull();
  });
});

describe("sitemap XML", () => {
  it("lists each page in both languages with its alternates and last change", () => {
    const xml = urlsetXml([{ path: "/b/x-1", lastModified: "2026-12-01T10:00:00Z" }], origin);

    expect(xml).toBe(
      [
        '<?xml version="1.0" encoding="UTF-8"?>',
        '<urlset xmlns="http://www.sitemaps.org/schemas/sitemap/0.9" ' +
          'xmlns:xhtml="http://www.w3.org/1999/xhtml">',
        ...["en", "kn"].map(
          (locale) =>
            `<url><loc>${origin}/${locale}/b/x-1</loc><lastmod>2026-12-01T10:00:00Z</lastmod>` +
            `<xhtml:link rel="alternate" hreflang="en-IN" href="${origin}/en/b/x-1"/>` +
            `<xhtml:link rel="alternate" hreflang="kn-IN" href="${origin}/kn/b/x-1"/>` +
            `<xhtml:link rel="alternate" hreflang="x-default" href="${origin}/en/b/x-1"/></url>`,
        ),
        "</urlset>",
        "",
      ].join("\n"),
    );
  });

  it("writes the home without a last change, and escapes what XML needs", () => {
    const xml = urlsetXml([{ path: "" }, { path: "/c/a&b<'\">" }], origin);

    expect(xml).toContain(`<url><loc>${origin}/kn</loc><xhtml:link`);
    expect(xml).toContain(`${origin}/en/c/a&amp;b&lt;&apos;&quot;&gt;`);
    expect(xml).not.toContain("<lastmod>");
  });

  it("indexes the parts", () => {
    expect(sitemapIndexXml([`${origin}/sitemaps/0.xml`, `${origin}/sitemaps/1.xml`])).toBe(
      [
        '<?xml version="1.0" encoding="UTF-8"?>',
        '<sitemapindex xmlns="http://www.sitemaps.org/schemas/sitemap/0.9">',
        `<sitemap><loc>${origin}/sitemaps/0.xml</loc></sitemap>`,
        `<sitemap><loc>${origin}/sitemaps/1.xml</loc></sitemap>`,
        "</sitemapindex>",
        "",
      ].join("\n"),
    );
  });
});
