// Thin API client. Replaced by a client generated from /openapi/v1.json in CI (ARC-07.4).
export const DEFAULT_API_BASE_URL = "http://localhost:5080";

// Category list changes rarely; cache it on the server for 5 minutes (03 API-20.6).
const CATEGORY_REVALIDATE_SECONDS = 300;

export type Category = {
  id: string;
  slug: string;
  name: string;
  kind: "PRODUCT" | "SERVICE" | "MIXED";
  cluster: string | null;
  hasChildren: boolean;
  iconUrl: string | null;
};

export function apiBaseUrl(): string {
  return process.env.NEXT_PUBLIC_API_BASE_URL ?? DEFAULT_API_BASE_URL;
}

export async function getCategories(lang: string): Promise<Category[]> {
  try {
    const response = await fetch(`${apiBaseUrl()}/v1/categories?lang=${encodeURIComponent(lang)}`, {
      next: { revalidate: CATEGORY_REVALIDATE_SECONDS },
    });
    if (!response.ok) {
      console.warn("Category request failed", response.status);
      return [];
    }
    const body = (await response.json()) as { items: Category[] };
    return body.items;
  } catch (error) {
    // API unreachable: render the empty state instead of failing the page, but leave a trace.
    console.warn("Category request failed", error);
    return [];
  }
}
