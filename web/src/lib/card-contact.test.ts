import { describe, expect, it } from "vitest";
import { offerCard, potentialSellerCard, providerCard } from "@/test/search";
import { cardContactOf, cardSlugOf } from "./card-contact";

// ST-042 (design §4, ADR-12, DEC-033, DEC-034, LOC-05.1; security review S-3): what a card offers.
const signedIn = { contactAccess: "AVAILABLE", primaryPhone: "+919876543210" };

describe("a card's contact offer", () => {
  it("gives a signed-in user the dialer link and Directions where the API allows them", () => {
    expect(cardContactOf(offerCard({ ...signedIn, directionsAvailable: true }))).toEqual({
      access: "AVAILABLE",
      callHref: "tel:+919876543210",
      hasDirections: true,
    });
    expect(cardContactOf(offerCard({ ...signedIn, directionsAvailable: false }))).toMatchObject({
      hasDirections: false,
    });
  });

  it("calls only an E.164 phone (S-3)", () => {
    for (const primaryPhone of ["javascript:alert(1)", 919876543210, undefined]) {
      expect(cardContactOf(offerCard({ ...signedIn, primaryPhone }))).toMatchObject({
        callHref: null,
      });
    }
  });

  it("gives a guest sign-in, with Directions only for a place with a door (LOC-05.1)", () => {
    const guest = { contactAccess: "SIGN_IN_REQUIRED" };

    expect(cardContactOf(offerCard(guest))).toEqual({
      access: "SIGN_IN_REQUIRED",
      hasPhone: true,
      hasDirections: true,
    });
    expect(cardContactOf(providerCard(guest))).toEqual({
      access: "SIGN_IN_REQUIRED",
      hasPhone: true,
      hasDirections: false,
    });
  });

  it("asks a guest to sign in only for what the business has (BUG-035)", () => {
    const guest = { contactAccess: "SIGN_IN_REQUIRED", hasPhone: false };

    expect(cardContactOf(offerCard(guest))).toEqual({
      access: "SIGN_IN_REQUIRED",
      hasPhone: false,
      hasDirections: true,
    });
    expect(cardContactOf(providerCard(guest))).toBeNull();
    expect(cardContactOf(providerCard({ ...guest, hasPhone: true }))).not.toBeNull();
  });

  it("never gives a service area Directions, even if the API says so (LOC-05.1)", () => {
    const card = providerCard({ ...signedIn, directionsAvailable: true });

    expect(cardContactOf(card)).toMatchObject({ hasDirections: false });
  });

  it("offers nothing for a potential seller, a closed business or an unknown access", () => {
    expect(cardContactOf(potentialSellerCard(signedIn))).toBeNull();
    expect(
      cardContactOf(offerCard({ ...signedIn, operationalStatus: "PERMANENTLY_CLOSED" })),
    ).toBeNull();
    expect(
      cardContactOf(offerCard({ ...signedIn, operationalStatus: "TEMPORARILY_CLOSED" })),
    ).not.toBeNull();
    expect(cardContactOf(offerCard({ contactAccess: "LICENSED" }))).toBeNull();
    expect(cardContactOf(offerCard())).toBeNull();
  });
});

describe("a card's slug (UX-WEB-02)", () => {
  it("is kept only when it is a slug", () => {
    expect(cardSlugOf({ slug: "sharma-hardware-2" })).toBe("sharma-hardware-2");
    for (const slug of ["Sharma", "a/../b", "-a", "a--b", "", 7, undefined]) {
      expect(cardSlugOf({ slug })).toBeNull();
    }
  });
});
