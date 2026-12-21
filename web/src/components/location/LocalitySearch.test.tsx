import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { LocalitySearch } from "./LocalitySearch";

// ST-053 slice c1 (design §33.3): a form that needs a locality marks the search with its error,
// so the focus on a refused send (U51) and a screen reader find it. The search itself is tested
// with the location picker (LocationPicker.test.tsx).

vi.mock("@/lib/location-api", () => ({ MAX_LOCALITY_QUERY_LENGTH: 60, searchLocalities: vi.fn() }));

describe("LocalitySearch", () => {
  it("is marked invalid and described by a form's error, and is not otherwise", () => {
    const view = render(<LocalitySearch ref={null} locale="en" onChoose={vi.fn()} />);
    const search = screen.getByRole("searchbox", { name: "Search for an area" });
    expect(search).not.toHaveAttribute("aria-invalid");
    expect(search).not.toHaveAttribute("aria-describedby");
    view.rerender(
      <LocalitySearch ref={null} locale="en" onChoose={vi.fn()} errorId="locality-error" />,
    );
    expect(search).toHaveAttribute("aria-invalid", "true");
    expect(search).toHaveAttribute("aria-describedby", "locality-error");
  });
});
