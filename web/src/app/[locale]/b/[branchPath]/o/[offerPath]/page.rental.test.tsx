import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { shortestRentalText } from "@/components/offer/RentalTerms";
import type { Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferDetail } from "@/lib/offer-detail";
import type { PublicBranch } from "@/lib/profile-api";
import { apiOfferDetail, fanCategory, offerDetail, offerId } from "@/test/offer-detail";
import { branchId, storefront } from "@/test/profile";
import OfferPage from "./page";

// ST-110 (RENT-02; design §3): an offer's page in a rental category.

const reads = vi.hoisted(() => ({
  getPublicOffer: vi.fn<(...args: string[]) => Promise<Lookup<OfferDetail>>>(),
  getOfferCategory: vi.fn<(...args: string[]) => Promise<Lookup<OfferCategory>>>(),
  getPublicBranch: vi.fn<(...args: string[]) => Promise<Lookup<PublicBranch>>>(),
}));
vi.mock("next/navigation", async (importOriginal) => ({
  ...(await importOriginal<typeof import("next/navigation")>()),
  useRouter: () => ({ back: vi.fn() }),
}));
vi.mock("@/lib/offer-page-api", () => ({
  getPublicOffer: reads.getPublicOffer,
  getOfferCategory: reads.getOfferCategory,
}));
vi.mock("@/lib/profile-api", async (original) => ({
  ...(await original<typeof import("@/lib/profile-api")>()),
  getPublicBranch: reads.getPublicBranch,
}));
const actions = vi.hoisted(() => [] as Record<string, unknown>[]);
vi.mock("@/components/profile/ContactActions", () => ({
  ContactActions: (props: Record<string, unknown>) => {
    actions.push(props);
    return <div data-testid="actions" />;
  },
}));

const branchPath = `sharma-hardware-${branchId}`;
const offerPath = `ceiling-fan-${offerId}`;
type Asked = { locale?: string; branch?: string; offer?: string; action?: string };
const props = ({ locale = "en", branch = branchPath, offer = offerPath, action }: Asked = {}) => ({
  params: Promise.resolve({ locale, branchPath: branch, offerPath: offer }),
  searchParams: Promise.resolve(action === undefined ? {} : { action }),
});
const found = <T,>(value: T): Lookup<T> => ({ status: "found", value });
const offerIs = (change: Record<string, unknown>) =>
  reads.getPublicOffer.mockResolvedValue(found(offerDetail(change)));
const branchIs = (change: Partial<PublicBranch>) =>
  reads.getPublicBranch.mockResolvedValue(found(storefront(change)));
const show = async (asked?: Asked) => render(await OfferPage(props(asked)));
const jsonLd = () =>
  JSON.parse(document.querySelector('script[type="application/ld+json"]')!.textContent!);

beforeEach(() => {
  vi.useFakeTimers({ toFake: ["Date"] });
  vi.setSystemTime("2026-12-14T08:00:00Z");
  vi.stubEnv("WEB_SITE_URL", "https://x.test");
  actions.length = 0;
  offerIs({});
  branchIs({});
  reads.getOfferCategory.mockResolvedValue(found(fanCategory));
  return () => {
    vi.useRealTimers();
    vi.unstubAllEnvs();
  };
});

