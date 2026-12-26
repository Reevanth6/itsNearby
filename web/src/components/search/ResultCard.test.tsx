import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { Locale } from "@/lib/i18n";
import { searchPageOf } from "@/lib/search-answer";
import { offerCard, potentialSellerCard, providerCard, searchAnswer } from "@/test/search";
import { ResultCard } from "./ResultCard";

// ST-035 (SCR-MC-05, 02 §1.1, §1.2): a card shows what its kind may, and says how sure that is.

const NOW = Date.parse("2026-12-10T08:00:00Z");

function show(card: Record<string, unknown>, locale: Locale = "en"): HTMLElement {
  render(
    <ul>
      <ResultCard
        locale={locale}
        card={searchPageOf(searchAnswer([card]))!.cards[0]}
        now={NOW}
        rankPosition={1}
      />
    </ul>,
  );
  return screen.getByRole("article");
}

describe("an offer", () => {
  it("shows the item, price and stock with their confirmation, distance, rating, trust", () => {
    const card = show(offerCard());

    expect(card).toHaveAccessibleName(
      "Crompton ceiling fan 1200 mm, ₹1,899, Confirmed yesterday, In stock, " +
        "Confirmed yesterday, 1.2 km, " +
        "Provider confirmed, Verified business",
    );
    expect(card).toHaveTextContent("Crompton · Hill Briz");
    expect(card).toHaveTextContent("₹1,899 · Confirmed yesterday");
    expect(card).toHaveTextContent("In stock · Confirmed yesterday");
    expect(card).toHaveTextContent(`4.3 out of 5, ${BRAND_NAME} reviews: 27`);
    // 08:00 UTC, as a clock in Bengaluru shows it.
    expect(screen.getAllByTitle(/^9 Dec 2026, 1:30.pm$/i)).toHaveLength(2);
  });

  it("says whose it is, where, and until when it is open (ST-097b)", () => {
    const card = show(
      offerCard({
        name: "Sharma Electricals",
        localityName: "Indiranagar",
        openNow: true,
        todayHours: [{ opensAt: "10:00", closesAt: "21:00" }],
      }),
    );

    expect(card).toHaveTextContent("Sharma Electricals · Indiranagar · 1.2 km");
    expect(screen.getByText("Open now · Closes 9:00 pm")).toHaveClass("state", "good");
    expect(card).toHaveAccessibleName(
      /, Sharma Electricals, Indiranagar, 1\.2 km, Open now · Closes 9:00 pm, Provider confirmed/,
    );
  });

  it("is closed in words and in its colour", () => {
    show(offerCard({ openNow: false, todayHours: [] }));

    expect(screen.getByText("Closed now")).toHaveClass("state", "bad");
  });

  it.each([
    ["In stock", { status: "IN_STOCK", freshness: "FRESH" }, "good"],
    ["Low stock", { status: "LOW_STOCK", freshness: "FRESH" }, "careful"],
    ["Out of stock", { status: "OUT_OF_STOCK", freshness: "FRESH" }, "bad"],
    // Stale stock is never in the colour of the status it was (UX-INV-08).
    ["Stock not recently confirmed", { status: "IN_STOCK", freshness: "STALE" }, "plain"],
  ])("%s has its own colour", (text, stock, tone) => {
    show(offerCard({ stock }));

    expect(screen.getByText(text).closest(".state")).toHaveClass(tone);
  });

  it("doesn't name the shop twice when the answer has no name for it", () => {
    show(offerCard());

    expect(screen.getAllByText("Crompton ceiling fan 1200 mm")).toHaveLength(1);
  });

  it("DEC-073: its title opens the offer, its actions stay the business's", () => {
    const offerId = "0193b000-0000-7000-8000-00000000f001";
    const card = show(offerCard({ offerId, offerSlug: "crompton-fan", slug: "sharma" }));
    const title = screen.getByRole("link", { name: "Crompton ceiling fan 1200 mm" });
    expect(title.getAttribute("href")).toMatch(
      new RegExp(`^/en/b/sharma-[^/]+/o/crompton-fan-${offerId}$`),
    );
    for (const link of card.querySelectorAll(".card-actions a"))
      expect(link.getAttribute("href")).not.toContain("/o/");
  });

  it("a slug that isn't one is left out of the address", () => {
    show(offerCard({ offerId: "f-1", offerSlug: "../x" }));
    const title = screen.getByRole("link", { name: "Crompton ceiling fan 1200 mm" });
    expect(title.getAttribute("href")).toMatch(/\/o\/f-1$/);
  });

  it("isolates each provider text, the unit apart from the price (S-84)", () => {
    const card = show(
      offerCard({
        brand: "אבג",
        model: "Hill Briz",
        price: {
          type: "STARTING_AT",
          amount: 299,
          maxAmount: 999,
          unit: "month",
          freshness: "FRESH",
        },
      }),
    );

    const isolated = [...card.querySelectorAll("bdi")].map((element) => element.textContent);
    expect(isolated).toEqual(["Crompton ceiling fan 1200 mm", "month", "אבג", "Hill Briz"]);
    expect(card).toHaveTextContent("₹299–₹999 / month");
  });

  it("says an hourly price's minimum under it, and in its name", () => {
    const card = show(
      offerCard({ price: { type: "HOURLY", amount: 400, minHours: 2, freshness: "FRESH" } }),
    );

    expect(card).toHaveTextContent("Minimum 2 hours");
    expect(card).toHaveAccessibleName(/₹400\/hour, Minimum 2 hours/);
  });

  it("shows a fresh price beside stale stock, each as it is (UX-DS-04)", () => {
    const stock = { status: "IN_STOCK", confirmedAt: "2026-10-01T08:00:00Z", freshness: "STALE" };

    const card = show(offerCard({ stock }));

    expect(card).toHaveTextContent("₹1,899 · Confirmed yesterday");
    expect(screen.getByText("Stock not recently confirmed").parentElement).toHaveTextContent(
      /^Stock not recently confirmed$/,
    );
    expect(card).not.toHaveTextContent("In stock");
    // ST-066 U-8: the name says stale stock once, and never when it was last confirmed.
    expect(card).toHaveAccessibleName(/Confirmed yesterday, Stock not recently confirmed, 1\.2 km/);
  });

  it("a stale price names the day it was last confirmed (ST-066, 01 §5.4)", () => {
    const price = {
      type: "FIXED",
      amount: 1899,
      confirmedAt: "2026-10-01T20:00:00Z",
      freshness: "STALE",
    };
    expect(show(offerCard({ price }))).toHaveTextContent(
      "₹1,899 · Last confirmed price (2 Oct 2026)",
    );
  });

  it("an enquiry says nothing of a confirmation", () => {
    const price = { type: "QUOTE", confirmedAt: "2026-12-09T08:00:00Z", freshness: "STALE" };
    const card = show(offerCard({ price, stock: undefined }));
    expect(card).toHaveTextContent("Price on enquiry");
    expect(card).not.toHaveTextContent(/confirmed (price|yesterday)|Not recently/i);
  });

  it("says a stale price is, also when nobody knows since when", () => {
    show(offerCard({ price: { type: "FIXED", amount: 1899, freshness: "STALE" } }));

    expect(screen.getByText(/Not recently confirmed/)).not.toHaveAttribute("title");
  });

  it("isn't called confirmed when neither price nor stock is fresh", () => {
    const price = { type: "FIXED", amount: 1899, freshness: "AGING" };

    const card = show(offerCard({ price, stock: undefined, rating: undefined }));

    expect(card).not.toHaveTextContent("Provider confirmed");
    expect(card).not.toHaveTextContent("out of 5");
  });

  it("says nothing of a price or stock the provider hasn't given", () => {
    const card = show(
      offerCard({ price: undefined, stock: { status: "UNKNOWN", freshness: "STALE" } }),
    );

    expect(card).not.toHaveTextContent("₹");
    expect(card).not.toHaveTextContent("tock");
  });
});

