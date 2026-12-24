import { describe, expect, it } from "vitest";
import { serviceArea, storefront } from "@/test/profile";
import { localBusinessJsonLd } from "./profile-json-ld";

// ST-042 (design §1.6, 02 §4.2, LOC-05, UX-WEB-04, ADR-12): the profile's LocalBusiness JSON-LD.
const url = "https://www.example.com/en/b/sharma-hardware-0193b000-0000-7000-8000-0000000000aa";

describe("LocalBusiness JSON-LD", () => {
  it("gives a storefront its address, point and hours", () => {
    const jsonLd = localBusinessJsonLd(storefront(), "en", url);

    expect(jsonLd).toMatchObject({
      "@context": "https://schema.org",
      "@type": "LocalBusiness",
      "@id": url,
      url,
      name: "Sharma Hardware",
      description: "Pipes, taps and fittings.",
      address: {
        "@type": "PostalAddress",
        streetAddress: "12, 4th Main, Jayanagar",
        addressLocality: "Bengaluru",
        addressCountry: "IN",
      },
      geo: { "@type": "GeoCoordinates", latitude: 12.9254, longitude: 77.5936 },
    });
    expect((jsonLd.openingHoursSpecification as unknown[])[0]).toEqual({
      "@type": "OpeningHoursSpecification",
      dayOfWeek: "https://schema.org/Monday",
      opens: "09:00",
      closes: "18:00",
    });
    const branch = storefront({ name: "Jayanagar" });
    expect(localBusinessJsonLd(branch, "en", url).name).toBe("Sharma Hardware – Jayanagar");
  });

  it("gives a service area only the places it serves (LOC-05)", () => {
    const jsonLd = localBusinessJsonLd(
      serviceArea({ publicLocation: { lat: 1, lon: 2, addressText: "leak" } }),
      "en",
      url,
    );

    expect(jsonLd).not.toHaveProperty("address");
    expect(jsonLd).not.toHaveProperty("geo");
    expect(jsonLd.areaServed).toEqual([
      { "@type": "Place", name: "Jayanagar" },
      { "@type": "Place", name: "JP Nagar" },
      { "@type": "Place", name: "BTM Layout" },
      { "@type": "Place", name: "Banashankari" },
    ]);
  });

  it("never has a telephone or a rating (ADR-12, ST-070)", () => {
    const text = JSON.stringify(localBusinessJsonLd(storefront(), "en", url));

    expect(text).not.toMatch(/telephone|aggregateRating/);
  });

  it("leaves out an empty description and an address without text; names in Kannada", () => {
    const jsonLd = localBusinessJsonLd(
      storefront({
        description: null,
        publicLocation: { lat: 12.9, lon: 77.5, addressText: null },
      }),
      "kn",
      url,
    );

    expect(jsonLd).not.toHaveProperty("description");
    expect(jsonLd).not.toHaveProperty("address");
    expect(jsonLd).toHaveProperty("geo");
    expect(jsonLd.name).toBe("ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್");
  });

  it("closes a day open to midnight at 23:59 and leaves out emergency rows", () => {
    const branch = storefront({
      hours: {
        ...storefront().hours,
        regular: [
          { scheduleKind: "OPENING", dayOfWeek: 7, opensAt: "18:00", closesAt: "24:00" },
          { scheduleKind: "EMERGENCY", dayOfWeek: 1, opensAt: "00:00", closesAt: "24:00" },
        ],
      },
    });

    expect(localBusinessJsonLd(branch, "en", url).openingHoursSpecification).toEqual([
      {
        "@type": "OpeningHoursSpecification",
        dayOfWeek: "https://schema.org/Sunday",
        opens: "18:00",
        closes: "23:59",
      },
    ]);
  });
});
