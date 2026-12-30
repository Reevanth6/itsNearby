import jsQR from "jsqr";
import { describe, expect, it } from "vitest";
import type { CategoryDetail } from "@/lib/api";
import { qrModules } from "./qr-modules";
import { canMakeStandee, fitName, NAME_WIDTH_MM, standeeAddress, standeeLine } from "./standee";

// ST-098, DEC-083: who may make a standee, what it says, its address and the size of its name.

type Kind = CategoryDetail["kind"];
const category = (slug: string, kind: Kind, cluster: string, parents: string[] = []) => ({
  slug,
  kind,
  cluster,
  attributes: [] as { key: string }[],
  ancestors: parents.map((parent) => ({ id: parent, slug: parent, name: parent })),
});
const restaurant = category("restaurants", "MIXED", "FOOD_DINING");
const caterer = category("catering", "SERVICE", "FOOD_DINING");
const bakery = category("bakery", "PRODUCT", "EVERYDAY_RETAIL");
const cakes = category("cakes", "PRODUCT", "EVERYDAY_RETAIL", ["bakery"]);
const sweets = category("sweets-snacks", "PRODUCT", "EVERYDAY_RETAIL");
const grocer = category("supermarket", "PRODUCT", "EVERYDAY_RETAIL");
const optician = category("eye-clinics-opticians", "MIXED", "HEALTH_MEDICAL");
const plumber = category("plumbing", "SERVICE", "HOME_SERVICES");
const rental = {
  ...category("self-drive-rentals", "SERVICE", "AUTOMOTIVE"),
  attributes: [{ key: "rental_min_period" }],
};
const pg = {
  ...category("pg-hostels", "SERVICE", "SERVICE_PROVIDERS"),
  attributes: [{ key: "rental_min_period" }, { key: "stay_food" }],
};
const salon = category("salon-barber", "SERVICE", "BEAUTY_WELLNESS");

describe("what the standee says (DEC-083 items 1 and 7)", () => {
  it.each([
    ["a restaurant", [restaurant], "menu"],
    ["a caterer, though it is a service", [caterer], "menu"],
    ["a bakery and sweet shop, though they are everyday shops", [bakery, sweets], "menu"],
    ["a kind of bakery", [cakes], "menu"],
    ["a bakery that also sells groceries", [bakery, grocer], "shop"],
    ["a plumber and salon", [plumber, salon], "service"],
    ["a bike rental (DEC-085)", [rental], "rental"],
    ["a bike rental that also repairs bikes", [rental, plumber], "service"],
    ["a PG (DEC-112)", [pg], "rooms"],
    ["a PG that also rents bikes", [pg, rental], "rental"],
    ["a PG with a category customers can't see", [pg, null], "shop"],
    ["a rental with a category customers can't see", [rental, null], "shop"],
    ["a shop that also repairs", [grocer, plumber], "shop"],
    ["a restaurant that is also a salon", [restaurant, salon], "shop"],
    ["an optician", [optician], "shop"],
    ["a food place with a category customers can't see", [restaurant, null], "shop"],
    ["a service with a category customers can't see", [plumber, null], "shop"],
    ["no category", [], "shop"],
  ] as const)("%s", (_, categories, line) => {
    expect(standeeLine(categories)).toBe(line);
  });
});

describe("who may make one (DEC-083 item 3)", () => {
  const verified = { verificationStatus: "VERIFIED", operationalStatus: "ACTIVE" };

  it("is a verified business, for a branch customers can see", () => {
    expect(canMakeStandee(verified, "PUBLISHED")).toBe(true);
  });

  it.each([
    ["an unverified business", { ...verified, verificationStatus: "PENDING" }, "PUBLISHED"],
    ["a suspended business", { ...verified, operationalStatus: "SUSPENDED" }, "PUBLISHED"],
    ["a draft branch", verified, "DRAFT"],
    ["a suspended branch", verified, "SUSPENDED"],
  ])("is not %s", (_, business, status) => {
    expect(canMakeStandee(business, status)).toBe(false);
  });
});

describe("the code", () => {
  const address = standeeAddress("https://www.example.com", "0193b000-0000-7000-8000-0000000000c1");

  it("holds the branch by its id alone: no name and no language (DEC-083 item 6)", () => {
    expect(address).toBe("https://www.example.com/b/0193b000-0000-7000-8000-0000000000c1");
  });

  it("is read with the pin's white square over its middle", () => {
    const { size, path } = qrModules(address, "H", 4);
    const covered = 0.2 * (size - 8);
    const isUnderPin = (at: number) => Math.abs(at + 0.5 - size / 2) < covered / 2 + 0.5;
    const pixels = new Uint8ClampedArray((size * SCALE) ** 2 * 4).fill(255);
    for (const [, column, row] of path.matchAll(/M(\d+) (\d+)h/g)) {
      if (isUnderPin(Number(column)) && isUnderPin(Number(row))) continue;
      paint(pixels, size * SCALE, Number(column) * SCALE, Number(row) * SCALE);
    }

    expect(jsQR(pixels, size * SCALE, size * SCALE)?.data).toBe(address);
  });
});

const SCALE = 4;
/** One module in black. */
function paint(pixels: Uint8ClampedArray, side: number, left: number, top: number) {
  for (let y = top; y < top + SCALE; y++)
    pixels.fill(0, (y * side + left) * 4, (y * side + left + SCALE) * 4);
  for (let at = 3; at < pixels.length; at += 4) pixels[at] = 255;
}

describe("the name's size", () => {
  it("is the largest on one line for a short name", () => {
    expect(fitName(" Sri Ganesh  Mobiles ")).toEqual({
      lines: ["Sri Ganesh Mobiles"],
      sizeMm: 11,
    });
  });

  it("is on two even lines for a long name", () => {
    const { lines, sizeMm } = fitName("Raghavendra Plumbing and Electrical Works");
    expect(lines).toEqual(["Raghavendra Plumbing", "and Electrical Works"]);
    expect(sizeMm).toBe(7.8);
  });

  it("shrinks for one long word, and for a script the font lacks", () => {
    expect(fitName("W".repeat(120)).sizeMm).toBeCloseTo(NAME_WIDTH_MM / 129.6);
    expect(fitName("ಶ್ರೀ".repeat(8)).sizeMm).toBeLessThan(5);
  });
});
