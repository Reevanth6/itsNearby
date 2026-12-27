import type { Metadata } from "next";
import { BRAND_NAME } from "@/lib/brand";
import type { Locale } from "@/lib/i18n";

/**
 * What a shared link shows (02 §4.2): the page's title over the branded card, until providers' own
 * photos exist (ST-051); never a location, nor a made-up picture (IMG-01).
 */
export function shareMetadata(
  locale: Locale,
  title: string,
): Pick<Metadata, "openGraph" | "twitter"> {
  return {
    openGraph: {
      title,
      type: "website",
      siteName: BRAND_NAME,
      locale: locale === "kn" ? "kn_IN" : "en_IN",
      images: [{ url: "/brand/share-card.png", width: 1200, height: 630, alt: BRAND_NAME }],
    },
    twitter: { card: "summary_large_image" },
  };
}
