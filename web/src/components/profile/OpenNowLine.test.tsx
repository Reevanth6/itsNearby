import { act, render, screen } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { storefront } from "@/test/profile";
import { OpenNowLine } from "./OpenNowLine";
import { NOW_REFRESH_MS } from "./use-now";

// ST-042 (design §2, DEC-035, 01 §4.6-4.7, UX review §13): open now and live status in the browser.
beforeEach(() => {
  vi.useFakeTimers();
});

afterEach(() => {
  vi.useRealTimers();
});

function showAt(
  localTime: string,
  branch = storefront(),
  isBusinessClosed = false,
  locale: "en" | "kn" = "en",
) {
  vi.setSystemTime(new Date(`${localTime}+05:30`));
  const view = render(
    <OpenNowLine locale={locale} branch={branch} isBusinessClosed={isBusinessClosed} />,
  );
  act(() => {
    vi.advanceTimersByTime(0);
  });
  return view;
}

describe("open now line", () => {
  it("renders nothing on the server, so a cached page never shows a stale state", () => {
    const html = renderToString(
      <OpenNowLine locale="en" branch={storefront()} isBusinessClosed={false} />,
    );

    expect(html).toBe('<div class="open-now" aria-live="polite"></div>');
  });

  it("says open with the closing time", () => {
    showAt("2026-12-14T10:00:00");

    expect(screen.getByText("Open now · Closes 6:00 pm")).toBeInTheDocument();
  });

  it("re-reads the clock every minute: closed after closing, opening tomorrow by day name", () => {
    showAt("2026-12-14T17:59:30");
    act(() => {
      vi.advanceTimersByTime(NOW_REFRESH_MS);
    });

    expect(screen.getByText("Closed now · Opens Tuesday 9:00 am")).toBeInTheDocument();
  });

  it("re-reads the clock when the page becomes visible again", () => {
    showAt("2026-12-14T10:00:00");
    vi.setSystemTime(new Date("2026-12-14T19:00:00+05:30"));
    act(() => {
      document.dispatchEvent(new Event("visibilitychange"));
    });

    expect(screen.getByText("Closed now · Opens Tuesday 9:00 am")).toBeInTheDocument();
  });

  it("says an opening later today without a day", () => {
    const branch = storefront({
      hours: {
        ...storefront().hours,
        openNow: false,
        nextChange: { at: "2026-12-14T09:00:00+05:30", isOpenAfter: true },
      },
    });
    showAt("2026-12-14T07:00:00", branch);

    expect(screen.getByText("Closed now · Opens 9:00 am")).toBeInTheDocument();
  });

  it("says closed with no change for a closed business", () => {
    showAt(
      "2026-12-14T10:00:00",
      storefront({ hours: { ...storefront().hours, openNow: false, nextChange: null } }),
      true,
    );
    expect(screen.getByText("Closed now")).toBeInTheDocument();
  });

  it("says hours are not provided", () => {
    showAt(
      "2026-12-14T10:00:00",
      storefront({ hours: { regular: [], special: [], openNow: null, nextChange: null } }),
    );

    expect(screen.getByText("Hours not provided")).toBeInTheDocument();
  });

  it("speaks Kannada", () => {
    showAt("2026-12-14T10:00:00", storefront(), false, "kn");

    expect(screen.getByText(/^ಈಗ ತೆರೆದಿದೆ · ಮುಚ್ಚುವ ಸಮಯ:/)).toBeInTheDocument();
  });

  it("shows a live status until it expires, then not recently confirmed (PROV-06.1)", () => {
    const branch = storefront({
      liveStatus: {
        status: "BUSY",
        isCurrent: true,
        setAt: "2026-12-14T09:00:00+05:30",
        expiresAt: "2026-12-14T10:01:00+05:30",
      },
    });
    showAt("2026-12-14T10:00:00", branch);
    expect(screen.getByText("Busy right now")).toBeInTheDocument();

    act(() => {
      vi.advanceTimersByTime(NOW_REFRESH_MS);
    });
    expect(screen.queryByText("Busy right now")).not.toBeInTheDocument();
    expect(screen.getByText("Not recently confirmed")).toBeInTheDocument();
  });

  it("stops its timers when it unmounts", () => {
    const view = showAt("2026-12-14T10:00:00");

    view.unmount();

    expect(vi.getTimerCount()).toBe(0);
  });
});
