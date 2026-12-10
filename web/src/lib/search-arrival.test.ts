import { beforeEach, describe, expect, it } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import { arriveAtSearch } from "./search-arrival";

// ST-035 (SRCH-06, DEC-026): a search is restored only when the visitor returns to its history
// entry; anything else is a new search, which asks again and starts at the top.

/** Goes back or forward, and waits until the browser is there. */
function traverse(steps: number): Promise<void> {
  return new Promise((resolve) => {
    window.addEventListener("popstate", () => resolve(), { once: true });
    window.history.go(steps);
  });
}

beforeEach(() => newHistoryEntry());

describe("how the visitor arrived at a search", () => {
  it("a new entry is a new search: a submit, a link, a typed address", () => {
    expect(arriveAtSearch()).toBe("new");
  });

  it("the same entry again is a return: a reload, a second mount, trying again", () => {
    arriveAtSearch();

    expect(arriveAtSearch()).toBe("return");
  });

  it("back from another page is a return (AC-SRCH-06)", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/categories");

    await traverse(-1);

    expect(arriveAtSearch()).toBe("return");
  });

  it("a search submitted after going back to the home page is new", async () => {
    newHistoryEntry("/en");
    newHistoryEntry("/en/search?q=fan");
    arriveAtSearch();
    await traverse(-1);

    newHistoryEntry("/en/search?q=fan");

    expect(arriveAtSearch()).toBe("new");
  });

  it("forward to a search that was left is a return", async () => {
    arriveAtSearch();
    newHistoryEntry("/en/search?q=light");
    arriveAtSearch();
    await traverse(-1);
    await traverse(1);

    expect(arriveAtSearch()).toBe("return");
  });

  it("keeps the fields Next.js has in the entry, and works without any", () => {
    arriveAtSearch();
    expect(window.history.state).toMatchObject({ __NA: true });

    window.history.pushState(null, "", "/en/search?q=light");
    expect(arriveAtSearch()).toBe("new");
    expect(arriveAtSearch()).toBe("return");
  });
});