describe("a rental (ST-110, RENT-02)", () => {
  const terms = {
    rental_min: 2,
    rental_min_period: "DAY",
    rental_deposit: "₹2,000, returned the same day",
    rental_driving_licence: true,
    rental_id_proof: true,
    rental_address_proof: false,
    rental_bring: "Original licence, not a photo",
  };
  const rental = (attributes: Record<string, unknown>) => ({
    title: "Honda Activa 6G",
    stock: undefined,
    description: null,
    price: { ...apiOfferDetail().price, amount: 400, unit: "day" },
    serviceDetails: { confirmedAt: "2026-12-14T07:00:00Z", freshness: "FRESH" },
    attributes,
  });
  const key = { unit: null, isRequired: false, isIdentity: false, choices: [], label: "Period" };
  const rentals: OfferCategory = {
    ...fanCategory,
    name: "Self-drive rentals",
    attributes: [{ ...key, key: "rental_min_period", kind: "ENUM" }],
  };
  const termsNow = () => screen.queryByRole("heading", { name: "Renting this" });
  const order = () =>
    screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);

  it("says the rent, then the terms, then who rents it", async () => {
    offerIs(rental(terms));
    reads.getOfferCategory.mockResolvedValue(found(rentals));
    await show();

    const page = screen.getByRole("article");
    for (const text of [
      "₹400 / day",
      "Shortest rental2 days",
      "₹2,000, returned the same day",
      `Paid to the shop, not through ${BRAND_NAME}.`,
    ])
      expect(page).toHaveTextContent(text);
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Driving licence",
      "ID proof (such as Aadhaar or passport)",
      "Original licence, not a photo",
    ]);
    expect(order()).toEqual(["Renting this", "Rented by"]);
    // The details' one "confirmed" line stands under the terms (AC-e9b).
    expect(screen.getAllByText(/^Service details:/)).toHaveLength(1);
    // A rent isn't a price to buy it for, so search engines are told none.
    expect(jsonLd()).not.toHaveProperty("offers");
  });

  it.each([
    ["only a shortest rental", { rental_min: 1, rental_min_period: "MONTH" }, "1 month"],
    ["only a deposit", { rental_deposit: "None" }, "None"],
    ["a deposit typed as a number (BUG-059)", { rental_deposit: "10000" }, "₹10,000"],
    ["only something to bring", { rental_bring: "A helmet" }, "A helmet"],
    ["only a paper", { rental_address_proof: true }, "Address proof"],
  ])("draws %s", async (_, attributes, text) => {
    offerIs(rental(attributes));
    reads.getOfferCategory.mockResolvedValue(found(rentals));
    await show();
    expect(termsNow()!.closest("section")).toHaveTextContent(text);
    expect(screen.getAllByRole("term")).toHaveLength(1);
  });

  it.each([
    ["half a day", { rental_min: 0.5, rental_min_period: "DAY" }],
    ["no days", { rental_min: 0, rental_min_period: "DAY" }],
    ["a period it doesn't know", { rental_min: 2, rental_min_period: "NIGHT" }],
    ["no period", { rental_min: 2 }],
    ["a paper not asked for", { rental_id_proof: false }],
  ])("says nothing for %s", async (_, attributes) => {
    offerIs(rental(attributes));
    reads.getOfferCategory.mockResolvedValue(found(rentals));
    await show();
    expect(termsNow()).toBeNull();
  });

  it("keeps the terms when the category can't be read", async () => {
    offerIs(rental(terms));
    reads.getOfferCategory.mockResolvedValue({ status: "unavailable" });
    await show();
    expect(order()).toEqual(["Renting this", "Rented by"]);
    expect(screen.queryByText("We couldn't load the details.")).toBeNull();
  });

  it("names who rents it when there are no terms", async () => {
    offerIs(rental({}));
    reads.getOfferCategory.mockResolvedValue(found(rentals));
    await show();
    expect(order()).toEqual(["Rented by"]);
  });

  it("shows no terms of a closed business, nor of an offer moved out of rentals", async () => {
    offerIs(rental(terms));
    reads.getOfferCategory.mockResolvedValue(found(rentals));
    branchIs({ operationalStatus: "PERMANENTLY_CLOSED" });
    const { unmount } = await show();
    expect(termsNow()).toBeNull();
    unmount();

    branchIs({});
    reads.getOfferCategory.mockResolvedValue(found(fanCategory));
    await show();
    expect(termsNow()).toBeNull();
    expect(screen.getByRole("article")).not.toHaveTextContent("₹2,000");
  });

  it("counts the shortest rental in the reader's language", () => {
    const attributes = new Map([
      ["rental_min", "2"],
      ["rental_min_period", "WEEK"],
    ]);
    expect(shortestRentalText("en", attributes)).toBe("2 weeks");
    expect(shortestRentalText("kn", attributes)).toMatch(/ವಾರ/);
  });
});

