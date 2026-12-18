import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aContact, aLocation } from "@/components/admin/branches/fixtures";
import type { Session } from "@/lib/auth";
import type { BranchOutcome, ContactItem, LocationItem, ReviewPage } from "@/lib/branch-review-api";
import BranchesToCheckPage from "./page";

// ST-051 slice 5 (§26.5, UX §29): the flagged shop locations and phone changes, each list with its
// own states.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({
  listLocations:
    vi.fn<(cursor: string | null) => Promise<BranchOutcome<ReviewPage<LocationItem>>>>(),
  listContacts: vi.fn<(cursor: string | null) => Promise<BranchOutcome<ReviewPage<ContactItem>>>>(),
}));
vi.mock("@/lib/branch-review-api", () => api);

const moderator: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

function page<T>(items: T[], nextCursor: string | null = null) {
  return { status: "done" as const, value: { items, nextCursor } };
}

beforeEach(() => {
  auth.session = moderator;
  api.listLocations.mockReset().mockResolvedValue(page([aLocation()]));
  api.listContacts.mockReset().mockResolvedValue(page([aContact()]));
});

async function renderPage() {
  return act(async () => render(<BranchesToCheckPage />));
}

function section(name: string): HTMLElement {
  return screen.getByRole("region", { name });
}

async function more(name: string) {
  await act(async () =>
    fireEvent.click(within(section(name)).getByRole("button", { name: "Show more" })),
  );
}

