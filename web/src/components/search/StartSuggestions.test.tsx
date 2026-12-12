import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { StartSuggestions } from "./StartSuggestions";

// ST-035 (DEC-027 step 1, 08 G-4): what the search page offers while nothing is typed.

const api = vi.hoisted(() => ({
  getClusters: vi.fn<(lang: string, filter: { shortcuts: boolean }) => Promise<unknown>>(),
}));
vi.mock("@/lib/api", () => ({ getClusters: api.getClusters }));

beforeEach(() => api.getClusters.mockReset());

describe("the suggestions where a search starts", () => {
  it("are the home page's shortcuts, in the page's language", async () => {
    const homeServices = { code: "HOME_SERVICES", name: "ಮನೆ ಸೇವೆಗಳು", isRestricted: false };
    api.getClusters.mockResolvedValue({ status: "found", value: [homeServices] });

    render(await StartSuggestions({ locale: "kn" }));

    expect(api.getClusters).toHaveBeenCalledWith("kn", { shortcuts: true });
    expect(screen.getByRole("heading", { level: 2 })).toHaveTextContent("ವರ್ಗಗಳನ್ನು ನೋಡಿ");
    expect(screen.getByRole("link", { name: "ಮನೆ ಸೇವೆಗಳು" })).toHaveAttribute(
      "href",
      "/kn/categories?cluster=HOME_SERVICES",
    );
    expect(screen.getByRole("link", { name: "ಎಲ್ಲಾ ವರ್ಗಗಳು" })).toHaveAttribute(
      "href",
      "/kn/categories",
    );
  });

  it("say so when the shortcuts can't be loaded, and still offer All categories", async () => {
    api.getClusters.mockResolvedValue({ status: "unavailable" });

    render(await StartSuggestions({ locale: "en" }));

    expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
    expect(screen.getByRole("link", { name: "All categories" })).toHaveAttribute(
      "href",
      "/en/categories",
    );
  });
});
