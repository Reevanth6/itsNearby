import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { expectNotFound } from "@/test/expect-not-found";
import SignInPage, { metadata } from "./page";

vi.mock("./SignInPageForm", () => ({
  SignInPageForm: ({ locale, returnTo }: { locale: string; returnTo: string }) => (
    <p data-testid="form" data-locale={locale} data-return-to={returnTo} />
  ),
}));

async function renderPage(locale: string, returnTo?: string | string[]) {
  render(
    await SignInPage({
      params: Promise.resolve({ locale }),
      searchParams: Promise.resolve({ returnTo }),
    }),
  );
}

describe("sign-in page (SCR-WC-12)", () => {
  it("passes a safe return path to the form", async () => {
    await renderPage("kn", "/kn/b/ravi?action=call");

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("ಸೈನ್ ಇನ್ ಮಾಡಿ");
    expect(screen.getByTestId("form")).toHaveAttribute("data-locale", "kn");
    expect(screen.getByTestId("form")).toHaveAttribute("data-return-to", "/kn/b/ravi?action=call");
  });

  it("sends a link from elsewhere back home instead", async () => {
    await renderPage("en", "//evil.example");

    expect(screen.getByTestId("form")).toHaveAttribute("data-return-to", "/en");
  });

  it("is not indexed", () => {
    expect(metadata.robots).toEqual({ index: false, follow: false });
  });

  it("returns 404 for an unsupported locale", async () => {
    await expectNotFound(
      SignInPage({ params: Promise.resolve({ locale: "fr" }), searchParams: Promise.resolve({}) }),
    );
  });
});
