import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { expectNotFound } from "@/test/expect-not-found";
import UnknownAddress from "./[...rest]/page";
import NotFound from "./not-found";

// ST-092 design §4.5: an address that no page has gets a page of ours, never a blank one.

const route = vi.hoisted(() => ({ locale: "en" }));
vi.mock("next/navigation", async (original) => ({
  ...(await original<typeof import("next/navigation")>()),
  useParams: () => route,
}));
vi.mock("@/components/AccountNav", () => ({ AccountNav: () => null }));

beforeEach(() => {
  route.locale = "en";
});

describe("an address that no page has", () => {
  it("is a 404", async () => {
    await expectNotFound(new Promise((resolve) => resolve(UnknownAddress())));
  });

  it("says so, and leads on", () => {
    render(<NotFound />);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("We can't find this page");
    expect(screen.getByRole("link", { name: "Go to search" })).toHaveAttribute(
      "href",
      "/en/search",
    );
  });

  it.each([
    ["kn", "/kn/search"],
    ["admin", "/en/search"], // /admin/typo: its first part is no language
  ])("under /%s leads to %s", (locale, search) => {
    route.locale = locale;
    render(<NotFound />);
    expect(screen.getAllByRole("link").map((link) => link.getAttribute("href"))).toContain(search);
  });
});