describe("BranchesToCheckPage", () => {
  it("waits for the session and reads nothing", async () => {
    auth.session = { status: "unknown", user: null };
    await renderPage();
    expect(screen.getByText("Loading…")).toHaveAttribute("aria-busy", "true");
    expect(api.listLocations).not.toHaveBeenCalled();
    expect(api.listContacts).not.toHaveBeenCalled();
    expect(auth.restoreSession).toHaveBeenCalled();
  });

  it("asks a guest to sign in and come back, and reads nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("heading", { level: 1, name: "Branches to check" })).toBeVisible();
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/branches")),
    );
    expect(screen.getByText(/to check branches\./)).toBeVisible();
    expect(api.listLocations).not.toHaveBeenCalled();
  });

  it("shows each list loading on its own", async () => {
    api.listLocations.mockReturnValue(new Promise(() => {}));
    await renderPage();
    expect(screen.getByText("Loading shop locations…")).toHaveAttribute("aria-busy", "true");
    expect(within(section("Phone changes")).getByRole("table")).toBeVisible();
  });

  it("lists the flagged locations and phone changes, linked to their pages", async () => {
    api.listLocations.mockResolvedValue(
      page([
        aLocation(),
        aLocation({
          branchId: "branch-3",
          branchName: "Basavanagudi",
          status: "DRAFT",
          distanceMetres: null,
        }),
      ]),
    );
    api.listContacts.mockResolvedValue(
      page([
        aContact(),
        aContact({ branchId: "branch-4", branchName: "Malleshwaram", phones: [] }),
      ]),
    );
    await renderPage();
    expect(
      screen.getByText(/Shop locations and phone changes that need a staff check/),
    ).toBeVisible();
    const locations = within(section("Shop locations"));
    expect(
      locations.getByRole("table", { name: "Shop locations waiting for a check, oldest first" }),
    ).toBeVisible();
    expect(locations.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Branch",
      "Business",
      "Status",
      "Reason",
      "Moved",
      "Flagged on",
      "Changes in 30 days",
    ]);
    expect(locations.getByRole("link", { name: "Jayanagar" })).toHaveAttribute(
      "href",
      "/admin/branches/locations/branch-1",
    );
    const first = locations.getByRole("rowheader", { name: "Jayanagar" }).closest("tr")!;
    expect(
      within(first)
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual([
      "Sri Lakshmi Stores",
      "Published",
      "Moved far from the current location",
      "5.2 km",
      expect.stringContaining("2026"),
      "2",
    ]);
    const draft = locations.getByRole("rowheader", { name: "Basavanagudi" }).closest("tr")!;
    expect(within(draft).getByText("Draft (not published)")).toBeVisible();
    expect(within(draft).getByText("Not measured")).toBeVisible();

    const contacts = within(section("Phone changes"));
    expect(contacts.getAllByRole("columnheader").map((header) => header.textContent)).toEqual([
      "Branch",
      "Business",
      "Phones now shown",
      "Flagged on",
      "Changes in 30 days",
    ]);
    expect(contacts.getByRole("link", { name: "Indiranagar" })).toHaveAttribute(
      "href",
      "/admin/branches/contacts/branch-2",
    );
    expect(contacts.getByText("+919800000004")).toBeVisible();
    const noPhones = contacts.getByRole("rowheader", { name: "Malleshwaram" }).closest("tr")!;
    expect(within(noPhones).getByText("None")).toBeVisible();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();
  });

  it("keeps a refusal of one list from hiding the other, and retries only that list", async () => {
    api.listLocations.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    expect(within(section("Shop locations")).getByRole("alert")).toHaveTextContent(
      "The service isn't answering.",
    );
    expect(
      within(section("Phone changes")).getByRole("link", { name: "Indiranagar" }),
    ).toBeVisible();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();

    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(
      within(section("Shop locations")).getByRole("link", { name: "Jayanagar" }),
    ).toBeVisible();
    expect(api.listLocations).toHaveBeenCalledTimes(2);
    expect(api.listContacts).toHaveBeenCalledTimes(1);
  });

  it("says each list is empty on its own, and nothing to check only when both are", async () => {
    api.listContacts.mockResolvedValue(page([]));
    await renderPage();
    expect(screen.getByText("No phone changes to check.")).toBeVisible();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();
  });

  it("says nothing to check when both lists are empty", async () => {
    api.listLocations.mockResolvedValue(page([]));
    api.listContacts.mockResolvedValue(page([]));
    await renderPage();
    expect(screen.getByText("Nothing to check.")).toBeVisible();
    expect(screen.getByText("No shop locations to check.")).toBeVisible();
    expect(screen.getByText("No phone changes to check.")).toBeVisible();
  });

  it("doesn't call a list empty while it is refused, loading, or has more to read", async () => {
    api.listContacts.mockResolvedValue(page([]));
    api.listLocations.mockResolvedValue({ status: "refused", refusal: "forbidden" });
    const view = await renderPage();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();
    view.unmount();

    api.listLocations.mockReturnValue(new Promise(() => {}));
    const loading = await renderPage();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();
    loading.unmount();

    // A short or empty page with a cursor isn't the end of the list.
    api.listLocations.mockResolvedValue(page([], "next"));
    await renderPage();
    expect(screen.queryByText("Nothing to check.")).not.toBeInTheDocument();
    expect(screen.queryByText("No shop locations to check.")).not.toBeInTheDocument();
    expect(
      within(section("Shop locations")).getByRole("button", { name: "Show more" }),
    ).toBeVisible();
  });

  it("loads more by cursor, keeping focus on the button while there is more", async () => {
    api.listLocations
      .mockResolvedValueOnce(page([aLocation()], "p2"))
      .mockResolvedValueOnce(
        page([aLocation({ branchId: "branch-3", branchName: "Hebbal" })], "p3"),
      );
    await renderPage();
    await more("Shop locations");
    expect(api.listLocations).toHaveBeenLastCalledWith("p2");
    const locations = within(section("Shop locations"));
    expect(locations.getByRole("link", { name: "Jayanagar" })).toBeVisible();
    expect(locations.getByRole("link", { name: "Hebbal" })).toBeVisible();
    await waitFor(() => expect(locations.getByRole("button", { name: "Show more" })).toHaveFocus());
  });

  it("moves focus to the first new row when the button goes away", async () => {
    api.listContacts
      .mockResolvedValueOnce(page([aContact()], "p2"))
      .mockResolvedValueOnce(page([aContact({ branchId: "branch-5", branchName: "Yelahanka" })]));
    await renderPage();
    await more("Phone changes");
    const contacts = within(section("Phone changes"));
    expect(contacts.queryByRole("button", { name: "Show more" })).not.toBeInTheDocument();
    await waitFor(() => expect(contacts.getByRole("link", { name: "Yelahanka" })).toHaveFocus());
  });

  it("leaves focus alone when the last page had nothing new", async () => {
    api.listContacts
      .mockResolvedValueOnce(page([aContact()], "p2"))
      .mockResolvedValueOnce(page([]));
    await renderPage();
    await more("Phone changes");
    expect(within(section("Phone changes")).getAllByRole("row")).toHaveLength(2);
    expect(document.body).toHaveFocus();
  });

  it("disables the button while a page loads, and explains a refused page", async () => {
    let answer: (outcome: BranchOutcome<ReviewPage<LocationItem>>) => void = () => {};
    api.listLocations
      .mockResolvedValueOnce(page([aLocation()], "p2"))
      .mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await renderPage();
    await more("Shop locations");
    const locations = within(section("Shop locations"));
    expect(locations.getByRole("button", { name: "Loading…" })).toBeDisabled();

    await act(async () => answer({ status: "refused", refusal: "unavailable" }));
    expect(locations.getByRole("alert")).toHaveTextContent("The service isn't answering.");
    expect(locations.queryByRole("button", { name: "Try again" })).not.toBeInTheDocument();
    expect(locations.getByRole("link", { name: "Jayanagar" })).toBeVisible();
    await waitFor(() => expect(locations.getByRole("button", { name: "Show more" })).toHaveFocus());

    api.listLocations.mockResolvedValueOnce(page([], "p3"));
    await more("Shop locations");
    expect(api.listLocations).toHaveBeenLastCalledWith("p2");
    expect(locations.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("drops a late page of a list that ended (signed out meanwhile)", async () => {
    let answer: (outcome: BranchOutcome<ReviewPage<LocationItem>>) => void = () => {};
    api.listLocations
      .mockResolvedValueOnce(page([aLocation()], "p2"))
      .mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    await more("Shop locations");

    auth.session = { status: "guest", user: null };
    view.rerender(<BranchesToCheckPage />);
    auth.session = moderator;
    api.listLocations.mockResolvedValueOnce(page([aLocation()]));
    await act(async () => view.rerender(<BranchesToCheckPage />));
    await act(async () => answer(page([aLocation({ branchId: "late", branchName: "Late" })])));
    expect(screen.queryByRole("link", { name: "Late" })).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Jayanagar" })).toBeVisible();
  });

  it("drops a first page that answers after the list ended", async () => {
    let answer: (outcome: BranchOutcome<ReviewPage<LocationItem>>) => void = () => {};
    api.listLocations.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const view = await renderPage();
    auth.session = { status: "guest", user: null };
    view.rerender(<BranchesToCheckPage />);
    auth.session = moderator;
    api.listLocations.mockReturnValueOnce(new Promise(() => {}));
    await act(async () => view.rerender(<BranchesToCheckPage />));
    await act(async () => answer(page([aLocation({ branchName: "Late" })])));
    expect(screen.queryByRole("link", { name: "Late" })).not.toBeInTheDocument();
    expect(screen.getByText("Loading shop locations…")).toBeVisible();
  });
});
