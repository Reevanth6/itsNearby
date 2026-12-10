import { fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { EMPTY_SEARCH, type SearchState } from "@/lib/search-url";
import { SearchControls } from "./SearchControls";

// ST-035 (LOC-03, SRCH-08, 01 §3.5): every control is another search.

const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";
const onChange = vi.fn<(next: SearchState) => void>();
const fan: SearchState = { ...EMPTY_SEARCH, q: "fan" };
const controls = (state: SearchState, categoryName: string | null = null) => (
  <SearchControls locale="en" state={state} categoryName={categoryName} onChange={onChange} />
);
const button = (name: string) => screen.getByRole("button", { name });
const apply = () => fireEvent.click(button("Apply filters"));

beforeEach(() => onChange.mockClear());

describe("radius and sort", () => {
  it("shows the chosen radius, and changes it (LOC-03)", () => {
    render(controls({ ...fan, radiusKm: 10 }));
    const radius = within(screen.getByRole("group", { name: "Distance" }));
    expect(radius.getByRole("button", { pressed: true })).toHaveTextContent("10 km");

    fireEvent.click(radius.getByRole("button", { name: "Auto" }));

    expect(onChange).toHaveBeenCalledWith({ ...fan, radiusKm: null });
  });

  it("changes the order", () => {
    render(controls(fan));
    const sort = within(screen.getByRole("group", { name: "Sort by" }));

    fireEvent.click(sort.getByRole("button", { name: "Price, low to high" }));

    expect(onChange).toHaveBeenCalledWith({ ...fan, sort: "PRICE_LOW" });
  });

  it("doesn't search again for what is already chosen", () => {
    render(controls(fan));

    fireEvent.click(button("Auto"));

    expect(onChange).not.toHaveBeenCalled();
  });
});

describe("the filters", () => {
  it("are applied together, and the panel closes with the focus kept", () => {
    const { container } = render(controls(fan));
    container.querySelector("details")!.open = true;

    fireEvent.click(screen.getByRole("checkbox", { name: "Hourly" }));
    fireEvent.click(screen.getByRole("checkbox", { name: "Fixed price" }));
    fireEvent.change(screen.getByRole("textbox", { name: "From" }), { target: { value: " 500 " } });
    fireEvent.change(screen.getByRole("textbox", { name: "To" }), { target: { value: "2500" } });
    fireEvent.click(screen.getByRole("radio", { name: "4 stars and up" }));
    apply();

    expect(onChange).toHaveBeenCalledWith({
      ...fan,
      priceTypes: ["FIXED", "HOURLY"],
      minPriceInr: 500,
      maxPriceInr: 2500,
      minRating: 4,
    });
    expect(container.querySelector("details")!.open).toBe(false);
    expect(container.querySelector("summary")).toHaveFocus();
  });

  it("show what the URL says, also after Back", () => {
    const { rerender } = render(controls({ ...fan, priceTypes: ["QUOTE"], minPriceInr: 100 }));
    expect(screen.getByRole("checkbox", { name: "Price on enquiry" })).toBeChecked();
    expect(screen.getByRole("textbox", { name: "From" })).toHaveValue("100");

    rerender(controls(fan));

    expect(screen.getByRole("checkbox", { name: "Price on enquiry" })).not.toBeChecked();
    expect(screen.getByRole("textbox", { name: "From" })).toHaveValue("");
  });

  it.each([
    ["not a number", "cheap", ""],
    ["more than 1 crore", "", "10000001"],
    ["the lower price last", "900", "100"],
  ])("refuse a price that is %s, next to it, and search nothing", (_case, min, max) => {
    render(controls(fan));
    fireEvent.change(screen.getByRole("textbox", { name: "From" }), { target: { value: min } });
    fireEvent.change(screen.getByRole("textbox", { name: "To" }), { target: { value: max } });

    apply();

    expect(screen.getByRole("alert")).toHaveTextContent("Enter whole rupees up to 1 crore");
    expect(screen.getByRole("textbox", { name: "From" })).toBeInvalid();
    expect(onChange).not.toHaveBeenCalled();
  });

  it("offers none the API or the load tests aren't ready for (DEC-026 items 5 and 8)", () => {
    const { container } = render(controls(fan));

    expect(container).not.toHaveTextContent(/open now|in stock|verified|available/i);
  });
});

describe("active filters, each removed with one tap (01 §3.5)", () => {
  const filtered: SearchState = {
    ...fan,
    categoryId: CATEGORY_ID,
    priceTypes: ["FIXED", "HOURLY"],
    minPriceInr: 500,
    maxPriceInr: 2500,
    minRating: 3,
  };

  it.each<[string, Partial<SearchState>]>([
    ["Plumbing", { categoryId: null }],
    ["Hourly", { priceTypes: ["FIXED"] }],
    ["₹500 to ₹2,500", { minPriceInr: null, maxPriceInr: null }],
    ["3 stars and up", { minRating: null }],
  ])("%s", (name, without) => {
    render(controls(filtered, "Plumbing"));

    fireEvent.click(button(`Remove filter: ${name}`));

    expect(onChange).toHaveBeenCalledWith({ ...filtered, ...without });
  });

  it("none active, none shown", () => {
    render(controls(fan));

    expect(screen.queryByRole("button", { name: /Remove filter/ })).toBeNull();
  });
});
