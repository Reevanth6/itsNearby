import { act, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aWebsite } from "@/components/admin/websites/fixtures";
import type { BranchOutcome, ReviewPage } from "@/lib/branch-review-api";
import type { WebsiteItem } from "@/lib/business-website-api";
import WebsitesToCheckPage from "./page";

// ST-121 (design §8 item 3): the waiting websites, oldest request first. The frame it shares with
// the names is tested on their page.

const auth = vi.hoisted(() => ({ session: null as unknown }));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: () => Promise.resolve(),
}));
const api = vi.hoisted(() => ({
  listWebsites: vi.fn<(cursor: string | null) => Promise<BranchOutcome<ReviewPage<WebsiteItem>>>>(),
}));
vi.mock("@/lib/business-website-api", () => api);

beforeEach(() => {
  auth.session = { status: "signed-in", user: { id: "user-1" } };
  api.listWebsites.mockReset().mockResolvedValue({
    status: "done",
    value: {
      items: [
        aWebsite(),
        aWebsite({
          businessId: "business-2",
          displayName: "Ravi Hardware",
          current: { url: "https://ravi.example.in", host: "ravi.example.in" },
        }),
      ],
      nextCursor: null,
    },
  });
});

const renderPage = () => act(async () => render(<WebsitesToCheckPage />));

describe("WebsitesToCheckPage", () => {
  it("lists each business with the link it asks for and the one customers see", async () => {
    await renderPage();

    const table = screen.getByRole("table", { name: "Websites waiting for a check, oldest first" });
    const [, first, second] = within(table).getAllByRole("row");
    expect(within(first).getByRole("link", { name: "Meera Tailoring Works" })).toHaveAttribute(
      "href",
      "/admin/business-websites/business-1",
    );
    expect(first).toHaveTextContent("https://meera.example.in/shop");
    expect(first).toHaveTextContent("No website");
    expect(first).toHaveTextContent("29 Dec 2026");
    expect(second).toHaveTextContent("https://ravi.example.in");
    // A link is opened from its own page, where the guidance is.
    expect(within(table).getAllByRole("link")).toHaveLength(2);
  });

  it("asks a guest to sign in and come back, and reads nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();

    expect(screen.getByRole("main")).toHaveTextContent("Sign in to check websites.");
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/business-websites")),
    );
    expect(api.listWebsites).not.toHaveBeenCalled();
  });

  it("says when there is nothing to check", async () => {
    api.listWebsites.mockResolvedValue({ status: "done", value: { items: [], nextCursor: null } });
    await renderPage();

    expect(screen.getByText("No websites to check.")).toBeVisible();
  });
});
