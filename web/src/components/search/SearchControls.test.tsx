import { cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { EMPTY_SEARCH, type SearchState } from "@/lib/search-url";
import { fieldErrors } from "@/test/field-errors";
import { ActiveFilters, FilterButton, FilterSide, QuickFilters } from "./SearchControls";

// ST-097b, ST-035 (LOC-03, SRCH-08, 01 §3.5, DEC-082): every control is another search.

const CATEGORY_ID = "0193b000-0000-7000-8000-000000000011";
const onChange = vi.fn<(next: SearchState) => void>();
const fan: SearchState = { ...EMPTY_SEARCH, q: "fan" };
const side = (state: SearchState) => <FilterSide locale="en" state={state} onChange={onChange} />;
const button = (name: string | RegExp) => screen.getByRole("button", { name });
const tick = (role: "checkbox" | "radio", name: string) =>
  fireEvent.click(screen.getByRole(role, { name }));
const type = (name: string, value: string) =>
  fireEvent.change(screen.getByRole("textbox", { name }), { target: { value } });
const apply = () => fireEvent.click(button("Show results"));

beforeEach(() => {
  onChange.mockClear();
  // jsdom has the element but not its modal behaviour: stand in for the browser's.
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

describe("the filters", () => {
  it("are applied together, and nothing is searched before", () => {
    render(side(fan));

    tick("radio", "10 km");
    tick("radio", "Price, low to high");
    tick("checkbox", "Open now");
    tick("checkbox", "Verified businesses only");
    type("From", " 500 ");
    type("To", "2500");
    tick("checkbox", "Hourly");
    tick("checkbox", "Fixed price");
    tick("radio", "4 stars and up");
    expect(onChange).not.toHaveBeenCalled();
    apply();

    expect(onChange).toHaveBeenCalledExactlyOnceWith({
      ...fan,
      radiusKm: 10,
      sort: "PRICE_LOW",
      openNow: true,
      verifiedOnly: true,
      minPriceInr: 500,
      maxPriceInr: 2500,
      priceTypes: ["FIXED", "HOURLY"],
      minRating: 4,
    });
  });

  it("show what the URL says, also after Back", () => {
    const { rerender } = render(
      side({ ...fan, radiusKm: 20, priceTypes: ["QUOTE"], minPriceInr: 100, openNow: true }),
    );
    expect(screen.getByRole("radio", { name: "20 km" })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: "Price on enquiry" })).toBeChecked();
    expect(screen.getByRole("textbox", { name: "From" })).toHaveValue("100");
    expect(screen.getByRole("checkbox", { name: "Open now" })).toBeChecked();

    rerender(side(fan));

    expect(screen.getByRole("radio", { name: "Auto" })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: "Price on enquiry" })).not.toBeChecked();
    expect(screen.getByRole("textbox", { name: "From" })).toHaveValue("");
    expect(screen.getByRole("checkbox", { name: "Open now" })).not.toBeChecked();
  });

  it("go off when unticked (DEC-026 item 5)", () => {
    render(side({ ...fan, verifiedOnly: true, openNow: true, radiusKm: 5 }));

    tick("checkbox", "Verified businesses only");
    tick("checkbox", "Open now");
    tick("radio", "Auto");
    apply();

    expect(onChange).toHaveBeenCalledWith(fan);
  });

  it("are all cleared with one tap, the words and the category kept", () => {
    const search = { ...fan, categoryId: CATEGORY_ID };
    render(side({ ...search, minRating: 3, sort: "DISTANCE", maxPriceInr: 900, openNow: true }));

    fireEvent.click(button("Clear all"));

    expect(onChange).toHaveBeenCalledWith(search);
  });

  it.each([
    ["not a number", "cheap", ""],
    ["more than 1 crore", "", "10000001"],
    ["the lower price last", "900", "100"],
  ])("refuse a price that is %s, next to it, and search nothing", (_case, min, max) => {
    render(side(fan));
    type("From", min);
    type("To", max);

    apply();

    expect(screen.getByRole("alert")).toHaveTextContent("Enter whole rupees up to 1 crore");
    expect(screen.getByRole("textbox", { name: "From" })).toBeInvalid();
    expect(onChange).not.toHaveBeenCalled();
  });

  it("take a price's message away as soon as it can be used (BUG-050)", () => {
    render(side(fan));
    type("From", "900");
    type("To", "100");
    apply();

    type("To", "800");
    expect(fieldErrors()).toEqual([expect.stringContaining("Enter whole rupees up to 1 crore")]);
    type("To", "1000");
    expect(fieldErrors()).toEqual([]);
    expect(screen.getByRole("textbox", { name: "From" })).toBeValid();
    // Wrong again: quiet until the next press.
    type("To", "100");
    expect(fieldErrors()).toEqual([]);
    expect(onChange).not.toHaveBeenCalled();
  });

  it("don't offer In stock only, which is off for R0 (DEC-026 item 5)", () => {
    const { container } = render(side(fan));

    expect(container).not.toHaveTextContent(/in stock|available/i);
  });

  it("are offered in Kannada too", () => {
    render(<FilterSide locale="kn" state={fan} onChange={onChange} />);

    expect(screen.getByRole("checkbox", { name: "ಪರಿಶೀಲಿತ ವ್ಯಾಪಾರಗಳು ಮಾತ್ರ" })).not.toBeChecked();
  });
});

