import { act, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BusinessProfilePage from "@/app/(console)/provider/b/[businessId]/profile/page";
import type { CategoryDetail, Lookup } from "@/lib/api";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { ProviderBusiness } from "@/lib/provider-api";
import { aBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-053 slice b (SCR-WP-04; design §12, §17.3, §20 U5): the profile page and its categories.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1/profile" }));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));

const taxonomy = vi.hoisted(() => ({
  getCategory: vi.fn<(id: string, lang: string) => Promise<Lookup<CategoryDetail>>>(),
}));
vi.mock("@/lib/api", () => taxonomy);

function signedIn(preferredLocale: string): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

function category(name: string): Lookup<CategoryDetail> {
  return { status: "found", value: { name } as CategoryDetail };
}

const page = (business: ProviderBusiness) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessProfilePage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(business = aBusiness()) {
  return act(async () => render(page(business)));
}

beforeEach(() => {
  auth.session = signedIn("en");
  taxonomy.getCategory.mockReset().mockImplementation(async (id) => category(`Name of ${id}`));
});

describe("ProfilePage", () => {
  it("shows the details, the categories by name in order, and the business status", async () => {
    taxonomy.getCategory.mockImplementation(async (id) =>
      id === "hidden" ? { status: "notFound" } : category(`Name of ${id}`),
    );
    await renderPage(aBusiness({ categoryIds: ["category-2", "hidden", "category-1"] }));
    expect(screen.getByRole("heading", { level: 1, name: "Business profile" })).toBeVisible();
    expect(screen.getByRole("region", { name: "Categories" })).toHaveTextContent(
      "Name of category-2, Name of category-1",
    );
    expect(screen.getByRole("region", { name: "Is your business open?" })).toBeVisible();
    expect(taxonomy.getCategory).toHaveBeenCalledWith("category-2", "en");
    expect(document.title).toBe(`Business profile – Meera Tailors – ${BRAND_NAME}`);
  });

  it("asks for nothing when there are no categories", async () => {
    await renderPage(aBusiness({ categoryIds: [] }));
    expect(taxonomy.getCategory).not.toHaveBeenCalled();
  });

  it("names the categories again in Kannada, and drops the English answer", async () => {
    let english: (lookup: Lookup<CategoryDetail>) => void = () => {};
    taxonomy.getCategory
      .mockReturnValueOnce(new Promise((resolve) => (english = resolve)))
      .mockResolvedValueOnce(category("ದರ್ಜಿಗಳು"));
    const { rerender } = await renderPage();
    auth.session = signedIn("kn");
    await act(async () => rerender(page(aBusiness())));
    await act(async () => english(category("Tailors")));
    expect(taxonomy.getCategory).toHaveBeenLastCalledWith("category-1", "kn");
    expect(screen.getByRole("region", { name: "ವರ್ಗಗಳು" })).toHaveTextContent("ದರ್ಜಿಗಳು");
    expect(screen.queryByText("Tailors")).toBeNull();
  });
});
