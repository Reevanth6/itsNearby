import { act, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { BusinessLink } from "@/lib/business-link";
import { branchId } from "@/test/profile";
import OfferUnavailable from "./error";
import OfferNotFound from "./not-found";

const route = vi.hoisted(() => ({ params: {} as Record<string, string> }));
vi.mock("next/navigation", () => ({
  useParams: () => route.params,
  usePathname: () => "/en/b/x/o/y",
  useSearchParams: () => new URLSearchParams(route.params.query),
}));
const readBusinessLink = vi.hoisted(() =>
  vi.fn<(...args: unknown[]) => Promise<BusinessLink | null>>(),
);
vi.mock("@/lib/business-link", () => ({ readBusinessLink }));

beforeEach(() => {
  route.params = { locale: "en", branchPath: `words-i-made-up-${branchId}` };
  readBusinessLink.mockReset().mockResolvedValue(null);
});
const show = () => act(async () => render(<OfferNotFound />));

describe("an offer that isn't listed now (ST-066 A-4, S-3, AC-7)", () => {
  it("links to its business when that is public, in the API's words only", async () => {
    readBusinessLink.mockResolvedValue({ id: branchId, slug: "sharma", name: "Sharma Hardware" });
    await show();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("This isn't listed now");
    expect(screen.getByRole("link", { name: "See what Sharma Hardware offers" })).toHaveAttribute(
      "href",
      `/en/b/sharma-${branchId}`,
    );
    expect(screen.getByText("Sharma Hardware").tagName).toBe("BDI");
    // W2-U6, U8: it comes under the link already there, announced, on a page with a title.
    expect(screen.getAllByRole("link")[0]).toHaveTextContent("Back to search");
    expect(screen.getByText("Sharma Hardware").closest("[aria-live=polite]")).not.toBeNull();
    expect(document.title).toBe(`This isn't listed now | ${BRAND_NAME}`);
    expect(document.body.innerHTML).not.toContain("words-i-made-up");
  });

  it("names no business that isn't public", async () => {
    await show();
    expect(screen.getAllByRole("link")).toHaveLength(1);
    expect(screen.getByRole("link", { name: "Back to search" })).toHaveAttribute(
      "href",
      "/en/search",
    );
    expect(document.body.innerHTML).not.toContain("words-i-made-up");
  });

  it("asks for nothing without an id, and speaks English for an unknown language", async () => {
    route.params = { locale: "fr", branchPath: "sharma" };
    await show();
    expect(readBusinessLink).not.toHaveBeenCalled();
    expect(screen.getByText("This isn't listed now")).toBeVisible();
  });

  it("an answer after the visitor left changes nothing", async () => {
    let answer: (found: BusinessLink) => void = () => undefined;
    readBusinessLink.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    const view = await show();
    view.unmount();
    expect((readBusinessLink.mock.calls[0][2] as AbortSignal).aborted).toBe(true);
    await act(async () => answer({ id: "b", slug: null, name: "B" }));
    expect(document.body).toHaveTextContent("");
  });
});

describe("an offer that couldn't be read (A-9)", () => {
  it.each([
    ["en", "We couldn't load this page", "Try again"],
    ["kn", "ಈ ಪುಟವನ್ನು ತರಲಾಗಲಿಲ್ಲ", "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ"],
    ["fr", "We couldn't load this page", "Try again"],
  ])("says so in %s, and asks the server again", (locale, words, retry) => {
    route.params = { locale };
    render(<OfferUnavailable error={new Error("the read failed")} />);
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(words);
    expect(document.title).toBe(`${words} | ${BRAND_NAME}`);
    expect(screen.getByRole("heading", { level: 1 })).toHaveFocus();
    expect(screen.getByRole("link", { name: retry })).toHaveAttribute("href", "/en/b/x/o/y");
    expect(screen.getAllByRole("link").at(-1)).toHaveAttribute(
      "href",
      locale === "kn" ? "/kn" : "/en",
    );
  });

  it.each([
    ["action=call&x=1", "?action=call"],
    ["action=//evil", ""],
  ])("W2-U12: Try again keeps a known action only: %s", (query, kept) => {
    route.params = { locale: "en", query };
    render(<OfferUnavailable error={new Error("the read failed")} />);
    expect(screen.getByRole("link", { name: "Try again" })).toHaveAttribute(
      "href",
      `/en/b/x/o/y${kept}`,
    );
  });
});
