import { act, fireEvent, render, screen } from "@testing-library/react";
import { renderToString } from "react-dom/server";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { weekOf } from "@/lib/hours-text";
import { storefront } from "@/test/profile";
import { WeekHours, type SpecialDay } from "./WeekHours";

// ST-097c (SCR-MC-07, PROV-05): the week, with today told in the browser as the page is cached.
const rows = storefront().hours.regular.filter((row) => row.dayOfWeek !== 7);
const view = (special: SpecialDay[] = []) => (
  <WeekHours locale="en" week={weekOf("en", rows, "Open 24 hours")} special={special} />
);

beforeEach(() => vi.useFakeTimers());
afterEach(() => vi.useRealTimers());

function showAt(localTime: string, special?: SpecialDay[]) {
  vi.setSystemTime(new Date(`${localTime}+05:30`));
  render(view(special));
  act(() => {
    vi.advanceTimersByTime(0);
  });
}

describe("the week's hours", () => {
  it("name no day as today on the server, whose page is cached", () => {
    expect(renderToString(view())).not.toMatch(/today\b(?!")/i);
  });

  it.each([
    ["2026-12-14T00:10:00", "Monday (today)", "Today: 9:00 am – 6:00 pm"],
    ["2026-12-20T23:50:00", "Sunday (today)", "Today: Closed"],
  ])("at %s in Bengaluru, %s", (time, day, today) => {
    showAt(time);

    expect(screen.getByText(day).parentElement).toHaveClass("today");
    expect(screen.getByText(today)).toBeInTheDocument();
  });

  it("say a holiday's own hours for today, not the week's (PROV-05)", () => {
    const special = [
      { dateFrom: "2026-12-10", dateTo: "2026-12-13", text: "Closed" },
      { dateFrom: "2026-12-14", dateTo: "2026-12-15", text: "10:00 am – 1:00 pm" },
      { dateFrom: "2026-12-14", dateTo: "2026-12-14", text: "4:00 pm – 7:00 pm" },
    ];
    showAt("2026-12-14T09:00:00", special);

    expect(screen.getByText("Today: 10:00 am – 1:00 pm, 4:00 pm – 7:00 pm")).toBeInTheDocument();
  });

  it("open with a tap and close with the next", () => {
    showAt("2026-12-14T09:00:00");
    const button = screen.getByRole("button", { name: "Show all days" });
    const week = document.getElementById(button.getAttribute("aria-controls")!)!;
    expect(button).toHaveAttribute("aria-expanded", "false");

    fireEvent.click(button);
    expect(button).toHaveAttribute("aria-expanded", "true");
    expect(button).toHaveTextContent("Show less");
    expect(week).toHaveClass("open");

    fireEvent.click(button);
    expect(week).not.toHaveClass("open");
  });
});
