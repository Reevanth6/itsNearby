import { sitemapPartResponse } from "@/lib/sitemap-response";

// ST-042 design §7: one part of the sitemap, /sitemaps/{n}.xml.
export const dynamic = "force-dynamic";

export async function GET(
  _request: Request,
  { params }: { params: Promise<{ part: string }> },
): Promise<Response> {
  return sitemapPartResponse((await params).part);
}
