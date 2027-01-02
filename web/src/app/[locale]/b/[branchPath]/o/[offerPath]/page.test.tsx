import { render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { OfferCategory } from "@/lib/offer-category";
import type { OfferDetail } from "@/lib/offer-detail";
import type { PublicBranch } from "@/lib/profile-api";
import { expectNotFound } from "@/test/expect-not-found";
import { apiOfferDetail, fanCategory, offerDetail, offerId } from "@/test/offer-detail";
import { branchId, storefront } from "@/test/profile";
import OfferPage, { generateMetadata } from "./page";

// ST-066 design §4 (SCR-WC-07, SCR-MC-08): one product or service.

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
const canonical = `/b/${branchPath}/o/${offerPath}`;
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

describe("one product or service", () => {
  it("says what it is, what it costs, who sells it and its details", async () => {
    offerIs({
      price: { ...apiOfferDetail().price, mrp: 2999 },
      validUntil: "2026-12-31T18:29:59Z",
    });
    await show();
    const page = screen.getByRole("article");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Ceiling fan");
    for (const text of [
      "Crompton · Hill Briz",
      "Fans",
      "₹2,499 · Confirmed yesterday",
      "MRP ₹2,999",
      "In stock · Confirmed yesterday",
      "Listed until 31 Dec 2026",
      "Verified business",
      // BUG-101.
      "We checked who runs it, not its trade licences or the quality of its work.",
      "Jayanagar",
      "Quiet and strong.",
    ])
      expect(page).toHaveTextContent(text);
    expect(screen.getByRole("link", { name: "Sharma Hardware" })).toHaveAttribute(
      "href",
      `/en/b/${branchPath}`,
    );
    expect(screen.getAllByRole("term").map((term) => term.textContent)).toEqual([
      "Sweep",
      "Fabric",
      "Remote",
    ]);
    expect(screen.getByText("1200 mm").tagName).toBe("BDI");
    expect(jsonLd()).toMatchObject({ "@type": "Product", offers: { price: 2499 } });
  });

  it("AC-11: the actions are the business's, and sign-in comes back to this page", async () => {
    await show({ action: "call" });
    expect(actions[0]).toEqual({
      locale: "en",
      branchId,
      name: "Sharma Hardware",
      returnPath: `/en${canonical}`,
      locationType: "STOREFRONT",
      isPermanentlyClosed: false,
      hasPhone: true,
      pendingAction: "call",
    });
  });

  it("asks nobody to sign in for a number the business doesn't have (BUG-035)", async () => {
    branchIs({ hasPhone: false });
    await show();

    expect(actions[0]).toMatchObject({ hasPhone: false });
  });

  it("AC-16: a class has its batches, for information, and when its details were confirmed", async () => {
    const batch = { days: ["WED", "MON"], startTime: "18:00", endTime: "19:00" };
    offerIs({
      title: "Yoga",
      stock: undefined,
      serviceDetails: { confirmedAt: "2026-12-04T08:00:00Z", freshness: "AGING" },
      batches: [
        { ...batch, ageGroup: "ADULTS", level: "BEGINNER", note: "Bring a mat" },
        { ...batch, ageGroup: "ELDERS", level: null, note: null },
      ],
    });
    await show();
    expect(screen.getByRole("heading", { name: "Provided by" })).toBeVisible();
    expect(screen.getByText("For information only. Call to join.")).toBeVisible();
    const [first, second] = within(screen.getByRole("list")).getAllByRole("listitem");
    expect(first).toHaveTextContent(
      /^Monday, Wednesday6:00.pm – 7:00.pm · Adults · BeginnerBring a mat$/i,
    );
    expect(second).toHaveTextContent(/^Monday, Wednesday6:00.pm – 7:00.pm$/i);
    expect(
      screen.getByText("Service details: Confirmed 10 days ago – may have changed"),
    ).toBeVisible();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("a service's stale details say so", async () => {
    offerIs({ serviceDetails: { confirmedAt: null, freshness: "STALE" } });
    await show();
    const line = screen.getByText("Service details: Not recently confirmed");
    // W2-U9: just above the first thing it is about.
    expect(line.nextElementSibling).toHaveTextContent(/^Description/);
  });

  it("W2-U9: a service that says nothing more has nothing to confirm", async () => {
    offerIs({
      serviceDetails: { confirmedAt: null, freshness: "STALE" },
      description: null,
      attributes: {},
    });
    await show();
    expect(screen.queryByText(/^Service details/)).toBeNull();
  });

  it("AC-12: a description in the other language is marked so", async () => {
    await show({ locale: "kn" });
    expect(screen.getByText("Quiet and strong.").closest("[lang]")).toHaveAttribute("lang", "en");
  });

  it("leaves out what the offer doesn't have", async () => {
    offerIs({
      brand: null,
      model: null,
      description: null,
      attributes: {},
      stock: { status: "UNKNOWN", freshness: "STALE" },
      branch: { ...apiOfferDetail().branch, localityName: null, isVerifiedProvider: false },
    });
    await show();
    expect(
      screen.queryByRole("heading", { name: /^(Description|Details|Class batches)$/ }),
    ).toBeNull();
    expect(screen.queryByText(/stock/i)).toBeNull();
    expect(screen.queryByText("Verified business")).toBeNull();
    expect((await generateMetadata(props())).title).toBe(
      `Ceiling fan at Sharma Hardware | ${BRAND_NAME}`,
    );
    // BUG-043: the branded card for a shared link, never a photo of the item.
    expect((await generateMetadata(props())).openGraph).toMatchObject({
      images: [{ url: "/brand/share-card.png" }],
    });
  });

  it("AC-14: without the category's labels, the rest shows and the details say so", async () => {
    reads.getOfferCategory.mockResolvedValue({ status: "unavailable" });
    await show();
    expect(screen.getByText("We couldn't load the details.")).toBeVisible();
    expect(screen.getByRole("article")).toHaveTextContent("₹2,499");
    expect(screen.getByTestId("actions")).toBeInTheDocument();
    expect(document.body).not.toHaveTextContent("COTTON_SILK");
  });

  it("details the category doesn't know leave no empty section", async () => {
    offerIs({ attributes: { secret: "x" } });
    await show();
    expect(screen.queryByRole("heading", { name: "Details" })).toBeNull();
  });
});

describe("a business that isn't selling as usual", () => {
  it("AC-13: a closed one has its banner, and no price, stock, call or place in the index", async () => {
    branchIs({ operationalStatus: "PERMANENTLY_CLOSED" });
    offerIs({ batches: [{ days: ["MON"], startTime: "18:00", endTime: "19:00" }] });
    await show();
    // W2-U3: calls are off, so nobody is told to call to join.
    expect(screen.queryByText(/Call to join/)).toBeNull();
    expect(screen.getByText("Permanently closed")).toBeVisible();
    expect(screen.getByRole("article")).not.toHaveTextContent(/₹|In stock/);
    expect(actions[0].isPermanentlyClosed).toBe(true);
    expect(jsonLd()).not.toHaveProperty("offers");
    expect(await generateMetadata(props())).toMatchObject({
      description: "Permanently closed",
      robots: { index: false, follow: true },
    });
  });

  it("AC-13: one closed for now keeps its prices and Call", async () => {
    branchIs({ operationalStatus: "TEMPORARILY_CLOSED" });
    await show();
    expect(screen.getByText("Temporarily closed")).toBeVisible();
    expect(screen.getByRole("article")).toHaveTextContent("₹2,499");
    expect(actions[0].isPermanentlyClosed).toBe(false);
  });

  it("AC-5: an unmanaged one says so, with the last confirmed price", async () => {
    branchIs({ managementStatus: "UNMANAGED" });
    offerIs({ price: { ...apiOfferDetail().price, freshness: "STALE" }, stock: undefined });
    await show();
    expect(screen.getByText(new RegExp(`isn't currently managed on ${BRAND_NAME}`))).toBeVisible();
    expect(screen.getByRole("article")).toHaveTextContent("Last confirmed price (13 Dec 2026)");
  });

  it("AC-4: a price on enquiry has no number on the page, its metadata or its data", async () => {
    offerIs({ price: { type: "QUOTE", amount: 777, mrp: 888, freshness: "FRESH" } });
    await show();
    expect(screen.getByRole("article")).toHaveTextContent("Price on enquiry");
    const said = document.body.innerHTML + JSON.stringify(await generateMetadata(props()));
    expect(said).not.toMatch(/₹|777|888/);
  });
});

describe("its address (UX-WEB-02, AC-8)", () => {
  const goes = (rendering: Promise<unknown>, to: string) =>
    expect(rendering).rejects.toMatchObject({ digest: expect.stringContaining(`;${to};308;`) });

  it.each([
    ["another slug", { offer: `old-name-${offerId}` }],
    ["no slug", { offer: offerId }],
    ["another business's words", { branch: `other-${branchId}` }],
    ["another business", { branch: "0193b000-0000-7000-8000-0000000000ff" }],
  ])("goes once to its own from %s, and keeps a known action", async (_name, asked) => {
    await goes(OfferPage(props(asked)), `/en${canonical}`);
    await goes(OfferPage(props({ ...asked, action: "call" })), `/en${canonical}?action=call`);
    await goes(OfferPage(props({ ...asked, action: "//evil" })), `/en${canonical}`);
  });

  it("another business's outage or absence doesn't stop that; its own does (S-12)", async () => {
    const branch = "0193b000-0000-7000-8000-0000000000ff";
    const isIn = (own: Lookup<PublicBranch>, other: Lookup<PublicBranch>) =>
      reads.getPublicBranch.mockImplementation(async (id) => (id === branchId ? own : other));
    for (const status of ["notFound", "unavailable"] as const) {
      isIn(found(storefront()), { status });
      await goes(OfferPage(props({ branch })), `/en${canonical}`);
    }
    // An address with a hidden business's name would tell it.
    isIn({ status: "notFound" }, found(storefront()));
    await expectNotFound(OfferPage(props({ branch })));
    await expectNotFound(generateMetadata(props({ branch })));
    isIn({ status: "unavailable" }, found(storefront()));
    await expect(OfferPage(props({ branch }))).rejects.toThrow("The offer couldn't be read");
  });

  it("is the id alone for an offer without a slug", async () => {
    offerIs({ slug: undefined });
    await goes(OfferPage(props()), `/en/b/${branchPath}/o/${offerId}`);
  });

  it("is the same in both languages, and in its title and links", async () => {
    expect(await generateMetadata(props({ locale: "kn" }))).toMatchObject({
      title: `Ceiling fan – Sharma Hardware, Jayanagar | ${BRAND_NAME}`,
      alternates: {
        canonical: `/kn${canonical}`,
        languages: { "en-IN": `/en${canonical}`, "kn-IN": `/kn${canonical}` },
      },
      robots: { index: true, follow: true },
    });
    expect((await generateMetadata(props())).description).toBe(
      `₹2,499 at Sharma Hardware. Call or get directions on ${BRAND_NAME}.`,
    );
  });
});

describe("an offer that can't be shown", () => {
  it.each([
    ["a bad locale", { locale: "fr" }],
    ["a branch path without an id", { branch: "sharma" }],
    ["an offer path without an id", { offer: "fan" }],
  ])("is not found for %s, and reads nothing", async (_name, asked) => {
    reads.getPublicOffer.mockClear();
    await expectNotFound(OfferPage(props(asked)));
    expect(reads.getPublicOffer).not.toHaveBeenCalled();
  });

  it("AC-7: is not found when it isn't listed, or its business isn't public", async () => {
    reads.getPublicOffer.mockResolvedValue({ status: "notFound" });
    await expectNotFound(OfferPage(props()));
    offerIs({});
    reads.getPublicBranch.mockResolvedValue({ status: "notFound" });
    await expectNotFound(OfferPage(props()));
    // S-12: nor does its metadata, which would reach the 404's data.
    await expectNotFound(generateMetadata(props()));
  });

  it.each(["getPublicOffer", "getPublicBranch"] as const)(
    "is a server error, not a page to drop, when %s can't be read (A-9)",
    async (read) => {
      reads[read].mockResolvedValue({ status: "unavailable" });
      await expect(OfferPage(props())).rejects.toMatchObject({
        message: "The offer couldn't be read",
        digest: "OFFER_UNAVAILABLE",
        stack: undefined,
      });
      expect(await generateMetadata(props())).toEqual({});
    },
  );
});
