import { act, render, screen } from "@testing-library/react";
import { useState } from "react";
import type { OfferOutcome, ProviderOffer, Written } from "@/lib/offers-api";
import type { ProviderBusiness } from "@/lib/provider-api";
import type { BusinessWords } from "../../business-words";
import { useProviderLocale } from "../../ProviderLocale";
import { anOffer } from "../catalog-fixtures";
import { frame } from "../catalog-test-kit";
import { probe } from "./editor-page-kit";
import { OfferNoticeProvider, useOfferNotice, type OfferNoticeStore } from "../offer-notice";

// ST-053 slice e3a: what the edit page's tests share. Each test file mocks the modules itself
// (vi.mock is hoisted per file); this holds the route, the offers and the answers.

export const EDIT_PATH = "/provider/b/business-1/branches/branch-1/catalog/offer-1";
export const LIST_PATH = "/provider/b/business-1/branches/branch-1/catalog";
/** The catalog route's folder: the route's file name would run past 100 columns (CS-31). */
const CATALOG_ROUTE = "@/app/(console)/provider/b/[businessId]/branches/[branchId]/catalog";

/** A published fan of the route's branch, in Fans (the editor fixtures' category). */
export const aFan = (overrides: Parameters<typeof anOffer>[0] = {}): ProviderOffer =>
  anOffer({
    categoryId: "category-1",
    attributes: { fabric: "COTTON_SILK", sweep: 1200 },
    ...overrides,
  });

export const read = (offer: ProviderOffer): OfferOutcome<ProviderOffer> => ({
  status: "found",
  value: offer,
});

export const wrote = (offer: ProviderOffer, isReplayed = false): OfferOutcome<Written> => ({
  status: "found",
  value: { offer, isReplayed },
});

function Probe() {
  probe.store = useOfferNotice();
  probe.language = useProviderLocale();
  return null;
}

/** A store as a page that came before left it, put once before the route reads it. */
function Seeded({ before }: { before: (store: OfferNoticeStore) => void }) {
  const store = useOfferNotice();
  useState(() => before(store));
  return null;
}

/**
 * The route as the app renders it, inside the shell's notice store for "user-1"; `before` seeds
 * the store as the list would (e3b: "Change price", "Renew"); `words` are the business's.
 */
export async function renderEdit(
  business: ProviderBusiness,
  before?: (store: OfferNoticeStore) => void,
  words?: BusinessWords,
) {
  const { default: Route } = await import(`${CATALOG_ROUTE}/[offerId]/page`);
  const tree = () =>
    frame(
      business,
      <OfferNoticeProvider userId="user-1">
        <Probe />
        {before !== undefined && <Seeded before={before} />}
        <Route />
      </OfferNoticeProvider>,
      words,
    );
  const drawn = await act(async () => render(tree()));
  return {
    ...drawn,
    /** The same tree again, as a parent's render would draw it. */
    again: () => act(async () => drawn.rerender(tree())),
    /** The page goes (a sign-out, a link) while the shell's store stays. */
    leave: () =>
      act(async () =>
        drawn.rerender(
          frame(
            business,
            <OfferNoticeProvider userId="user-1">
              <Probe />
            </OfferNoticeProvider>,
          ),
        ),
      ),
  };
}

/** The page's one status region (E3-UX16). */
export const said = () => document.querySelector<HTMLElement>(".offer-said")!;

/** The body a PATCH sent, as the API reads it. */
export const sentBody = (call: unknown[]) => JSON.parse(JSON.stringify(call[1])) as unknown;

export const button = (name: string | RegExp) => screen.getByRole("button", { name });
export const noButton = (name: string | RegExp) => screen.queryByRole("button", { name });
