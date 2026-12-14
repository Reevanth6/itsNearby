import { siteUrl } from "@/lib/site";
import { sitemapEntries, SITEMAP_REVALIDATE_SECONDS } from "@/lib/sitemap-entries";
import { partCount, partOf, sitemapIndexXml, urlsetXml } from "@/lib/sitemap-xml";

// The two sitemap routes (ST-042 design §7): /sitemap.xml, an index of /sitemaps/{n}.xml parts.
// Route handlers, not Next's generateSitemaps, which would ask the API while building.

const PART_NAME = /^(\d+)\.xml$/;

/** The site's address without a trailing slash, as sitemap URLs are written. */
function origin(): string {
  return siteUrl().origin;
}

export async function sitemapIndexResponse(): Promise<Response> {
  const read = await entriesOrFailure();
  if (read instanceof Response) return read;
  const siteOrigin = origin();
  const parts = Array.from({ length: partCount(read) }, (_, index) => {
    return `${siteOrigin}/sitemaps/${index}.xml`;
  });
  return xmlResponse(sitemapIndexXml(parts));
}

/** A part by its name ("0.xml"); 404 for a name or a number that isn't a part. */
export async function sitemapPartResponse(name: string): Promise<Response> {
  const match = PART_NAME.exec(name);
  if (match === null) return new Response("Not found", { status: 404 });
  const read = await entriesOrFailure();
  if (read instanceof Response) return read;
  const part = partOf(read, Number(match[1]));
  if (part === null) return new Response("Not found", { status: 404 });
  return xmlResponse(urlsetXml(part, origin()));
}

/** The entries, or a 503 that tells a crawler to come back: never an empty or partial sitemap. */
async function entriesOrFailure() {
  try {
    return await sitemapEntries();
  } catch (error) {
    console.warn("Sitemap unavailable", error instanceof Error ? error.message : error);
    return new Response("Sitemap unavailable", {
      status: 503,
      headers: { "Retry-After": String(SITEMAP_REVALIDATE_SECONDS) },
    });
  }
}

function xmlResponse(xml: string): Response {
  return new Response(xml, {
    headers: {
      "Content-Type": "application/xml; charset=utf-8",
      "Cache-Control": `public, max-age=${SITEMAP_REVALIDATE_SECONDS}`,
    },
  });
}
