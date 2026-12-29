import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aStaffBusiness } from "@/components/admin/enforcement/fixtures";
import type * as EnforcementApi from "@/lib/enforcement-api";
import { fieldErrors } from "@/test/field-errors";
import FindBusinessPage from "./page";

// ST-081 slice 3 (design §3, §7; security S-13): staff find a business by name or id.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const api = vi.hoisted(() => ({
  findBusinesses: vi.fn<typeof EnforcementApi.findBusinesses>(),
  mayActAsPlatformAdmin: vi.fn<typeof EnforcementApi.mayActAsPlatformAdmin>(),
}));
vi.mock("@/lib/enforcement-api", () => ({
  ...api,
  isPhoneLike: (text: string) => text.startsWith("98"),
}));

const { id, name, statuses } = aStaffBusiness();
const active = { id, name, statuses, localityName: "Koramangala" };
const archived = {
  id: "business-2",
  name: "Meera Stores",
  localityName: null,
  statuses: { ...statuses, isArchived: true },
};

beforeEach(() => {
  auth.session = { status: "signed-in", user: { id: "staff-1" } };
  api.mayActAsPlatformAdmin.mockReset().mockResolvedValue(true);
  api.findBusinesses.mockReset().mockResolvedValue({ status: "done", value: [active, archived] });
});

const field = () => screen.getByRole("textbox", { name: "Business name or id" });

async function search(text: string) {
  fireEvent.change(field(), { target: { value: text } });
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Search" })));
}

describe("FindBusinessPage", () => {
  it("waits for the session, then asks a guest to sign in and come back", () => {
    auth.session = { status: "unknown", user: null };
    const { rerender } = render(<FindBusinessPage />);
    expect(screen.getByRole("main")).toHaveAttribute("aria-busy", "true");
    auth.session = { status: "guest", user: null };
    rerender(<FindBusinessPage />);
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      expect.stringContaining(encodeURIComponent("/admin/businesses")),
    );
  });

  it("lists what it finds, each with its state and a link to its page", async () => {
    render(<FindBusinessPage />);
    await search("  meera ");
    expect(api.findBusinesses).toHaveBeenCalledWith("meera");
    expect(screen.getByRole("status")).toHaveTextContent("2 businesses found.");
    expect(
      screen.getByRole("list", { name: "Businesses found, nearest name first" }),
    ).toBeVisible();
    expect(screen.getByRole("link", { name: "Meera Tailoring" })).toHaveAttribute(
      "href",
      "/admin/businesses/business-1",
    );
    expect(screen.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Meera Tailoring, Koramangala. Active. Verified.",
      "Meera Stores. Archived. Verified.",
    ]);
  });

  it("says when it finds one, and when it finds none", async () => {
    render(<FindBusinessPage />);
    api.findBusinesses.mockResolvedValueOnce({ status: "done", value: [active] });
    await search("meera");
    expect(screen.getByRole("status")).toHaveTextContent("1 business found.");
    api.findBusinesses.mockResolvedValueOnce({ status: "done", value: [] });
    await search("nothing");
    expect(screen.getByRole("status")).toHaveTextContent("No business has a name like that.");
    expect(screen.queryByRole("listitem")).not.toBeInTheDocument();
  });

  it.each([
    ["ab", /at least 3 characters\.$/],
    ["98765 43210", /would stay in our logs/],
  ])("sends nothing for %s, and says why on the field", async (text, message) => {
    render(<FindBusinessPage />);
    await search(text);
    expect(fieldErrors()).toEqual([expect.stringMatching(message)]);
    expect(field()).toHaveFocus();
    expect(field()).toHaveAccessibleDescription(message);
    expect(api.findBusinesses).not.toHaveBeenCalled();
    fireEvent.change(field(), { target: { value: "meera" } });
    expect(fieldErrors()).toEqual([]);
  });

  it("offers the person search to a Platform Admin alone", async () => {
    await act(async () => render(<FindBusinessPage />));
    expect(screen.getByRole("link", { name: "Find a person" })).toBeVisible();
    cleanup();
    api.mayActAsPlatformAdmin.mockResolvedValue(false);
    await act(async () => render(<FindBusinessPage />));
    expect(screen.queryByRole("link", { name: "Find a person" })).not.toBeInTheDocument();
  });

  it("keeps nothing of one person's search for the next (UX-AD-05)", async () => {
    const { rerender } = render(<FindBusinessPage />);
    await search("meera");
    auth.session = { status: "signed-in", user: { id: "staff-2" } };
    await act(async () => rerender(<FindBusinessPage />));
    expect(field()).toHaveValue("");
    expect(screen.queryByRole("listitem")).not.toBeInTheDocument();
  });

  it("tries again after no answer", async () => {
    render(<FindBusinessPage />);
    api.findBusinesses.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await search("meera");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByRole("status")).toHaveTextContent("2 businesses found.");
  });

  it("shows only the latest search's answer", async () => {
    let answerFirst: (value: { status: "done"; value: [] }) => void = () => {};
    api.findBusinesses.mockReturnValueOnce(new Promise((resolve) => (answerFirst = resolve)));
    render(<FindBusinessPage />);
    await search("first");
    fireEvent.change(field(), { target: { value: "second" } });
    await act(async () => fireEvent.submit(screen.getByRole("search")));
    await act(async () => answerFirst({ status: "done", value: [] }));
    expect(screen.getByRole("status")).toHaveTextContent("2 businesses found.");
  });
});
