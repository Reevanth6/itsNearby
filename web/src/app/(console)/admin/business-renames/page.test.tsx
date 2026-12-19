import { act, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aRename } from "@/components/admin/renames/fixtures";
import type { Session } from "@/lib/auth";
import type { BranchOutcome, ReviewPage } from "@/lib/branch-review-api";
import type { RenameItem } from "@/lib/business-rename-api";
import NamesToCheckPage from "./page";

// ST-053 slice b0b (§21.3, §21.4): the waiting renames, oldest request first.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({
  listRenames: vi.fn<(cursor: string | null) => Promise<BranchOutcome<ReviewPage<RenameItem>>>>(),
}));
vi.mock("@/lib/business-rename-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

beforeEach(() => {
  auth.session = moderator;
  api.listRenames
    .mockReset()
    .mockResolvedValue({ status: "done", value: { items: [aRename()], nextCursor: null } });
});

async function renderPage() {
  return act(async () => render(<NamesToCheckPage />));
}

describe("NamesToCheckPage", () => {
  it("waits for the session and reads nothing", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toHaveAttribute("aria-busy", "true");
    expect(api.listRenames).not.toHaveBeenCalled();
  });

  it("asks a guest to sign in and come back, and reads nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/business-renames")),
    );
    expect(api.listRenames).not.toHaveBeenCalled();
  });

  it("lists each new name beside the current one, linked to its check", async () => {
    await renderPage();
    const table = screen.getByRole("table", {
      name: "New names waiting for a check, oldest first",
    });
    const row = within(table).getAllByRole("row")[1];
    expect(within(row).getByRole("link", { name: "Meera Couture" })).toHaveAttribute(
      "href",
      "/admin/business-renames/business-1",
    );
    expect(row).toHaveTextContent("Meera Tailoring Works");
    expect(row).toHaveTextContent("19 Dec 2026");
  });

  it("says when there is nothing to check", async () => {
    api.listRenames.mockResolvedValue({ status: "done", value: { items: [], nextCursor: null } });
    await renderPage();
    expect(screen.getByText("No new names to check.")).toBeVisible();
  });

  it("explains a refusal in the words of names", async () => {
    api.listRenames.mockResolvedValue({ status: "refused", refusal: "unavailable" });
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("The service isn't answering.");
    expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
  });
});
