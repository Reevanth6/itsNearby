import { act, fireEvent, render, screen } from "@testing-library/react";
import { useEffect } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { leaveResults } from "@/lib/results-return";
import { BackToResults } from "./BackToResults";

// ST-097c: a way back to the list at its place (DEC-026), only for a page opened from it.
const router = vi.hoisted(() => ({ back: vi.fn() }));
vi.mock("next/navigation", () => ({ useRouter: () => router }));

function Results() {
  useEffect(() => leaveResults, []);
  return <p>results</p>;
}
const back = () => screen.queryByRole("button", { name: "Back to results" });

beforeEach(() => {
  vi.useFakeTimers();
  router.back.mockClear();
});
afterEach(() => {
  // The page left last forgets it was the results.
  vi.runAllTimers();
  vi.useRealTimers();
});

describe("back to results", () => {
  it("steps back from a page opened from the results", () => {
    const { rerender } = render(<Results />);
    rerender(<BackToResults locale="en" />);

    fireEvent.click(back()!);

    expect(router.back).toHaveBeenCalledOnce();
  });

  it("isn't offered on a page opened another way", () => {
    render(<BackToResults locale="en" />);

    expect(back()).toBeNull();
  });

  it("isn't offered once another page came between", () => {
    const { rerender } = render(<Results />);
    rerender(<p>categories</p>);
    act(() => {
      vi.advanceTimersByTime(0);
    });
    rerender(<BackToResults locale="en" />);

    expect(back()).toBeNull();
  });
});
