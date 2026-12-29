import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { RecentSearch } from "@/lib/recent-searches";
import { RecentSearchList } from "./RecentSearchList";

// ST-119 (SCR-MC-03, DEC-104): one recent search removed, and where the focus goes then.

const store = vi.hoisted(() => ({
  removeRecentSearch: vi.fn<(recent: unknown) => Promise<void>>(),
}));
vi.mock("@/lib/recent-searches", () => store);

const searches: RecentSearch[] = ["pg", "scooter", "fan"].map((text) => ({
  text,
  searchedAt: "2026-12-28T09:00:00Z",
}));

function List() {
  const [recents, setRecents] = useState(searches);
  return (
    <RecentSearchList
      locale="en"
      recents={recents}
      onChoose={() => {}}
      onRemoved={(removed) => setRecents((kept) => kept.filter((recent) => recent !== removed))}
    />
  );
}

const cross = (text: string) =>
  screen.getByRole("button", { name: `Remove ${text} from your recent searches` });
const shown = () =>
  screen.getAllByRole("listitem").map((item) => item.querySelector("button")!.textContent);

async function remove(text: string) {
  fireEvent.click(cross(text));
  await act(async () => {});
}

beforeEach(() => {
  store.removeRecentSearch.mockReset().mockResolvedValue();
});

describe("removing one recent search", () => {
  it("takes it away and moves the focus to the one that took its place", async () => {
    render(<List />);

    await remove("pg");

    expect(store.removeRecentSearch).toHaveBeenCalledExactlyOnceWith(searches[0]);
    expect(shown()).toEqual(["scooter", "fan"]);
    expect(cross("scooter")).toHaveFocus();
  });

  it("moves the focus to the last one when the last is removed", async () => {
    render(<List />);

    await remove("fan");

    expect(cross("scooter")).toHaveFocus();
  });

  it("removes the only one left", async () => {
    render(<List />);

    await remove("fan");
    await remove("scooter");
    await remove("pg");

    expect(screen.queryByRole("listitem")).toBeNull();
  });

  it("keeps it and says so when it couldn't be removed, until a retry works", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    store.removeRecentSearch.mockRejectedValueOnce(new Error("network"));
    render(<List />);

    await remove("pg");

    expect(shown()).toEqual(["pg", "scooter", "fan"]);
    expect(screen.getByRole("alert")).toHaveTextContent(
      "We couldn't remove that search. Try again.",
    );
    expect(warn).toHaveBeenCalledWith("Removing a recent search failed", expect.any(Error));
    await remove("pg");

    expect(screen.queryByRole("alert")).toBeNull();
    expect(shown()).toEqual(["scooter", "fan"]);
  });
});
