import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import {
  aStaffBranch,
  aStaffBusiness,
  aSuspendedBusiness,
} from "@/components/admin/enforcement/fixtures";
import { aStaffWebsite } from "@/components/admin/websites/fixtures";
import type * as WebsiteApi from "@/lib/business-website-api";
import type * as EnforcementApi from "@/lib/enforcement-api";
import StaffBusinessPage from "./page";

// SCR-AD-13, the part R0 needs (ST-081 slice 3; design §3, §7).

const auth = vi.hoisted(() => ({
  session: { status: "signed-in", user: { id: "staff-1" } } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const route = vi.hoisted(() => ({ businessId: "business-1" }));
vi.mock("next/navigation", () => ({ useParams: () => route }));
const api = vi.hoisted(() => ({
  readStaffBusiness: vi.fn<typeof EnforcementApi.readStaffBusiness>(),
  mayActAsPlatformAdmin: vi.fn<typeof EnforcementApi.mayActAsPlatformAdmin>(),
  buyGrant: vi.fn<typeof EnforcementApi.buyGrant>(),
  enforce: vi.fn<typeof EnforcementApi.enforce>(),
}));
vi.mock("@/lib/enforcement-api", () => api);
const websites = vi.hoisted(() => ({
  stopShowingWebsite: vi.fn<typeof WebsiteApi.stopShowingWebsite>(),
}));
vi.mock("@/lib/business-website-api", () => websites);

beforeEach(() => {
  auth.session = { status: "signed-in", user: { id: "staff-1" } };
  route.businessId = "business-1";
  api.readStaffBusiness.mockReset().mockResolvedValue({ status: "done", value: aStaffBusiness() });
  api.mayActAsPlatformAdmin.mockReset().mockResolvedValue(true);
  api.buyGrant.mockReset().mockResolvedValue({ status: "done", value: "grant-1" });
  api.enforce.mockReset().mockResolvedValue({ status: "done", value: "SUSPENDED" });
});

const renderPage = () => act(async () => render(<StaffBusinessPage />));
const section = (name: string) => within(screen.getByRole("region", { name }));

async function press(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

async function send(opener: string, confirm: string, reason: string) {
  await press(opener);
  fireEvent.change(screen.getByRole("combobox"), { target: { value: reason } });
  fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
    target: { value: "Why this was done." },
  });
  fireEvent.change(screen.getByRole("textbox", { name: /Code/ }), { target: { value: "123456" } });
  await press(confirm);
}

describe("StaffBusinessPage", () => {
  it("shows the business, its people masked, its branches and its history", async () => {
    api.readStaffBusiness.mockResolvedValue({
      status: "done",
      value: aStaffBusiness({
        previousNames: { displayName: "Meera Stores", replacedAt: "2026-11-01T06:00:00Z" },
        hasRenameWaiting: true,
        branches: [
          aStaffBranch({ openFlags: ["CHANGE_LIMIT", "NEW_FLAG"] }),
          aStaffBranch({
            id: "branch-2",
            name: "Home visits",
            status: "DRAFT",
            locationType: "SERVICE_AREA_ONLY",
            localityName: null,
          }),
          aStaffBranch({ id: "branch-3", name: "Workshop", locationType: "HYBRID" }),
        ],
        history: [
          {
            dimension: "OPERATIONAL",
            from: "ACTIVE",
            to: "SUSPENDED",
            reasonCode: "FRAUD",
            at: "2026-12-01T06:00:00Z",
          },
          {
            dimension: "VERIFICATION",
            from: null,
            to: "VERIFIED",
            reasonCode: "DOCUMENTS_VERIFIED",
            at: "2026-11-01T06:00:00Z",
          },
        ],
      }),
    });
    await renderPage();
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Meera Tailoring");
    expect(screen.getByText(/Meera Stores, until 1 Nov 2026/)).toBeVisible();
    expect(screen.getByRole("link", { name: "A new name waits for a check" })).toHaveAttribute(
      "href",
      "/admin/business-renames/business-1",
    );
    expect(section("People").getByRole("listitem")).toHaveTextContent(
      "+91XXXXXX3210, owner, created the listing. Account: Active",
    );
    expect(section("People").getByRole("link")).toHaveAttribute("href", "/admin/users/user-9");
    expect(
      section("Branches")
        .getAllByRole("listitem")
        .map((item) => item.querySelector("p")?.textContent),
    ).toEqual([
      "Meera Tailoring Koramangala, Koramangala (shop): Published. " +
        "To check: 4th location change in 30 days; NEW_FLAG",
      "Home visits (no shop, service at the customer's place): Draft",
      "Workshop, Koramangala (shop, and service at the customer's place): Published",
    ]);
    expect(
      section("History")
        .getAllByRole("listitem")
        .map((item) => item.textContent?.split(". ")[1]),
    ).toEqual([
      "Open or closed: Active → Suspended (Fraud)",
      "Verification: Verified (DOCUMENTS_VERIFIED)",
    ]);
  });

  it("suspends it, says so, and shows why once it is read again", async () => {
    await renderPage();
    api.readStaffBusiness.mockResolvedValue({ status: "done", value: aSuspendedBusiness() });
    await send("Suspend this business", "Suspend", "FRAUD");
    expect(api.enforce.mock.calls[0][0]).toEqual({
      kind: "businesses",
      id: "business-1",
      action: "suspend",
    });
    expect(screen.getByRole("status")).toHaveTextContent("The business is suspended.");
    expect(screen.getByText(/^No, while it is suspended\./)).toBeVisible();
    expect(screen.getByRole("status")).toHaveFocus();
    expect(screen.getByText(/Suspended on 23 Dec 2026/).closest("p")).toHaveTextContent(
      "Fraud. “Two callers never got what they paid for.”",
    );
    expect(screen.getByRole("button", { name: "Lift the suspension" })).toBeVisible();
  });

  it("lifts a suspension at the version it read", async () => {
    api.readStaffBusiness.mockResolvedValue({ status: "done", value: aSuspendedBusiness() });
    await renderPage();
    await press("Lift the suspension");
    await press("Cancel");
    fireEvent.click(screen.getByRole("button", { name: "Lift the suspension" }));
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "MISTAKE" } });
    fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
      target: { value: "The callers had the wrong shop." },
    });
    fireEvent.change(screen.getByRole("textbox", { name: /Code/ }), {
      target: { value: "123456" },
    });
    await press("Lift the suspension");
    expect(api.enforce.mock.calls[0][0]).toEqual({
      kind: "businesses",
      id: "business-1",
      action: "reinstate",
      version: 8,
    });
  });

  it("suspends one branch, and lifts a suspended one at its own version", async () => {
    api.readStaffBusiness.mockResolvedValue({
      status: "done",
      value: aStaffBusiness({
        branches: [
          aStaffBranch(),
          aStaffBranch({
            id: "branch-2",
            name: "HSR shop",
            status: "SUSPENDED",
            version: 9,
            suspension: { reasonCode: null, note: null, at: "2026-12-23T06:00:00Z" },
          }),
        ],
      }),
    });
    await renderPage();
    expect(section("Branches").getByText(/The reason wasn't recorded\./)).toBeVisible();
    await send("Suspend: Meera Tailoring Koramangala", "Suspend", "SAFETY");
    await send("Lift the suspension: HSR shop", "Lift the suspension", "RESOLVED");
    expect(api.enforce.mock.calls.map((call) => call[0])).toEqual([
      { kind: "branches", id: "branch-1", action: "suspend" },
      { kind: "branches", id: "branch-2", action: "reinstate", version: 9 },
    ]);
  });

  it("keeps what it did, and the page, when the new read gets no answer", async () => {
    await renderPage();
    api.readStaffBusiness.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await send("Suspend this business", "Suspend", "FRAUD");
    expect(screen.getByRole("status")).toHaveTextContent("The business is suspended.");
    expect(screen.getByRole("alert")).toHaveTextContent("it may show how things were before.");
    expect(screen.getByRole("heading", { name: "People" })).toBeVisible();
    api.readStaffBusiness.mockResolvedValue({ status: "done", value: aSuspendedBusiness() });
    await press("Try again");
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Lift the suspension" })).toBeVisible();
  });

  it("says and focuses each branch's result, also when the words are the same", async () => {
    api.readStaffBusiness.mockResolvedValue({
      status: "done",
      value: aStaffBusiness({
        branches: [
          aStaffBranch({ name: "HSR shop" }),
          aStaffBranch({ id: "branch-2", name: "HSR shop" }),
        ],
      }),
    });
    await renderPage();
    const [first, second] = screen.getAllByRole("button", { name: "Suspend: HSR shop" });
    for (const opener of [first, second]) {
      await act(async () => fireEvent.click(opener));
      fireEvent.change(screen.getByRole("combobox"), { target: { value: "FRAUD" } });
      fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
        target: { value: "Why this was done." },
      });
      fireEvent.change(screen.getByRole("textbox", { name: /Code/ }), {
        target: { value: "123456" },
      });
      await press("Suspend");
      expect(screen.getByRole("status")).toHaveTextContent("HSR shop: The branch is suspended.");
      expect(screen.getByRole("status")).toHaveFocus();
    }
  });

  it("says that it read the page again after someone else's change", async () => {
    await renderPage();
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    await send("Suspend this business", "Suspend", "FRAUD");
    api.readStaffBusiness.mockResolvedValue({ status: "done", value: aSuspendedBusiness() });
    await press("Reload");
    expect(screen.getByRole("status")).toHaveTextContent("This page now shows how things are.");
    expect(screen.getByRole("status")).toHaveFocus();
  });

  it("offers a Moderator no change, and says who can", async () => {
    api.mayActAsPlatformAdmin.mockResolvedValue(false);
    await renderPage();
    expect(
      screen.getByText("Only a Platform Admin can suspend a business or a branch."),
    ).toBeVisible();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    // Nor a link to a page that would refuse them.
    expect(section("People").queryByRole("link")).not.toBeInTheDocument();
    expect(section("People").getByRole("listitem")).toHaveTextContent("+91XXXXXX3210, owner");
  });

  it("lets a Moderator take the website away, and shows it as the one before", async () => {
    // ST-121 design §5: a decision on a link is the Moderator's too, and needs no new code.
    api.mayActAsPlatformAdmin.mockResolvedValue(false);
    const shown = aStaffWebsite();
    api.readStaffBusiness.mockResolvedValueOnce({
      status: "done",
      value: aStaffBusiness({ website: shown }),
    });
    const previous = { url: shown.current!.url, endedAt: "2026-12-29T06:00:00Z" };
    api.readStaffBusiness.mockResolvedValue({
      status: "done",
      value: aStaffBusiness({ website: { ...shown, current: null, previous } }),
    });
    websites.stopShowingWebsite.mockResolvedValue({
      status: "done",
      value: { businessId: "business-1", version: 8 },
    });
    await renderPage();
    await press("Stop showing it");
    fireEvent.change(screen.getByRole("combobox"), { target: { value: "UNSAFE_OR_ADULT" } });
    fireEvent.change(screen.getByRole("textbox", { name: /Note/ }), {
      target: { value: "The browser warns of it." },
    });
    await press("Stop showing it");
    expect(websites.stopShowingWebsite.mock.calls[0].slice(0, 2)).toEqual([
      "business-1",
      {
        website: previous.url,
        reasonCode: "UNSAFE_OR_ADULT",
        note: "The browser warns of it.",
      },
    ]);
    expect(screen.getByRole("status")).toHaveTextContent("Customers no longer see the website.");
    expect(screen.getByRole("status")).toHaveFocus();
    expect(section("Website").getByText(/^https:.*, until 29 Dec 2026/)).toBeVisible();
    expect(section("Website").queryByRole("button")).not.toBeInTheDocument();
  });

  it("offers no change on an archived business, and says what is missing", async () => {
    const business = aStaffBusiness({ people: [], branches: [], website: aStaffWebsite() });
    api.readStaffBusiness.mockResolvedValue({
      status: "done",
      value: { ...business, statuses: { ...business.statuses, isArchived: true } },
    });
    await renderPage();
    expect(screen.getByText("Archived")).toBeVisible();
    expect(screen.getByText("No")).toBeVisible();
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
    expect(screen.getByText(/the listing came from our own data/)).toBeVisible();
    expect(screen.getByText("No branches.")).toBeVisible();
    expect(screen.getByText("No changes recorded.")).toBeVisible();
  });

  it("says why it can't show one, and reads again on Try again", async () => {
    api.readStaffBusiness.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await renderPage();
    await press("Try again");
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Meera Tailoring");
    api.readStaffBusiness.mockResolvedValueOnce({
      status: "refused",
      refusal: "conflict-of-interest",
    });
    route.businessId = "business-2";
    await renderPage();
    expect(screen.getByRole("alert")).toHaveTextContent("Another admin must do it.");
  });

  it("drops a late answer about the business it left", async () => {
    let answerFirst: (value: Awaited<ReturnType<typeof api.readStaffBusiness>>) => void = () => {};
    api.readStaffBusiness.mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)));
    const { rerender } = await renderPage();
    expect(screen.getByText("Loading the business…")).toBeVisible();
    route.businessId = "business-2";
    api.readStaffBusiness.mockResolvedValueOnce({
      status: "done",
      value: aStaffBusiness({ id: "business-2", name: "HSR Bakery" }),
    });
    await act(async () => rerender(<StaffBusinessPage />));
    await act(async () => answerFirst({ status: "done", value: aStaffBusiness() }));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("HSR Bakery");
  });

  it("reads nothing for a guest, and asks nothing about their role", async () => {
    auth.session = { status: "guest", user: null };
    await renderPage();
    expect(screen.getByRole("link", { name: "Sign in" })).toBeVisible();
    expect(api.readStaffBusiness).not.toHaveBeenCalled();
    expect(api.mayActAsPlatformAdmin).not.toHaveBeenCalled();
  });
});