describe("a room in a PG (ST-114, DEC-091)", () => {
  const room = (more: Record<string, unknown> = {}) => ({
    title: "Double sharing room",
    stock: undefined,
    description: null,
    price: { ...apiOfferDetail().price, amount: 8500, unit: "month" },
    serviceDetails: { confirmedAt: "2026-12-14T07:00:00Z", freshness: "FRESH" },
    attributes: { stay_for: "WOMEN", stay_food: true, stay_ac: false, rental_deposit: "1 month" },
    stay: { for: "WOMEN", included: ["FOOD", "ATTACHED_BATHROOM"] },
    ...more,
  });
  const attribute = { unit: null, isRequired: false, isIdentity: false, choices: [], label: "x" };
  const pg: OfferCategory = {
    ...fanCategory,
    name: "PG, hostels & co-living",
    // Readable by the page, so that a fact it draws twice shows: food, and who can stay.
    attributes: [
      { ...attribute, key: "rental_min_period", kind: "ENUM" as const },
      { ...attribute, key: "stay_food", kind: "BOOLEAN" as const },
      {
        ...attribute,
        key: "stay_for",
        kind: "ENUM" as const,
        choices: [{ value: "WOMEN", label: "Women" }],
      },
    ],
  };
  const headings = () =>
    screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);

  beforeEach(() => {
    reads.getOfferCategory.mockResolvedValue(found(pg));
  });

  it("says who can stay, a person's rent, what it includes, then who runs it", async () => {
    offerIs(room());
    await show();
    const page = screen.getByRole("article");
    for (const text of ["Women only", "₹8,500 / month", "for one person", "Paid to the PG"])
      expect(page).toHaveTextContent(text);
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Food",
      "Attached bathroom",
    ]);
    // Its facts are drawn once: not again as plain details.
    expect(headings()).toEqual(["Staying here", "Run by"]);
  });

  it("says that a service apartment's deposit is paid to its host (BUG-042)", async () => {
    const attributes = { rental_deposit: "₹5,000" };
    offerIs(room({ title: "One bedroom", attributes, stay: { included: ["WIFI"] } }));
    await show();

    const page = screen.getByRole("article");
    expect(page).toHaveTextContent(`Paid to the host, not through ${BRAND_NAME}.`);
    expect(page).not.toHaveTextContent("Paid to the PG");
  });

  it("says how many share it, whatever its owner named it, even with nothing else", async () => {
    const attributes = { stay_for: "WOMEN", stay_sharing: "TRIPLE" };
    offerIs(room({ title: "Corner room", attributes, stay: { for: "WOMEN", included: [] } }));
    await show();
    expect(screen.getByRole("article")).toHaveTextContent(
      "Staying hereSharingThree people share it",
    );
  });

  it("says a service apartment's rent is the room's, and nobody's in particular", async () => {
    offerIs(
      room({
        attributes: { rental_min: 2, rental_min_period: "DAY" },
        stay: { included: [] },
      }),
    );
    await show();
    const page = screen.getByRole("article");
    expect(page).toHaveTextContent("Shortest stay2 days");
    expect(page).not.toHaveTextContent(/only|for one person/);
  });
});

describe("whether it can be had now (ST-111, RENT-04, DEC-086)", () => {
  const confirmedAt = "2026-12-13T07:00:00Z";
  const line = () => document.querySelector(".rental-line");

  it.each([
    ["AVAILABLE", {}, "Available now", "Confirmed yesterday", "good"],
    ["FROM_DATE", { availableFrom: "2026-12-28" }, "Available from 28 Dec", "Confirmed", "careful"],
    ["UNAVAILABLE", {}, "Not available for now", "Confirmed yesterday", "plain"],
    [
      "NOT_CONFIRMED",
      {},
      "Availability not recently confirmed",
      "Last confirmed yesterday. Call to check.",
      "plain",
    ],
    [
      "DUE_BACK",
      { availableFrom: "2026-12-12" },
      "Was due back on 12 Dec",
      "Call to check.",
      "plain",
    ],
  ])("%s", async (state, more, words, note, tone) => {
    offerIs({ availability: { state, confirmedAt, ...more } });
    await show();
    expect(line()).toHaveTextContent(words);
    expect(line()).toHaveTextContent(note);
    expect(screen.getByText(words)).toHaveClass("state", tone);
    if (state !== "AVAILABLE") expect(line()).not.toHaveTextContent("Available now");
  });

  it("asks to call when its owner never said", async () => {
    offerIs({ availability: { state: "NOT_CONFIRMED" } });
    await show();
    expect(line()).toHaveTextContent("Availability not recently confirmedCall to check.");
  });

  it("says nothing of an item that is no rental, nor of a closed business's", async () => {
    offerIs({});
    const { unmount } = await show();
    expect(line()).toBeNull();
    unmount();

    offerIs({ availability: { state: "AVAILABLE", confirmedAt } });
    branchIs({ operationalStatus: "PERMANENTLY_CLOSED" });
    await show();
    expect(line()).toBeNull();
  });
});
