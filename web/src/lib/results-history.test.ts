import { beforeEach, describe, expect, it } from "vitest";
import { newHistoryEntry } from "@/test/search-results";
import { correctSearchUrl, pushSearch, searchAgain } from "./results-history";
import { arriveAtSearch } from "./search-arrival";

// ST-035 (DEC-026): the results page's URL changes, and what they mean for Back.

const url = () => window.location.pathname + window.location.search;

beforeEach(() => newHistoryEntry("/en/search?q=fan"));

describe("the results page's URL", () => {
  it("another search is another entry, and new", () => {
    arriveAtSearch();
    const before = window.history.length;

    pushSearch("q=light");

    expect(url()).toBe("/en/search?q=light");
    expect(window.history.length).toBeGreaterThanOrEqual(before);
    expect(arriveAtSearch()).toBe("new");
  });

  it("the same search again is the same entry, as new", () => {
    arriveAtSearch();
    const before = window.history.length;

    searchAgain("q=fan");

    expect(window.history.length).toBe(before);
    expect(arriveAtSearch()).toBe("new");
  });

  it("a search without any parameter has no bare question mark", () => {
    pushSearch("");

    expect(url()).toBe("/en/search");
  });
});

describe("a URL corrected from an effect", () => {
  it("changes after the page's effects, once Next.js follows the History API", async () => {
    correctSearchUrl("q=fan", "q=fan&r=10");
    expect(url()).toBe("/en/search?q=fan");

    await Promise.resolve();

    expect(url()).toBe("/en/search?q=fan&r=10");
  });

  it("keeps the mark of a search that has run, and adds none to one that hasn't", async () => {
    correctSearchUrl("q=fan", "q=fan&r=5");
    await Promise.resolve();
    expect(arriveAtSearch()).toBe("new");

    correctSearchUrl("q=fan&r=5", "q=fan&r=10");
    await Promise.resolve();
    expect(arriveAtSearch()).toBe("return");
  });

  it("is left alone when the visitor has gone to another page meanwhile", async () => {
    correctSearchUrl("q=fan", "q=fan&r=10");
    newHistoryEntry("/en/categories?q=fan");

    await Promise.resolve();

    expect(url()).toBe("/en/categories?q=fan");
  });

  it("never overwrites a newer search with the one its effect still saw", async () => {
    pushSearch("q=fan&lat=12.935&lon=77.624");

    correctSearchUrl("q=fan&r=10", "q=fan&lat=12.935&lon=77.624&r=10");
    await Promise.resolve();

    expect(url()).toBe("/en/search?q=fan&lat=12.935&lon=77.624");
  });

  it("knows its own search however the address bar spells it", async () => {
    newHistoryEntry("/en/search?q=ceiling%20fan");

    correctSearchUrl("q=ceiling+fan", "q=ceiling+fan&r=10");
    await Promise.resolve();

    expect(url()).toBe("/en/search?q=ceiling+fan&r=10");
  });
});
