import { render } from "@testing-library/react";
import type { ReactNode } from "react";
import { describe, expect, it } from "vitest";
import type { AttributeDefinition } from "@/lib/offer-category";
import { anOffer } from "../catalog-fixtures";
import { aCategory, aDraft, fabric, sweep } from "./editor-fixtures";
import {
  attributeEntries,
  descriptionEntries,
  firstInputOf,
  moreEntries,
  nameEntries,
  priceValue,
  savedNowOf,
  stockEntries,
} from "./EditParts";
import { EMPTY_BATCH } from "./offer-draft";
import { baseOf, type EditGroup } from "./offer-edit";

// ST-053 slice e3a (design §43.11 items 3 and 13; E3-UX4, E3-UX5): where a flagged group's link
// puts focus, and the values the read-only view and the flags draw as text.

const textOf = (node: ReactNode) => render(<>{node}</>).container.textContent;

const remote: AttributeDefinition = {
  ...sweep,
  key: "remote",
  kind: "BOOLEAN",
  label: "Remote",
  unit: null,
};

describe("firstInputOf: the input a flagged group's link focuses", () => {
  const category = aCategory({ attributes: [fabric, sweep] });
  /** The first input of `group` in a form for `of`, holding `draft` over an offer saved so. */
  const inputOf = (group: EditGroup, of = category, draft = aDraft(), held = aDraft()) =>
    firstInputOf(group, { base: { ...baseOf(anOffer(), of), held }, draft });

  it.each([
    ["price", "offer-priceType"],
    ["stock", "offer-stockStatus"],
    ["names", "offer-newItem-name"],
    ["description", "offer-description"],
    ["sku", "offer-sku"],
    ["validUntil", "offer-validUntil"],
  ] as const)("%s goes to %s", (group, id) => {
    expect(inputOf(group)).toBe(id);
  });

  it("details go to the first detail that isn't identity, or nowhere", () => {
    expect(inputOf("details")).toBe("offer-attribute-1");
    expect(inputOf("details", aCategory({ attributes: [fabric] }))).toBeNull();
  });

  it("batches go to the first batch's days, or nowhere when there are none", () => {
    expect(inputOf("batches")).toBeNull();
    const draft = aDraft({ batches: [EMPTY_BATCH] });
    expect(inputOf("batches", category, draft)).toBe("offer-batch-0-days");
  });

  it("what makes it this item goes to the first of its inputs drawn, or nowhere (DEC-112)", () => {
    const service = aCategory({ kind: "SERVICE", attributes: [sweep] });
    const branded = aDraft({ brand: "Usha" });
    expect(inputOf("identity")).toBe("offer-newItem-brand");
    expect(inputOf("identity", service)).toBeNull();
    expect(inputOf("identity", { ...service, attributes: [sweep, fabric] })).toBe(
      "offer-attribute-1",
    );
    // A brand saved before, or typed over one another tab took away, is still drawn.
    expect(inputOf("identity", service, aDraft(), branded)).toBe("offer-newItem-brand");
    expect(inputOf("identity", service, branded)).toBe("offer-newItem-brand");
  });
});

describe("the values drawn as text", () => {
  it("draws a detail by its choice's label, its unit, yes or no, or nothing", () => {
    const category = aCategory({ attributes: [fabric, sweep, remote] });
    const draft = aDraft({
      attributes: new Map([
        ["fabric", "LINEN"],
        ["sweep", "1200"],
        ["remote", "true"],
      ]),
    });
    const identity = attributeEntries(draft, category, "en", true);
    expect(identity.map((entry) => entry.label)).toEqual(["Fabric"]);
    // A choice with no label is drawn by its value.
    expect(textOf(identity[0]!.value)).toBe("LINEN");
    const other = attributeEntries(draft, category, "en", false);
    expect(textOf(other[0]!.value)).toBe("\u20681200\u2069 \u2068mm\u2069");
    expect(other[1]!.value).toBe("Yes");
    const off = aDraft({ attributes: new Map([["remote", "false"]]) });
    expect(attributeEntries(off, category, "en", false).map((entry) => entry.value)).toEqual([
      null,
      "No",
    ]);
  });

  it("an offer with no stock has no stock entries; a quantity not given is nothing", () => {
    expect(stockEntries(anOffer({ stock: null }), "en")).toEqual([]);
    const stock = {
      status: "IN_STOCK" as const,
      quantity: null,
      confirmedAt: null,
      freshness: "UNKNOWN" as const,
    };
    expect(stockEntries(anOffer({ stock }), "en")[1]!.value).toBeNull();
  });

  it("draws a price with its notes", () => {
    const offer = anOffer({ price: { ...anOffer().price!, mrp: 2999 } });
    expect(textOf(priceValue(offer, "en"))).toMatch(/₹2,499.*MRP/);
  });

  it("says what is saved now for price and stock only", () => {
    expect(textOf(savedNowOf("stock", anOffer(), "en"))).toBe("Saved now: In stock");
    const outOfStock = anOffer({ stock: null });
    expect(textOf(savedNowOf("stock", outOfStock, "en"))).toMatch(/^Saved now: /);
    expect(savedNowOf("names", anOffer(), "en")).toBeNull();
  });
});

describe("the language a typed value is read in (E3-UX-B7)", () => {
  const draft = aDraft({
    name: "Fan",
    nameKn: "ಫ್ಯಾನ್",
    description: "Quiet",
    descriptionKn: "ಶಾಂತ",
    sku: "FAN-1",
  });
  const langOf = (value: ReactNode) =>
    render(<>{value}</>)
      .container.querySelector("bdi")
      ?.getAttribute("lang") ?? null;

  it.each(["en", "kn"] as const)(
    "on a page in %s, each name and description in its own",
    (page) => {
      const values = [...nameEntries(draft, page), ...descriptionEntries(draft, page)];
      expect(values.map(({ value }) => langOf(value))).toEqual(["en", "kn", "en", "kn"]);
    },
  );

  it("a SKU has no language of its own", () => {
    expect(langOf(moreEntries(draft, "general", "kn")[0]!.value)).toBeNull();
  });
});
