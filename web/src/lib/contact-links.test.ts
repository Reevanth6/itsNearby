import { describe, expect, it } from "vitest";
import { serviceArea, storefront } from "@/test/profile";
import { contactLinksOf, directionsHrefOf } from "./contact-links";
import { openExternal } from "./navigate";
import { profileActionOf } from "./profile-action";

// ST-042 (design §4, ADR-12, ADR-13.3, LOC-05.1; security review S-3, S-5): a signed-in user's
// links.
const phone = (value: string, isPrimary = false) => ({ kind: "PHONE" as const, value, isPrimary });

describe("contact links", () => {
  it("calls the primary phone, else the first; WhatsApp and Directions from the answer", () => {
    const branch = storefront({
      contacts: [
        phone("+919800000001"),
        phone("+919800000002", true),
        { kind: "WHATSAPP", value: "+919800000003", isPrimary: false },
        { kind: "EMAIL", value: "a@example.com", isPrimary: false },
      ],
    });

    expect(contactLinksOf(branch)).toEqual({
      call: { phone: "+919800000002", href: "tel:+919800000002" },
      whatsAppHref: "https://wa.me/919800000003",
      directionsHref: "https://www.google.com/maps/dir/?api=1&destination=12.9254,77.5936",
    });
    expect(contactLinksOf(storefront({ contacts: [phone("+919800000001")] })).call).toEqual({
      phone: "+919800000001",
      href: "tel:+919800000001",
    });
  });

  it("skips values that aren't E.164 and has nothing without contacts (S-3)", () => {
    const branch = storefront({
      contacts: [
        phone("javascript:alert(1)", true),
        { kind: "WHATSAPP", value: "98000 00003", isPrimary: false },
      ],
    });

    expect(contactLinksOf(branch)).toMatchObject({ call: null, whatsAppHref: null });
    expect(contactLinksOf(storefront()).call).toBeNull();
    const laterWhatsApp = storefront({
      contacts: [
        { kind: "WHATSAPP", value: "98000 00003", isPrimary: false },
        { kind: "WHATSAPP", value: "+919800000004", isPrimary: false },
      ],
    });
    expect(contactLinksOf(laterWhatsApp).whatsAppHref).toBe("https://wa.me/919800000004");
  });

  it("gives no Directions to a service area, or without a point or the right (LOC-05.1)", () => {
    const point = { lat: 12.9, lon: 77.5, addressText: null };

    expect(
      directionsHrefOf(serviceArea({ publicLocation: point, directionsAvailable: true })),
    ).toBeNull();
    expect(directionsHrefOf(storefront({ publicLocation: undefined }))).toBeNull();
    expect(directionsHrefOf(storefront({ directionsAvailable: false }))).toBeNull();
    expect(
      directionsHrefOf(storefront({ publicLocation: { ...point, lat: Number.NaN } })),
    ).toBeNull();
    expect(
      directionsHrefOf(storefront({ publicLocation: { ...point, lon: Infinity } })),
    ).toBeNull();
    expect(directionsHrefOf(storefront({ locationType: "HYBRID" }))).toContain(
      "destination=12.9254",
    );
  });
});

describe("profile actions in the URL (S-3)", () => {
  it.each([
    ["call", "call"],
    ["directions", "directions"],
    [["directions", "call"], "directions"],
    ["tel:+911234567890", null],
    [undefined, null],
  ] as const)("reads %j as %j", (value, expected) => {
    expect(profileActionOf(value as string | string[] | undefined)).toBe(expected);
  });
});

describe("leaving for another app", () => {
  it("navigates the page to the link", () => {
    openExternal("#dialed");

    expect(window.location.hash).toBe("#dialed");
  });
});
