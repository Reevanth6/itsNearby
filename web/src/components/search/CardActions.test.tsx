import { fireEvent, render, screen, within } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { takeChosenAction } from "@/lib/chosen-action";
import type { Locale } from "@/lib/i18n";
import { searchPageOf } from "@/lib/search-answer";
import { offerCard, potentialSellerCard, providerCard, searchAnswer } from "@/test/search";
import { ResultCard } from "./ResultCard";

// ST-042 (design §3-§4, ADR-12, DEC-033, ENG-04, LOC-05.1, UX-WEB-02; UX review §13): a card links
// to its profile and offers Call and Directions.
const sendContactClick = vi.hoisted(() => vi.fn());
vi.mock("@/lib/contact-click", () => ({ sendContactClick }));

const offerBranch = "0193d000-0000-7000-8000-000000000001";
const signedIn = { contactAccess: "AVAILABLE", primaryPhone: "+919876543210" };
const guest = { contactAccess: "SIGN_IN_REQUIRED" };

function show(card: Record<string, unknown>, locale: Locale = "en") {
  render(
    <ul>
      <ResultCard
        locale={locale}
        card={searchPageOf(searchAnswer([card]))!.cards[0]}
        now={Date.parse("2026-12-10T08:00:00Z")}
        rankPosition={4}
      />
    </ul>,
  );
  return screen.getByRole("article");
}

function hrefOf(name: string | RegExp): string | null {
  return screen.getByRole("link", { name }).getAttribute("href");
}

describe("a card's link to its profile (UX-WEB-02)", () => {
  it("goes straight to the canonical path by slug, in the page's language", () => {
    show(offerCard({ name: "Sharma Hardware", slug: "sharma-hardware" }), "kn");

    expect(hrefOf("Crompton ceiling fan 1200 mm")).toBe(
      `/kn/b/sharma-hardware-${offerBranch}/o/0193c000-0000-7000-8000-000000000001`,
    );
  });

  it("goes by the ids alone without slugs, which the page redirects", () => {
    show(offerCard());

    expect(hrefOf("Crompton ceiling fan 1200 mm")).toBe(
      `/en/b/${offerBranch}/o/0193c000-0000-7000-8000-000000000001`,
    );
  });

  it("keeps the actions out of the title's link", () => {
    show(offerCard({ ...guest, name: "Sharma Hardware" }));

    const title = screen.getByRole("heading", { level: 3 });
    expect(within(title).getAllByRole("link")).toHaveLength(1);
    // The title, the two actions, and the verified mark (BUG-101).
    expect(screen.getAllByRole("link")).toHaveLength(4);
  });
});

describe("a guest's card actions (ADR-12, ID-01.1)", () => {
  it("offers Directions alone when the business has no number (BUG-035)", () => {
    show(offerCard({ ...guest, hasPhone: false, name: "Sharma Hardware" }));

    expect(screen.queryByRole("link", { name: /Sign in to call/ })).toBeNull();
    expect(
      screen.getByRole("link", { name: "Directions Sharma Hardware, sign in first" }),
    ).toBeInTheDocument();
  });

  it("signs in and comes back to the profile with the action, showing no phone", () => {
    const card = show(offerCard({ ...guest, name: "Sharma Hardware", slug: "sharma-hardware" }));
    const profile = `/en/b/sharma-hardware-${offerBranch}`;

    expect(hrefOf("Sign in to call Sharma Hardware")).toBe(
      `/en/signin?returnTo=${encodeURIComponent(`${profile}?action=call`)}`,
    );
    expect(hrefOf("Directions Sharma Hardware, sign in first")).toBe(
      `/en/signin?returnTo=${encodeURIComponent(`${profile}?action=directions`)}`,
    );
    expect(card.innerHTML).not.toMatch(/tel:|98765/);
  });

  it("marks the tap on a sign-in action, so the profile runs it on return", () => {
    sessionStorage.clear();
    show(offerCard({ ...guest, name: "Sharma Hardware", slug: "sharma-hardware" }));
    const call = screen.getByRole("link", { name: "Sign in to call Sharma Hardware" });
    call.addEventListener("click", (event) => event.preventDefault());

    fireEvent.click(call);

    expect(takeChosenAction(`/en/b/sharma-hardware-${offerBranch}`, "call")).toBe(true);
  });

  it("leaves no mark for a tap that opens another tab, which has its own storage", () => {
    sessionStorage.clear();
    show(offerCard({ ...guest, name: "Sharma Hardware", slug: "sharma-hardware" }));
    const call = screen.getByRole("link", { name: "Sign in to call Sharma Hardware" });
    call.addEventListener("click", (event) => event.preventDefault());

    for (const key of ["metaKey", "ctrlKey", "shiftKey", "altKey"]) {
      fireEvent.click(call, { [key]: true });
    }

    expect(takeChosenAction(`/en/b/sharma-hardware-${offerBranch}`, "call")).toBe(false);
  });

  it("offers a service area no Directions (LOC-05.1)", () => {
    show(providerCard(guest));

    expect(screen.getByRole("link", { name: /Sign in to call/ })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /directions/i })).not.toBeInTheDocument();
  });
});

