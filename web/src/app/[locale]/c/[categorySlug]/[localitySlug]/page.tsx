import type { Metadata } from "next";
import { CategoryPageView } from "@/components/category/CategoryPageView";
import { categoryPageMetadata, categoryPageOf } from "@/lib/category-page";

// SCR-WC-04 (ST-042 design §5): a category near a locality, searched only for a counted pair.
type PairPageProps = {
  params: Promise<{ locale: string; categorySlug: string; localitySlug: string }>;
};

export default async function CategoryLocalityPage({ params }: PairPageProps) {
  const { locale, categorySlug, localitySlug } = await params;
  const page = await categoryPageOf(locale, categorySlug, localitySlug);
  return <CategoryPageView page={page} now={Date.now()} />;
}

export async function generateMetadata({ params }: PairPageProps): Promise<Metadata> {
  const { locale, categorySlug, localitySlug } = await params;
  return categoryPageMetadata(await categoryPageOf(locale, categorySlug, localitySlug));
}
