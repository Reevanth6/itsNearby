import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { SearchProblem } from "@/lib/search-run";
import { SearchProblemNotice } from "./SearchProblemNotice";

// ST-035 (DEC-025 item 2, UX-ST-03, UX-ST-07): why results didn't load, and when to try again.

const NOW = Date.parse("2026-12-10T12:00:00Z");
const onRetry = vi.fn();
const show = (problem: SearchProblem) =>
  render(<SearchProblemNotice locale="en" problem={problem} onRetry={onRetry} />);
const button = () => screen.getByRole("button", { name: "Try again" });

beforeEach(() => {
  onRetry.mockClear();
  vi.useFakeTimers({ now: NOW });
});
afterEach(() => vi.useRealTimers());

describe("what stopped the results", () => {
  it("busy says so, and lets the visitor try again once the wait is over", () => {
    show({ status: "busy", retryAt: NOW + 2_500 });
    expect(screen.getByRole("alert")).toHaveTextContent("Search is busy. Try again in a moment.");
    act(() => vi.advanceTimersByTime(2_000));
    expect(button()).toBeDisabled();

    act(() => vi.advanceTimersByTime(1_000));
    expect(screen.getByRole("alert")).toHaveTextContent("Search was busy. You can try again now.");
    fireEvent.click(button());

    expect(onRetry).toHaveBeenCalledOnce();
  });

  it("the address's limit counts down, and is announced only at its start and end", () => {
    show({ status: "rateLimited", retryAt: NOW + 65_000 });
    expect(screen.getByText("Try again in 1:05.")).toBeVisible();
    expect(screen.getByRole("alert")).toHaveTextContent(/^Too many searches.$/);

    act(() => vi.advanceTimersByTime(60_000));
    expect(screen.getByText("Try again in 0:05.")).toBeVisible();
    expect(screen.getByRole("alert")).toHaveTextContent(/^Too many searches.$/);

    act(() => vi.advanceTimersByTime(5_000));
    expect(screen.getByRole("alert")).toHaveTextContent(
      "Too many searches. You can try again now.",
    );
    expect(screen.queryByText(/^Try again in/)).toBeNull();
    expect(button()).toBeEnabled();
    expect(vi.getTimerCount()).toBe(0);
  });

  it("a failure can be tried again at once, and gives its reference under Details", () => {
    show({ status: "failed", correlationId: "corr-1" });

    expect(button()).toBeEnabled();
    expect(screen.getByText("Reference: corr-1")).toBeInTheDocument();
  });

  it("a failure without a reference has no Details", () => {
    show({ status: "failed", correlationId: null });

    expect(screen.queryByText("Details")).toBeNull();
  });
});
