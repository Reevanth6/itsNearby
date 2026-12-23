import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { publicOffersOf, type OffersPage } from "@/lib/public-offers";
import { apiOffers } from "@/test/public-offers";
import { OfferList } from "./OfferList";

const readMoreOffers = vi.hoisted(() =>
  vi.fn<(...args: unknown[]) => Promise<OffersPage | null>>(),
);
vi.mock("@/lib/public-offers", async (original) => ({
  ...(await original<typeof import("@/lib/public-offers")>()),
  readMoreOffers,
}));

// ST-066 design §3: the whole list, a page on a tap (AC-15; U-6, U-8).

const page = (count: number, from: number, nextCursor: string | null): OffersPage => ({
  offers: publicOffersOf(apiOffers(count, from)),
  nextCursor,
});
const show = (first: OffersPage) =>
  render(
    <OfferList
      locale="en"
      branch={{ id: "b-1", slug: "sharma" }}
      first={first}
      now={Date.parse("2026-12-14T08:00:00Z")}
    />,
  );
const titles = () =>
  screen.getAllByRole("heading", { level: 2 }).map((heading) => heading.textContent);
const more = () => screen.getByRole("button");
const press = () => act(async () => fireEvent.click(more()));

describe("the whole list of a business's offers", () => {
  beforeEach(() => readMoreOffers.mockReset());

  it("ends without a button when the first page is all", () => {
    show(page(2, 1, null));
    expect(titles()).toEqual(["Fan 1", "Fan 2"]);
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    // ST-066 s2: each title opens the offer's page, by the id alone when it has no slug.
    expect(screen.getByRole("link", { name: "Fan 2" })).toHaveAttribute(
      "href",
      "/en/b/sharma-b-1/o/offer-2",
    );
  });

  it("adds the next page, moves focus to its first card and says how many", async () => {
    readMoreOffers.mockResolvedValueOnce(page(2, 3, "c-3")).mockResolvedValueOnce(page(1, 5, null));
    show(page(2, 1, "c-2"));
    await press();
    expect(readMoreOffers).toHaveBeenCalledWith("b-1", "en", "c-2", expect.any(AbortSignal));
    expect(titles()).toEqual(["Fan 1", "Fan 2", "Fan 3", "Fan 4"]);
    expect(screen.getByRole("heading", { name: "Fan 3" })).toHaveFocus();
    expect(screen.getByRole("status")).toHaveTextContent("2 more shown");
    await press();
    expect(readMoreOffers).toHaveBeenLastCalledWith("b-1", "en", "c-3", expect.any(AbortSignal));
    expect(screen.getByRole("heading", { name: "Fan 5" })).toHaveFocus();
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("asks once however often it is pressed while it loads", async () => {
    let answer: (value: OffersPage) => void = () => undefined;
    readMoreOffers.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    show(page(1, 1, "c-2"));
    await press();
    expect(more()).toHaveTextContent("Loading…");
    expect(screen.getByRole("status")).toHaveTextContent("Loading…");
    expect(more()).toHaveAttribute("aria-disabled", "true");
    await press();
    expect(readMoreOffers).toHaveBeenCalledTimes(1);
    await act(async () => answer(page(1, 2, null)));
    expect(titles()).toEqual(["Fan 1", "Fan 2"]);
  });

  it("AC-15: a page that fails keeps the cards and can be asked for again", async () => {
    readMoreOffers.mockResolvedValueOnce(null).mockResolvedValueOnce(page(1, 2, null));
    show(page(1, 1, "c-2"));
    await press();
    expect(titles()).toEqual(["Fan 1"]);
    expect(screen.getByRole("status")).toHaveTextContent("We couldn't load more.");
    expect(more()).toHaveTextContent("Try again");
    expect(screen.getByRole("status")).not.toHaveClass("visually-hidden");
    await press();
    expect(readMoreOffers).toHaveBeenLastCalledWith("b-1", "en", "c-2", expect.any(AbortSignal));
    expect(titles()).toEqual(["Fan 1", "Fan 2"]);
  });

  it("an offer that moved between two pages is shown once", async () => {
    readMoreOffers.mockResolvedValueOnce(page(2, 2, "c-3")).mockResolvedValueOnce(page(1, 3, null));
    show(page(2, 1, "c-2"));
    await press();
    expect(titles()).toEqual(["Fan 1", "Fan 2", "Fan 3"]);
    expect(screen.getByRole("status")).toHaveTextContent("1 more shown");
    await press();
    expect(titles()).toEqual(["Fan 1", "Fan 2", "Fan 3"]);
    expect(screen.queryByRole("button")).toBeNull();
    // W1-U3: nothing was added, so nothing is said to be, and focus stays in the list.
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
    expect(screen.getByRole("heading", { name: "Fan 3" })).toHaveFocus();
  });

  it("a last page of repeats moves focus to the last card, as the button goes", async () => {
    readMoreOffers.mockResolvedValueOnce(page(1, 1, null));
    show(page(2, 1, "c-2"));
    more().focus();
    await press();
    expect(screen.queryByRole("button")).toBeNull();
    expect(screen.getByRole("heading", { name: "Fan 2" })).toHaveFocus();
  });

  it("the count said is this page's, never the one before's", async () => {
    readMoreOffers
      .mockResolvedValueOnce(page(2, 2, "c-3"))
      .mockResolvedValueOnce(page(1, 1, "c-4"));
    show(page(1, 1, "c-2"));
    await press();
    expect(screen.getByRole("status")).toHaveTextContent("2 more shown");
    await press();
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });

  it("a page of repeats with more behind it leaves the button and its focus", async () => {
    readMoreOffers.mockResolvedValueOnce(page(1, 1, "c-3"));
    show(page(1, 1, "c-2"));
    more().focus();
    await press();
    expect(more()).toHaveFocus();
    expect(more()).toHaveTextContent("Show more");
    expect(screen.getByRole("status")).toBeEmptyDOMElement();
  });

  it("a page that comes after the visitor left changes nothing", async () => {
    let answer: (value: OffersPage) => void = () => undefined;
    readMoreOffers.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    const view = show(page(1, 1, "c-2"));
    await press();
    const signal = readMoreOffers.mock.calls[0][3] as AbortSignal;
    view.unmount();
    expect(signal.aborted).toBe(true);
    await act(async () => answer(page(1, 2, null)));
    expect(document.body).toHaveTextContent("");
  });
});
