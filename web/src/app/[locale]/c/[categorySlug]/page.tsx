import type { Metadata } from "next";
import { CategoryPageView } from "@/components/category/CategoryPageView";
import {
  categoryPageMetadata,
  categoryPageOf,
  pageParamOf,
  type PageQuery,
} from "@/lib/category-page";

// SCR-WC-03 (ST-042 design §5): a category across Bengaluru, from the city centre.
type CityPageProps = {
  params: Promise<{ locale: string; categorySlug: string }>;
  searchParams: Promise<PageQuery>;
};

async function pageOf({ params, searchParams }: CityPageProps) {
  const { locale, categorySlug } = await params;
  return categoryPageOf(locale, categorySlug, undefined, pageParamOf(await searchParams));
}

export default async function CategoryCityPage(props: CityPageProps) {
  return <CategoryPageView page={await pageOf(props)} now={Date.now()} />;
}

export async function generateMetadata(props: CityPageProps): Promise<Metadata> {
  return categoryPageMetadata(await pageOf(props));
}