describe("a shop whose point was found from its address (ST-051 UX §12/§19)", () => {
  it("shows ~ before its distance, and a screen reader hears 'About'", () => {
    const card = show(offerCard({ distanceKm: 2.43, isLocationApproximate: true }));

    expect(card).toHaveAccessibleName(
      "Crompton ceiling fan 1200 mm, ₹1,899, Confirmed yesterday, In stock, " +
        "Confirmed yesterday, About 2.4 km, " +
        "Provider confirmed, Verified business",
    );
    expect(screen.getByText("~2.4 km")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText("About 2.4 km")).toHaveClass("visually-hidden");
  });

  it("in Kannada", () => {
    show(offerCard({ distanceKm: 2.43, isLocationApproximate: true }), "kn");

    expect(screen.getByText("~2.4 ಕಿ.ಮೀ")).toHaveAttribute("aria-hidden", "true");
    expect(screen.getByText("ಸುಮಾರು 2.4 ಕಿ.ಮೀ")).toHaveClass("visually-hidden");
  });

  it("shows an exact distance with nothing hidden", () => {
    show(offerCard({ isLocationApproximate: false }));

    expect(screen.getByText("1.2 km")).not.toHaveAttribute("aria-hidden");
  });
});

describe("a provider", () => {
  it("that serves the area shows that, and never a distance (LOC-05.1)", () => {
    const card = show(providerCard({ distanceKm: undefined }));

    expect(card).toHaveAccessibleName("Sri Lakshmi Plumbing Works, Serves your area");
    expect(card).not.toHaveTextContent("km");
    expect(screen.getAllByRole("list")).toHaveLength(1); // no labels
  });

  it("with neither a distance nor coverage says neither", () => {
    expect(show(providerCard({ coversYourArea: undefined }))).toHaveAccessibleName(
      "Sri Lakshmi Plumbing Works",
    );
  });
});

