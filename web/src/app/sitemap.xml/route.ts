import { sitemapIndexResponse } from "@/lib/sitemap-response";

// ST-042 design §7: the sitemap index. Dynamic, so building the site never asks the API; the
// entries are cached for an hour (sitemap-entries.ts).
export const dynamic = "force-dynamic";

export function GET(): Promise<Response> {
  return sitemapIndexResponse();
}
