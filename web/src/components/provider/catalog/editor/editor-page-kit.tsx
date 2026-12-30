import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import type { ProviderBusiness } from "@/lib/provider-api";
import type { BusinessWords } from "../../business-words";
import { useProviderLocale, type ProviderLocaleState } from "../../ProviderLocale";
import { anOffer } from "../catalog-fixtures";
import { frame } from "../catalog-test-kit";
import { OfferNoticeProvider, useOfferNotice, type OfferNoticeStore } from "../offer-notice";
import { aCategory } from "./editor-fixtures";

// ST-053 slice e2: what the offer editor's page tests share. Each test file mocks the modules
// itself (vi.mock is hoisted per file); this holds the route, the store probe and the steps.

/** The shell's notice store as the page left it, and the page language, for a test to use. */
export const probe: { store: OfferNoticeStore | null; language: ProviderLocaleState | null } = {
  store: null,
  language: null,
};

function Probe() {
  probe.store = useOfferNotice();
  probe.language = useProviderLocale();
  return null;
}

/**
 * The route as the app renders it, inside the shell's notice store for "user-1"; `words` are the
 * business's, as the shell read them.
 */
export async function renderNew(
  business: ProviderBusiness,
  before?: (store: OfferNoticeStore) => void,
  words?: BusinessWords,
) {
  const { default: Route } =
    await import("@/app/(console)/provider/b/[businessId]/branches/[branchId]/catalog/new/page");
  function Seeded() {
    const store = useOfferNotice();
    // Once, as a page that came before would have left it.
    useState(() => before?.(store));
    return null;
  }
  return act(async () =>
    render(
      frame(
        business,
        <OfferNoticeProvider userId="user-1">
          <Probe />
          {before !== undefined && <Seeded />}
          <Route />
        </OfferNoticeProvider>,
        words,
      ),
    ),
  );
}

/** The page goes (a sign-out, a link) while the shell's store stays, as `renderNew` drew it. */
export async function leavePage(
  drawn: Awaited<ReturnType<typeof renderNew>>,
  business: ProviderBusiness,
) {
  await act(async () =>
    drawn.rerender(
      frame(
        business,
        <OfferNoticeProvider userId="user-1">
          <Probe />
        </OfferNoticeProvider>,
      ),
    ),
  );
}

/** Fans, the business's own category: an ENUM identity detail and a number. */
export const fansCategory: OfferCategory = aCategory({ id: "category-1" });

export const savedOffer = (
  overrides: Parameters<typeof anOffer>[0] = {},
): OfferOutcome<Written> => ({
  status: "found",
  value: { offer: anOffer({ title: "Usha ceiling fan", ...overrides }), isReplayed: false },
});

export const press = (name: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));

export const type = (label: string | RegExp, value: string) =>
  act(async () => fireEvent.change(screen.getByLabelText(label), { target: { value } }));

/** Fans chosen, and what passes every check of a draft typed in. */
export async function fillFans() {
  await press("Choose Fans");
  await type(/^Name \(Required\)/, "Usha ceiling fan");
  await act(async () => fireEvent.click(screen.getByLabelText("Fixed price")));
  await type(/^Price \(₹\)/, "2,499");
  await act(async () =>
    fireEvent.change(screen.getByLabelText(/^Fabric/), { target: { value: "COTTON_SILK" } }),
  );
}
