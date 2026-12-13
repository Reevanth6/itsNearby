import type { Metadata } from "next";
import { CategoryPageView } from "@/components/category/CategoryPageView";
import { categoryPageMetadata, categoryPageOf } from "@/lib/category-page";

// SCR-WC-03 (ST-042 design §5): a category across Bengaluru, from the city centre.
type CityPageProps = { params: Promise<{ locale: string; categorySlug: string }> };

export default async function CategoryCityPage({ params }: CityPageProps) {
  const { locale, categorySlug } = await params;
  return <CategoryPageView page={await categoryPageOf(locale, categorySlug)} now={Date.now()} />;
}

export async function generateMetadata({ params }: CityPageProps): Promise<Metadata> {
  const { locale, categorySlug } = await params;
  return categoryPageMetadata(await categoryPageOf(locale, categorySlug));
}
