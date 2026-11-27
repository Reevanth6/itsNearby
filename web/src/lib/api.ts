// Thin API client. Replaced by a client generated from /openapi/v1.json in CI (ARC-07.4).
const BASE = process.env.NEXT_PUBLIC_API_BASE_URL ?? "http://localhost:5080";

export type Category = {
  id: string;
  slug: string;
  name: string;
  kind: "PRODUCT" | "SERVICE" | "MIXED";
  cluster: string | null;
  hasChildren: boolean;
  iconUrl: string | null;
};

export async function getCategories(lang: string): Promise<Category[]> {
  try {
    const res = await fetch(`${BASE}/v1/categories?lang=${lang}`, { next: { revalidate: 300 } });
    if (!res.ok) return [];
    const body = (await res.json()) as { items: Category[] };
    return body.items;
  } catch {
    return []; // API not running: render the empty state rather than failing the page.
  }
}
