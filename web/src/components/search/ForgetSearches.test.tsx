import { render } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { offeredCategoryName, rememberOfferedCategory } from "@/lib/offered-categories";
import {
  clearSearches,
  keepSearch,
  keepSearchProgress,
  searchProgress,
  storedSearch,
} from "@/lib/search-store";
import { NOW, pageOfFans } from "@/test/search-results";
import { ForgetSearches } from "./ForgetSearches";

// ST-035 (DEC-026): the tab's searches go with their user, on whatever page the sign-out happens.

const auth = vi.hoisted(() => ({
  user: null as { id: string } | null,
  listeners: new Set<() => void>(),
}));
vi.mock("@/lib/auth", () => ({
  getSession: () => ({ user: auth.user }),
  subscribe: (listener: () => void) => {
    auth.listeners.add(listener);
    return () => auth.listeners.delete(listener);
  },
}));

function becomes(user: { id: string } | null): void {
  auth.user = user;
  auth.listeners.forEach((listener) => listener());
}

const isKept = () => storedSearch("a search", NOW) !== null && searchProgress("a search") !== null;

beforeEach(() => {
  auth.user = null;
  auth.listeners.clear();
  clearSearches();
  keepSearch("a search", pageOfFans(1, 20), NOW);
  keepSearchProgress("a search", { cardCount: 20, scrollY: 900 });
});

describe("when the user changes", () => {
  it.each([
    ["signs out", null],
    ["is replaced by another, with no guest between", { id: "user-2" }],
  ])("a user %s: the searches are gone at once, with no results page open", (_case, next) => {
    auth.user = { id: "user-1" };
    render(<ForgetSearches />);

    becomes(next);

    expect(storedSearch("a search", NOW)).toBeNull();
    expect(searchProgress("a search")).toBeNull();
  });

  it("a session restored after the page loaded counts: its sign-out empties them", () => {
    render(<ForgetSearches />);
    becomes({ id: "user-1" });
    expect(isKept()).toBe(true);

    becomes(null);

    expect(isKept()).toBe(false);
  });

  it("signing in keeps them: a guest's list goes on as the user's (SCR-MC-05)", () => {
    render(<ForgetSearches />);

    becomes({ id: "user-1" });

    expect(isKept()).toBe(true);
  });

  it("a token refresh keeps them: the user is the same", () => {
    auth.user = { id: "user-1" };
    render(<ForgetSearches />);

    becomes({ id: "user-1" });

    expect(isKept()).toBe(true);
  });

  it.each([
    ["signs out", null],
    ["is replaced by another", { id: "user-2" }],
  ])("a user %s: the names of offered categories stay (DEC-026 item 12)", (_case, next) => {
    // Catalog names, read only for an id the URL holds: forgetting them would rename the page.
    const plumbingId = "0193b000-0000-7000-8000-000000000011";
    rememberOfferedCategory("en", plumbingId, "Plumbing");
    auth.user = { id: "user-1" };
    render(<ForgetSearches />);

    becomes(next);

    expect(offeredCategoryName("en", plumbingId)).toBe("Plumbing");
  });

  it("stops listening when the layout goes", () => {
    render(<ForgetSearches />).unmount();

    expect(auth.listeners.size).toBe(0);
  });
});
