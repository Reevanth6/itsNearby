import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import type { Category } from "@/lib/api";
import { expectNotFound } from "@/test/expect-not-found";
import Home from "./page";

const getCategories = vi.hoisted(() => vi.fn<(lang: string) => Promise<Category[]>>());
vi.mock("@/lib/api", () => ({ getCategories }));

const homeServices: Category = {
  id: "0193b000-0000-7000-8000-000000000001",
  slug: "home-services",
  name: "Home services",
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  hasChildren: true,
  iconUrl: "/icons/home.svg",
};

async function renderHome(locale: string) {
  render(await Home({ params: Promise.resolve({ locale }) }));
}

describe("customer home (SCR-WC, D009)", () => {
  it("shows the search box first and links categories under the current locale", async () => {
    getCategories.mockResolvedValue([homeServices]);

    await renderHome("en");

    expect(screen.getByRole("search")).toHaveAttribute("action", "/en/search");
    expect(
      screen.getByRole("textbox", { name: "Search a product, service or shop" }),
    ).toBeVisible();
    expect(screen.getByRole("link", { name: "Home services" })).toHaveAttribute(
      "href",
      "/en/c/home-services",
    );
    expect(getCategories).toHaveBeenCalledWith("en");
    // ST-013: guests can sign in from the header and come back here.
    expect(await screen.findByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fen",
    );
  });

  it("renders in Kannada with a switch back to English", async () => {
    getCategories.mockResolvedValue([]);

    await renderHome("kn");

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "ಬೆಂಗಳೂರಿನಲ್ಲಿ ನಿಮ್ಮ ಹತ್ತಿರದ ಉತ್ಪನ್ನಗಳು, ಅಂಗಡಿಗಳು ಮತ್ತು ಸೇವೆಗಳನ್ನು ಹುಡುಕಿ",
    );
    const languageSwitch = screen.getByRole("link", { name: "English" });
    expect(languageSwitch).toHaveAttribute("href", "/en");
    // WCAG 2.1 AA 3.1.2: the English label on a Kannada page is marked as English.
    expect(languageSwitch).toHaveAttribute("lang", "en");
    expect(languageSwitch).toHaveAttribute("hreflang", "en");
    expect(screen.getByRole("link", { name: "ವ್ಯಾಪಾರಗಳಿಗಾಗಿ" })).toHaveAttribute("href", "/provider");
  });

  it("shows the empty state when there are no categories", async () => {
    getCategories.mockResolvedValue([]);

    await renderHome("en");

    expect(screen.getByText("Categories will appear once the API is running.")).toBeVisible();
    expect(screen.queryByRole("list")).not.toBeInTheDocument();
  });

  it("returns 404 for an unsupported locale without calling the API", async () => {
    await expectNotFound(Home({ params: Promise.resolve({ locale: "fr" }) }));
    expect(getCategories).not.toHaveBeenCalled();
  });
});
