import { act, render, screen, within } from "@testing-library/react";
import { vi } from "vitest";
import type { CategoryFacts } from "@/lib/catalog-categories";
import type { OfferOutcome, OfferPage, ProviderOffer, Written } from "@/lib/offers-api";
import type { ProviderBusiness } from "@/lib/provider-api";
import { BusinessWordsContext, GENERAL_WORDS, type BusinessWords } from "../business-words";
import { aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";

// ST-053 slice e1: what the catalog page's tests share (CS-10 split them by concern).

/** An owner of a verified, managed business: every permission (ProviderScope). */
export const anOwner = (overrides: Partial<ProviderBusiness> = {}) => aBusiness(overrides);

/** A catalog editor: the catalog of their branch and nothing else (ST-060 S-2, S-77). */
export const anEditor = () => aBusiness({ roles: ["CATALOG_EDITOR"], permissions: [] });
/** The creator of a business nobody owns yet, which is never verified (BusinessDraftService). */
export const aDraftCreator = () =>
  aBusiness({
    roles: ["DRAFT_CREATOR"],
    verificationStatus: "PENDING",
    managementStatus: "UNMANAGED",
  });

/** `words`: whose words the shell found the business speaks (DEC-112). */
export const frame = (
  business: ProviderBusiness,
  children: React.ReactNode,
  words: BusinessWords = GENERAL_WORDS,
) => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business, replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BusinessWordsContext.Provider value={words}>{children}</BusinessWordsContext.Provider>
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

export const aPage = (
  items: ProviderOffer[],
  nextCursor: string | null = null,
): OfferOutcome<OfferPage> => ({ status: "found", value: { items, nextCursor } });

export const written = (offer: ProviderOffer, isReplayed = false): OfferOutcome<Written> => ({
  status: "found",
  value: { offer, isReplayed },
});

export const foundOffer = (offer: ProviderOffer): OfferOutcome<ProviderOffer> => ({
  status: "found",
  value: offer,
});

export const fans: CategoryFacts = {
  status: "found",
  name: "Fans",
  takesOffers: true,
  kind: "general",
};

/** The route as the app renders it: the branch id comes from the URL. */
export async function renderRoute(business: ProviderBusiness, words?: BusinessWords) {
  const { default: Route } =
    await import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/catalog/page");
  return act(async () => render(frame(business, <Route />, words)));
}

/** The table's row for an offer, by its title. */
export const rowOf = (title: string) => {
  const header = screen.getByRole("rowheader", { name: new RegExp(title) });
  // The row header's parent is its row.
  return within(header.parentElement!);
};

/** A row's title in its header; the same name in a label, a menu or the status isn't a row. */
export const rowTitle = (name: string) =>
  screen
    .queryAllByRole("rowheader")
    .find((header) => header.querySelector("bdi")?.textContent === name) ?? null;

/** A promise and the function that settles it, for an answer that comes later. */
export function later<T>() {
  let settle!: (value: T) => void;
  const promise = new Promise<T>((resolve) => {
    settle = resolve;
  });
  return { promise, settle };
}
