import type { MetadataRoute } from "next";
import { siteUrl } from "@/lib/site";

// ST-042 design §7: crawlers find the sitemap here. The provider and admin consoles are
// client-rendered and role-gated; nothing there is for search engines.
export const dynamic = "force-dynamic";

export default function robots(): MetadataRoute.Robots {
  return {
    rules: { userAgent: "*", allow: "/", disallow: ["/provider", "/admin"] },
    sitemap: `${siteUrl().origin}/sitemap.xml`,
  };
}