describe("a shop that may sell it (SRCH-05.1, AC-UX-01)", () => {
  it.each([
    ["en", "May sell – not confirmed"],
    ["kn", "ಮಾರಬಹುದು – ದೃಢೀಕರಿಸಿಲ್ಲ"],
  ] as const)("always says so, with no price, stock or model (%s)", (locale, label) => {
    const { price, stock } = offerCard();

    const card = show(
      potentialSellerCard({ price, stock, model: "Hill Briz", disclaimer: null }),
      locale,
    );

    expect(screen.getByText(label)).toBeVisible();
    expect(card.innerHTML).not.toMatch(/₹|1,899|In stock|ಲಭ್ಯವಿದೆ|Hill Briz/);
  });

  it("shows the API's disclaimer and that its owner doesn't manage it", () => {
    const card = show(potentialSellerCard());

    expect(card).toHaveTextContent("Product availability not confirmed");
    expect(card).toHaveTextContent("Not managed by owner");
  });
});

describe("a rental (ST-112, RENT-06, DEC-088)", () => {
  const rentalCard = (rental: unknown) =>
    offerCard({
      title: "Honda Activa 6G",
      brand: undefined,
      model: undefined,
      stock: undefined,
      rating: undefined,
      price: { type: "FIXED", amount: 400, unit: "day", currency: "INR", freshness: "FRESH" },
      rental,
    });
  const said = { state: "AVAILABLE", confirmedAt: "2026-12-09T08:00:00Z" };

  it("says it is available and since when, and what to bring", () => {
    const card = show(
      rentalCard({
        ...said,
        minimum: 1,
        minimumPeriod: "DAY",
        papers: ["ID_PROOF", "PASSPORT", "DRIVING_LICENCE"],
      }),
    );
    expect(screen.getByText("Available now · Confirmed yesterday")).toHaveClass("state", "good");
    expect(screen.getByText("At least 1 day · Bring a driving licence and ID proof")).toBeVisible();
    expect(card).toHaveAccessibleName(
      /₹400 \/ day, .*Available now · Confirmed yesterday, At least 1 day · Bring a driving/,
    );
    // Its own line says what was confirmed; a fresh rent doesn't say it can be had.
    expect(card).not.toHaveTextContent("Provider confirmed");
    expect(card).toHaveTextContent("Verified business");
  });

  it.each([
    [
      { ...said, state: "FROM_DATE", availableFrom: "2026-12-28" },
      "Available from 28 Dec",
      "careful",
    ],
    [{ ...said, state: "UNAVAILABLE" }, "Not available for now", "plain"],
    [{ ...said, state: "DUE_BACK", availableFrom: "2026-12-08" }, "Was due back on 8 Dec", "plain"],
    [{ ...said, state: "NOT_CONFIRMED" }, "Availability not recently confirmed", "plain"],
    [{ state: "SOON" }, "Availability not recently confirmed", "plain"],
  ])("never says available when it isn't: %o", (rental, words, tone) => {
    const card = show(rentalCard(rental));
    expect(screen.getByText(words)).toHaveClass("state", tone);
    expect(card).not.toHaveTextContent("Available now");
  });

  it("says available without a time it can't tell", () => {
    show(rentalCard({ state: "AVAILABLE", papers: "ID_PROOF", minimum: 2 }));
    expect(screen.getByText("Available now")).toBeVisible();
    expect(screen.queryByText(/At least|Bring/)).toBeNull();
  });

  it("is only an offer's: another card shows none, whatever came with it", () => {
    const card = show(providerCard({ rental: said }));
    expect(card).not.toHaveTextContent("Available now");
  });
});

