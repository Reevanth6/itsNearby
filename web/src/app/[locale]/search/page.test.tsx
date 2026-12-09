import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { expectNotFound } from "@/test/expect-not-found";
import Search from "./page";

// ST-024: the location chip asks for the approximate area from the browser.
vi.mock("@/lib/location-api", () => ({ getApproximateArea: () => Promise.resolve(null) }));

async function renderSearch(locale: string, q?: string) {
  render(
    await Search({ params: Promise.resolve({ locale }), searchParams: Promise.resolve({ q }) }),
  );
}

describe("search page shell (SCR-WC, ADR-13 list only)", () => {
  it("keeps the query in the search box", async () => {
    await renderSearch("en", "philips toothbrush");

    expect(screen.getByRole("combobox", { name: "Search a product, service or shop" })).toHaveValue(
      "philips toothbrush",
    );
  });

  it("shows the location chip next to the search box (UX SearchBar, LOC-01.9)", async () => {
    await renderSearch("en", "plumber");

    expect(
      await screen.findByRole("button", { name: "Choose your area, search location" }),
    ).toBeVisible();
  });

  it("shows the coming-soon notice in Kannada", async () => {
    await renderSearch("kn", "ನಲ್ಲಿ ರಿಪೇರಿ");

    expect(screen.getByText("ಹುಡುಕಾಟ ಫಲಿತಾಂಶಗಳು ಶೀಘ್ರದಲ್ಲೇ ಬರಲಿವೆ.")).toBeVisible();
    expect(screen.getByRole("button", { name: "ಹುಡುಕಿ" })).toBeVisible();
  });

  it("renders an empty box when there is no query", async () => {
    await renderSearch("en");

    expect(screen.getByRole("combobox")).toHaveValue("");
  });

  it("returns 404 for an unsupported locale", async () => {
    await expectNotFound(
      Search({ params: Promise.resolve({ locale: "fr" }), searchParams: Promise.resolve({}) }),
    );
  });
});