describe("the sheet on a phone", () => {
  const sheet = (state: SearchState) => (
    <FilterButton locale="en" state={state} onChange={onChange} />
  );
  const dialog = () => screen.queryByRole("dialog", { name: "Filters" });

  it("opens over the page, searches on Show results, and closes", () => {
    render(sheet(fan));
    expect(dialog()).toBeNull();

    fireEvent.click(button("Filters"));
    expect(dialog()).toBeVisible();
    tick("radio", "5 km");
    apply();

    expect(onChange).toHaveBeenCalledExactlyOnceWith({ ...fan, radiusKm: 5 });
    expect(dialog()).toBeNull();
  });

  it("closed without Show results, it changes nothing and forgets what was ticked", () => {
    render(sheet(fan));
    fireEvent.click(button("Filters"));
    tick("checkbox", "Open now");

    fireEvent.click(button("Close filters"));
    fireEvent.click(button("Filters"));

    expect(onChange).not.toHaveBeenCalled();
    expect(screen.getByRole("checkbox", { name: "Open now" })).not.toBeChecked();
  });

  it("closed by the browser (Esc), it can be opened again", () => {
    render(sheet(fan));
    fireEvent.click(button("Filters"));

    fireEvent(dialog()!, new Event("close"));
    expect(dialog()).toBeNull();
    fireEvent.click(button("Filters"));

    expect(dialog()).toBeVisible();
  });

  it("stays open on a price it can't use", () => {
    render(sheet(fan));
    fireEvent.click(button("Filters"));
    type("From", "cheap");

    apply();

    expect(within(dialog()!).getByRole("alert")).toBeVisible();
  });

  it("says how many filters are on, a price range as one", () => {
    const { rerender } = render(sheet({ ...fan, minPriceInr: 1, maxPriceInr: 9 }));
    expect(button("Filters (1)")).toBeVisible();

    rerender(
      sheet({
        ...fan,
        radiusKm: 5,
        sort: "DISTANCE",
        priceTypes: ["FIXED", "QUOTE"],
        maxPriceInr: 9,
        minRating: 3,
        verifiedOnly: true,
        openNow: true,
      }),
    );
    expect(button("Filters (7)")).toBeVisible();
  });
});

describe("the quick buttons", () => {
  it.each<[string, Partial<SearchState>]>([
    ["Open now", { openNow: true }],
    ["Nearest", { sort: "DISTANCE" }],
    ["Lowest price", { sort: "PRICE_LOW" }],
    ["Verified", { verifiedOnly: true }],
  ])("%s goes on with one tap and off with the next", (name, on) => {
    const quick = (state: SearchState) => (
      <QuickFilters locale="en" state={state} onChange={onChange} />
    );
    const { rerender } = render(quick(fan));
    expect(button(name)).toHaveAttribute("aria-pressed", "false");
    fireEvent.click(button(name));
    expect(onChange).toHaveBeenLastCalledWith({ ...fan, ...on });

    rerender(quick({ ...fan, ...on }));
    expect(button(name)).toHaveAttribute("aria-pressed", "true");
    fireEvent.click(button(name));
    expect(onChange).toHaveBeenLastCalledWith(fan);
  });
});

describe("active filters, each removed with one tap (01 §3.5)", () => {
  const active = (state: SearchState, categoryName: string | null = null) => (
    <ActiveFilters locale="en" state={state} categoryName={categoryName} onChange={onChange} />
  );
  const filtered: SearchState = {
    ...fan,
    categoryId: CATEGORY_ID,
    radiusKm: 10,
    priceTypes: ["FIXED", "HOURLY"],
    minPriceInr: 500,
    maxPriceInr: 2500,
    minRating: 3,
  };

  it.each<[string, Partial<SearchState>]>([
    ["Plumbing", { categoryId: null }],
    ["Within 10 km", { radiusKm: null }],
    ["Hourly", { priceTypes: ["FIXED"] }],
    ["₹500 to ₹2,500", { minPriceInr: null, maxPriceInr: null }],
    ["3 stars and up", { minRating: null }],
  ])("%s", (name, without) => {
    render(active(filtered, "Plumbing"));

    fireEvent.click(button(`Remove filter: ${name}`));

    expect(onChange).toHaveBeenCalledWith({ ...filtered, ...without });
  });

  it("none active, none shown; what a quick button shows isn't repeated", () => {
    render(active({ ...fan, openNow: true, verifiedOnly: true, sort: "DISTANCE" }));

    expect(screen.queryByRole("button")).toBeNull();
  });
});