describe("a room in a PG (ST-114, DEC-091)", () => {
  const room = (more: Record<string, unknown> = {}) =>
    offerCard({
      title: "Double sharing room",
      brand: undefined,
      model: undefined,
      stock: undefined,
      price: { type: "FIXED", amount: 8500, unit: "month", currency: "INR", freshness: "FRESH" },
      rental: {
        state: "AVAILABLE",
        minimum: 1,
        minimumPeriod: "MONTH",
        papers: ["ID_PROOF"],
        stay: { for: "WOMEN", included: ["FOOD", "WIFI"] },
      },
      isStay: true,
      ...more,
    });

  it("says who can stay, and what the rent includes before the rest", () => {
    const card = show(room());
    expect(screen.getByText("Women only")).toHaveClass("state", "guests");
    expect(screen.getByText("Food and Wi-Fi · At least 1 month · Bring ID proof")).toBeVisible();
    expect(card).toHaveAccessibleName(/₹8,500 \/ month.*Women only, Available now, Food and Wi-Fi/);
  });

  it("says to call for an address that isn't shown, where a plumber serves the area", () => {
    const area = { locationType: "SERVICE_AREA_ONLY", distanceKm: undefined, coversYourArea: true };
    const card = show(room(area));
    expect(card).toHaveTextContent("Call for the address");
    expect(card).not.toHaveTextContent("Serves your area");
  });

  it("asks nobody to call for an address when there is no number (BUG-035)", () => {
    const area = { locationType: "SERVICE_AREA_ONLY", distanceKm: undefined, coversYourArea: true };
    const card = show(room({ ...area, hasPhone: false }));
    expect(card).not.toHaveTextContent(/Call for the address|Serves your area/);
  });

  it("asks nobody who can stay in a service apartment", () => {
    show(room({ rental: { state: "AVAILABLE", stay: { included: ["AC"] } } }));
    expect(document.querySelector(".guests")).toBeNull();
    expect(screen.getByText("AC")).toBeVisible();
  });
});