describe("a signed-in user's card actions (DEC-033, ENG-04)", () => {
  it("calls from the card, counting the tap with its kind and rank", () => {
    show(offerCard({ ...signedIn, name: "Sharma Hardware", directionsAvailable: true }));

    const call = screen.getByRole("link", { name: "Call Sharma Hardware" });
    expect(call).toHaveAttribute("href", "tel:+919876543210");
    fireEvent.click(call);

    expect(sendContactClick).toHaveBeenCalledExactlyOnceWith(offerBranch, "CALL", {
      resultKind: "EXACT_OFFER",
      rankPosition: 4,
    });
  });

  it("opens the profile for Directions, where the point is read", () => {
    show(offerCard({ ...signedIn, name: "Sharma Hardware", directionsAvailable: true }));

    expect(hrefOf("Directions Sharma Hardware")).toBe(`/en/b/${offerBranch}?action=directions`);
  });

  it("marks the tap on Directions, so the profile runs it (security scan 2026-12-26)", () => {
    sessionStorage.clear();
    show(offerCard({ ...signedIn, name: "Sharma Hardware", directionsAvailable: true }));
    const directions = screen.getByRole("link", { name: "Directions Sharma Hardware" });
    // The test page doesn't navigate; the mark is what the tap leaves.
    directions.addEventListener("click", (event) => event.preventDefault());

    expect(takeChosenAction(`/en/b/${offerBranch}`, "directions")).toBe(false);
    fireEvent.click(directions, { ctrlKey: true });
    expect(takeChosenAction(`/en/b/${offerBranch}`, "directions")).toBe(false);
    fireEvent.click(directions);

    expect(takeChosenAction(`/en/b/sharma-hardware-${offerBranch}`, "directions")).toBe(true);
  });

  it("names the offer's title when the card has no branch name", () => {
    show(offerCard(signedIn));

    expect(
      screen.getByRole("link", { name: "Call Crompton ceiling fan 1200 mm" }),
    ).toBeInTheDocument();
  });

  it("offers Directions without a phone", () => {
    show(offerCard({ ...signedIn, primaryPhone: undefined, directionsAvailable: true }));

    expect(screen.queryByRole("link", { name: /^Call/ })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: /^Directions/ })).toBeInTheDocument();
  });

  it("offers Call without Directions when the API gives no right to them", () => {
    show(offerCard({ ...signedIn, directionsAvailable: false }));

    expect(screen.getByRole("link", { name: /^Call/ })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /^Directions/ })).not.toBeInTheDocument();
  });

  it("shows no action bar when the branch has neither a phone nor Directions", () => {
    const card = show(offerCard({ contactAccess: "AVAILABLE", directionsAvailable: false }));

    expect(card.querySelector(".card-actions")).toBeNull();
  });
});

describe("cards without actions", () => {
  it.each([
    ["a potential seller", potentialSellerCard(signedIn)],
    [
      "a permanently closed business",
      offerCard({ ...guest, operationalStatus: "PERMANENTLY_CLOSED" }),
    ],
  ])("%s has none (03 §4.7, DEC-034)", (_label, card) => {
    const article = show(card);

    expect(article.querySelector(".card-actions")).toBeNull();
    // The title, and no action: the verified mark leads to a legal page (BUG-101).
    const links = within(article).getAllByRole("link");
    const others = links.filter((link) => !link.getAttribute("href")!.startsWith("/en/legal/"));
    expect(others).toHaveLength(1);
  });
});
