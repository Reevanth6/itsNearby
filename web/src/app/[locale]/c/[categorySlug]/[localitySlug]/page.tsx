import type { Metadata } from "next";
import { CategoryPageView } from "@/components/category/CategoryPageView";
import {
  categoryPageMetadata,
  categoryPageOf,
  pageParamOf,
  type PageQuery,
} from "@/lib/category-page";

// SCR-WC-04 (ST-042 design §5): a category near a locality, searched only for a counted pair.
type PairPageProps = {
  params: Promise<{ locale: string; categorySlug: string; localitySlug: string }>;
  searchParams: Promise<PageQuery>;
};

async function pageOf({ params, searchParams }: PairPageProps) {
  const { locale, categorySlug, localitySlug } = await params;
  return categoryPageOf(locale, categorySlug, localitySlug, pageParamOf(await searchParams));
}

export default async function CategoryLocalityPage(props: PairPageProps) {
  return <CategoryPageView page={await pageOf(props)} now={Date.now()} />;
}

export async function generateMetadata(props: PairPageProps): Promise<Metadata> {
  return categoryPageMetadata(await pageOf(props));
}
