import { render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Locale } from "@/lib/i18n";
import { offersPreviewOf } from "@/lib/public-offers";
import { apiOffer, apiOffers } from "@/test/public-offers";
import { ProfileOffers } from "./ProfileOffers";

// ST-066 design §3 (SCR-MC-07's catalog section; AC-1, AC-3 to AC-6).

const NOW = Date.parse("2026-12-14T08:00:00Z");
const show = (offers: unknown, locale: Locale = "en", isStay = false) =>
  render(
    <ProfileOffers
      locale={locale}
      preview={offersPreviewOf(offers)}
      branch={{ id: "b-1", slug: "sharma" }}
      name="Sharma Hardware"
      listPath="/en/b/sharma/offers"
      isStay={isStay}
      now={NOW}
    />,
  );
const card = () => screen.getByRole("listitem");

describe("what a business sells, on its profile", () => {
  it("AC-1: a card each, under its own heading, and no See all for a few", () => {
    show(apiOffers(9));
    const section = screen.getByRole("region", { name: "Products and services" });
    expect(within(section).getAllByRole("heading", { level: 3 })).toHaveLength(9);
    expect(screen.queryByRole("link", { name: /^See all/ })).toBeNull();
    // ST-066 s2: a title opens the offer.
    expect(screen.getAllByRole("link")).toHaveLength(9);
  });

  it("AC-1: a full preview may not be all, so See all leads to the list, named in full", () => {
    show(apiOffers(10));
    const link = screen.getByRole("link", {
      name: "See all products and services from Sharma Hardware",
    });
    expect(link).toHaveAttribute("href", "/en/b/sharma/offers");
    expect(link).toHaveTextContent("See all");
  });

  it("AC-1: none says so", () => {
    show([]);
    expect(screen.getByText("No products or services listed yet.")).toBeVisible();
    expect(screen.queryByRole("list")).toBeNull();
  });

  it("W1-U5: an offer left out for its shape still counts, so the list can be reached", () => {
    vi.spyOn(console, "warn").mockImplementation(() => undefined);
    show([...apiOffers(9), { id: "broken" }]);
    expect(screen.getAllByRole("listitem")).toHaveLength(9);
    expect(screen.getByRole("link", { name: /^See all/ })).toBeVisible();
  });

  it.each([
    ["no preview", undefined],
    ["one that isn't a list", {}],
    ["one with nothing readable", [{ id: "broken" }]],
  ])("W1-U5: %s is never called an empty shop", (_name, preview) => {
    vi.spyOn(console, "warn").mockImplementation(() => undefined);
    show(preview);
    expect(screen.getByText(/^We couldn't load the products and services/)).toBeVisible();
    expect(screen.queryByText(/listed yet/)).toBeNull();
  });

  it("shows title, brand, model, price, stock and how long it is listed, texts isolated", () => {
    show([apiOffer({ validUntil: "2026-12-31T18:29:59Z" })]);
    expect(card()).toHaveTextContent("Crompton · Hill Briz");
    expect(card()).toHaveTextContent("₹2,499 · Confirmed yesterday");
    expect(card()).toHaveTextContent("In stock · Confirmed yesterday");
    expect(card()).toHaveTextContent("Listed until 31 Dec 2026");
    const isolated = [...card().querySelectorAll("bdi")].map((element) => element.textContent);
    expect(isolated).toEqual(["Ceiling fan", "Crompton", "Hill Briz"]);
  });

  it("AC-3: an ageing price beside fresh stock, each as sure as it is", () => {
    show([apiOffer({ price: { ...apiOffer().price, freshness: "AGING" } })]);
    expect(card()).toHaveTextContent("₹2,499 · Confirmed yesterday – may have changed");
    expect(card()).toHaveTextContent(/In stock · Confirmed yesterday$/);
  });

  it("AC-4: a quote has no number and no confirmation", () => {
    show([apiOffer({ price: { type: "QUOTE", amount: 500, freshness: "STALE" }, stock: null })]);
    expect(card()).toHaveTextContent(/^Ceiling fanPrice on enquiryCrompton · Hill Briz$/);
  });

  it("AC-5: an unmanaged listing's answer: the last confirmed price and no stock", () => {
    const price = { ...apiOffer().price, freshness: "STALE" };
    show([apiOffer({ price, stock: undefined })]);
    expect(card()).toHaveTextContent("₹2,499 · Last confirmed price (13 Dec 2026)");
    expect(card()).not.toHaveTextContent(/stock/i);
  });

  it("AC-6: no confirmation that counts is never called a last one", () => {
    const price = { type: "FIXED", amount: 10, freshness: "STALE" };
    show([{ id: "o", title: "Tap", price, stock: { status: "UNKNOWN", freshness: "STALE" } }]);
    expect(card()).toHaveTextContent(/^Tap₹10 · Not recently confirmed$/);
  });

  it("in Kannada", () => {
    show(apiOffers(10), "kn");
    expect(screen.getByRole("region", { name: "ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು" })).toBeVisible();
    expect(screen.getByRole("link", { name: /^ಎಲ್ಲವನ್ನೂ ನೋಡಿ/ })).toBeVisible();
  });
});

describe("a rental in the shop's list (ST-112)", () => {
  it("says whether it can be had, beside its rent; no other item does", () => {
    const price = { type: "FIXED", amount: 400, unit: "day", currency: "INR", freshness: "FRESH" };
    show([
      apiOffer({
        id: "a",
        title: "Activa",
        price,
        stock: null,
        availability: { state: "AVAILABLE" },
      }),
      apiOffer({ id: "b", title: "Fan" }),
    ]);
    const [activa, fan] = screen.getAllByRole("listitem");
    expect(within(activa!).getByText("Available now")).toHaveClass("state", "good");
    expect(activa).toHaveTextContent("₹400 / day");
    expect(fan).not.toHaveTextContent(/vailab/);
  });
});

it("a PG lists its rooms, each with who can stay (ST-114)", () => {
  const availability = { state: "AVAILABLE", confirmedAt: "2026-12-14T07:00:00Z" };
  show(
    [
      { ...apiOffer(), availability, stay: { for: "WOMEN", included: [] } },
      { ...apiOffer(), id: "studio", availability, stay: { included: [] } },
    ],
    "en",
    true,
  );
  expect(screen.getByRole("region", { name: "Rooms" })).toBeVisible();
  const [room, studio] = screen.getAllByRole("listitem");
  expect(room).toHaveTextContent(/Women only.*Available now/);
  expect(studio).not.toHaveTextContent(/only/);
});
