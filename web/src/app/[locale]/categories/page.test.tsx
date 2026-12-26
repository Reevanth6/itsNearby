import { render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryDetail, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import { expectNotFound } from "@/test/expect-not-found";
import Categories, { metadata } from "./page";

const api = vi.hoisted(() => ({
  getClusters:
    vi.fn<(lang: string, options: { shortcuts: boolean }) => Promise<Lookup<Cluster[]>>>(),
  getCategories: vi.fn<(lang: string, filter?: CategoryFilter) => Promise<Lookup<Category[]>>>(),
  getCategory: vi.fn<(id: string, lang: string) => Promise<Lookup<CategoryDetail>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => api);
// A search carries the visitor's words, so it is the server's uncached read, not the taxonomy's.
const serverApi = vi.hoisted(() => ({
  searchCategories:
    vi.fn<(lang: string, q: string, cluster: string | undefined) => Promise<Lookup<Category[]>>>(),
}));
vi.mock("@/lib/server-api", () => serverApi);

const homeServicesCluster: Cluster = {
  code: "HOME_SERVICES",
  name: "Home services",
  isRestricted: false,
};
const retailCluster: Cluster = {
  code: "EVERYDAY_RETAIL",
  name: "Groceries & daily needs",
  isRestricted: false,
};

const homeServicesId = "0193b000-0000-7000-8000-000000000001";
const plumbingId = "0193b000-0000-7000-8000-000000000011";

const homeServices: Category = {
  id: homeServicesId,
  slug: "home-services",
  name: "Home services",
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  hasChildren: true,
  iconUrl: "/icons/home.svg",
};
const plumbing: Category = {
  id: plumbingId,
  slug: "plumbing",
  name: "Plumbing",
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  hasChildren: false,
  iconUrl: null,
};
const homeServicesDetail: CategoryDetail = {
  id: homeServicesId,
  slug: "home-services",
  name: "Home services",
  description: null,
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  parentId: null,
  ancestors: [],
  attributes: [],
};
const pipesDetail: CategoryDetail = {
  id: "0193b000-0000-7000-8000-000000000111",
  slug: "pipes",
  name: "Pipes",
  description: null,
  kind: "SERVICE",
  cluster: "HOME_SERVICES",
  parentId: plumbingId,
  ancestors: [
    { id: homeServicesId, slug: "home-services", name: "Home services" },
    { id: plumbingId, slug: "plumbing", name: "Plumbing" },
  ],
  attributes: [],
};

type Query = { cluster?: string | string[]; parentId?: string | string[]; q?: string | string[] };

async function renderCategories(locale: string, query: Query = {}) {
  render(
    await Categories({
      params: Promise.resolve({ locale }),
      searchParams: Promise.resolve(query),
    }),
  );
}

/** The category or cluster tiles: the one unordered list (the breadcrumb is an ordered one). */
function tiles() {
  const grid = screen.getAllByRole("list").find((list) => list.tagName === "UL");
  expect(grid).toBeDefined();
  return within(grid!)
    .getAllByRole("link")
    .map((link) => [link.textContent, link.getAttribute("href")]);
}

function breadcrumb() {
  return within(screen.getByRole("navigation", { name: /^(Breadcrumb|ಪುಟದ ಹಾದಿ)$/ }))
    .getAllByRole("link")
    .map((link) => [link.textContent, link.getAttribute("href")]);
}

function hiddenCluster() {
  return screen.getByRole("search").querySelector<HTMLInputElement>('input[name="cluster"]')?.value;
}

beforeEach(() => {
  api.getClusters.mockResolvedValue({
    status: "found",
    value: [homeServicesCluster, retailCluster],
  });
  api.getCategories.mockResolvedValue({ status: "found", value: [homeServices, plumbing] });
  api.getCategory.mockResolvedValue({ status: "found", value: homeServicesDetail });
  serverApi.searchCategories.mockResolvedValue({
    status: "found",
    value: [homeServices, plumbing],
  });
});

describe("All categories (SCR-MC-12, DEC-011)", () => {
  it("lists the clusters, each opening its categories", async () => {
    await renderCategories("en");

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("All categories");
    expect(tiles()).toEqual([
      ["Home services", "/en/categories?cluster=HOME_SERVICES"],
      ["Groceries & daily needs", "/en/categories?cluster=EVERYDAY_RETAIL"],
    ]);
    expect(api.getClusters).toHaveBeenCalledWith("en", { shortcuts: false });
    expect(api.getCategories).not.toHaveBeenCalled();
    expect(screen.queryByRole("navigation", { name: "Breadcrumb" })).toBeNull();
    expect(screen.getByRole("search")).toHaveAttribute("action", "/en/categories");
    expect(hiddenCluster()).toBeUndefined();
    expect(screen.getByRole("link", { name: "ಕನ್ನಡ" })).toHaveAttribute("href", "/kn/categories");
  });

  it("renders in Kannada with a switch back to the same page in English", async () => {
    await renderCategories("kn", { cluster: "HOME_SERVICES" });

    expect(screen.getByRole("navigation", { name: "ಪುಟದ ಹಾದಿ" })).toBeVisible();
    expect(screen.getByRole("link", { name: "ಎಲ್ಲಾ ವರ್ಗಗಳು" })).toHaveAttribute(
      "href",
      "/kn/categories",
    );
    expect(screen.getByRole("textbox", { name: "ವರ್ಗಗಳನ್ನು ಹುಡುಕಿ" })).toBeVisible();
    expect(screen.getByRole("link", { name: "English" })).toHaveAttribute(
      "href",
      "/en/categories?cluster=HOME_SERVICES",
    );
    expect(api.getClusters).toHaveBeenCalledWith("kn", { shortcuts: false });
  });

  it("says when there are no clusters yet", async () => {
    api.getClusters.mockResolvedValue({ status: "found", value: [] });

    await renderCategories("en");

    expect(screen.getByText("No categories here yet.")).toBeVisible();
    expect(screen.queryByRole("list")).toBeNull();
  });

  it("says when the categories couldn't be loaded", async () => {
    api.getClusters.mockResolvedValue({ status: "unavailable" });

    await renderCategories("en");

    expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
    expect(screen.queryByRole("list")).toBeNull();
  });

  describe("a cluster", () => {
    it("lists its categories; a parent opens its children, a leaf opens Results", async () => {
      await renderCategories("en", { cluster: "HOME_SERVICES" });

      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Home services");
      expect(api.getCategories).toHaveBeenCalledWith("en", { cluster: "HOME_SERVICES" });
      expect(tiles()).toEqual([
        ["Home services", `/en/categories?parentId=${homeServicesId}`],
        ["Plumbing", `/en/search?categoryId=${plumbingId}`],
      ]);
      expect(breadcrumb()).toEqual([["All categories", "/en/categories"]]);
      // A search here stays within the cluster.
      expect(hiddenCluster()).toBe("HOME_SERVICES");
    });

    it("is a 404 when the cluster doesn't exist", async () => {
      await expectNotFound(
        Categories({
          params: Promise.resolve({ locale: "en" }),
          searchParams: Promise.resolve({ cluster: "NO_SUCH_CLUSTER" }),
        }),
      );
      expect(api.getCategories).not.toHaveBeenCalled();
    });

    it("says it couldn't load, rather than a 404, while the clusters are unavailable", async () => {
      api.getClusters.mockResolvedValue({ status: "unavailable" });

      await renderCategories("en", { cluster: "HOME_SERVICES" });

      expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
    });

    it("says when the cluster's categories couldn't be loaded", async () => {
      api.getCategories.mockResolvedValue({ status: "unavailable" });

      await renderCategories("en", { cluster: "HOME_SERVICES" });

      expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
      expect(breadcrumb()).toEqual([["All categories", "/en/categories"]]);
    });

    it("takes the first value of a repeated parameter and ignores an empty search", async () => {
      await renderCategories("en", { cluster: ["HOME_SERVICES", "EVERYDAY_RETAIL"], q: "  " });

      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Home services");
      expect(api.getCategories).toHaveBeenCalledWith("en", { cluster: "HOME_SERVICES" });
    });
  });

  describe("a category's sub-categories", () => {
    it("lists them under a breadcrumb of its cluster and ancestors", async () => {
      api.getCategory.mockResolvedValue({ status: "found", value: pipesDetail });
      api.getCategories.mockResolvedValue({ status: "found", value: [plumbing] });

      await renderCategories("en", { parentId: pipesDetail.id });

      expect(api.getCategory).toHaveBeenCalledWith(pipesDetail.id, "en");
      expect(api.getCategories).toHaveBeenCalledWith("en", { parentId: pipesDetail.id });
      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Pipes");
      expect(breadcrumb()).toEqual([
        ["All categories", "/en/categories"],
        ["Home services", "/en/categories?cluster=HOME_SERVICES"],
        ["Home services", `/en/categories?parentId=${homeServicesId}`],
        ["Plumbing", `/en/categories?parentId=${plumbingId}`],
      ]);
      expect(hiddenCluster()).toBe("HOME_SERVICES");
      expect(screen.getByRole("link", { name: "ಕನ್ನಡ" })).toHaveAttribute(
        "href",
        `/kn/categories?parentId=${pipesDetail.id}`,
      );
    });

    it("leaves the cluster out of the breadcrumb and the search when it isn't known", async () => {
      api.getClusters.mockResolvedValue({ status: "unavailable" });
      api.getCategory.mockResolvedValue({ status: "found", value: homeServicesDetail });

      await renderCategories("en", { parentId: homeServicesId });

      expect(breadcrumb()).toEqual([["All categories", "/en/categories"]]);
      expect(hiddenCluster()).toBeUndefined();
      expect(tiles()).toHaveLength(2);
    });

    it("says when a category has no visible sub-categories", async () => {
      api.getCategories.mockResolvedValue({ status: "found", value: [] });

      await renderCategories("en", { parentId: homeServicesId });

      expect(screen.getByText("No categories here yet.")).toBeVisible();
    });

    it("is a 404 for an id that isn't a category id, without calling the API", async () => {
      await expectNotFound(
        Categories({
          params: Promise.resolve({ locale: "en" }),
          searchParams: Promise.resolve({ parentId: "../admin" }),
        }),
      );
      expect(api.getCategory).not.toHaveBeenCalled();
      expect(api.getClusters).not.toHaveBeenCalled();
    });

    it("ignores a parentId during a search", async () => {
      await renderCategories("en", { q: "plumb", parentId: "not-a-category" });

      expect(api.getCategory).not.toHaveBeenCalled();
      expect(serverApi.searchCategories).toHaveBeenCalledWith("en", "plumb", undefined);
      expect(api.getCategories).not.toHaveBeenCalled();
    });

    it("is a 404 for an unknown or hidden category", async () => {
      api.getCategory.mockResolvedValue({ status: "notFound" });

      await expectNotFound(
        Categories({
          params: Promise.resolve({ locale: "en" }),
          searchParams: Promise.resolve({ parentId: homeServicesId }),
        }),
      );
      expect(api.getCategories).not.toHaveBeenCalled();
    });

    it("says it couldn't load when the category is unavailable", async () => {
      api.getCategory.mockResolvedValue({ status: "unavailable" });

      await renderCategories("en", { parentId: homeServicesId });

      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("All categories");
      expect(screen.getByText("We couldn't load categories. Try again shortly.")).toBeVisible();
      expect(screen.queryByRole("navigation", { name: "Breadcrumb" })).toBeNull();
      expect(api.getCategories).not.toHaveBeenCalled();
    });
  });

  describe("search within categories", () => {
    it("searches every cluster with the trimmed query and keeps it in the box", async () => {
      serverApi.searchCategories.mockResolvedValue({ status: "found", value: [plumbing] });

      await renderCategories("en", { q: "  plumb  " });

      expect(serverApi.searchCategories).toHaveBeenCalledWith("en", "plumb", undefined);
      expect(api.getCategories).not.toHaveBeenCalled();
      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
        "Categories matching “plumb”",
      );
      expect(tiles()).toEqual([["Plumbing", `/en/search?categoryId=${plumbingId}`]]);
      expect(breadcrumb()).toEqual([["All categories", "/en/categories"]]);
      expect(screen.getByRole("textbox", { name: "Search categories" })).toHaveValue("plumb");
      expect(hiddenCluster()).toBeUndefined();
      expect(screen.getByRole("link", { name: "ಕನ್ನಡ" })).toHaveAttribute(
        "href",
        "/kn/categories?q=plumb",
      );
    });

    it("stays within the cluster it was started from", async () => {
      await renderCategories("kn", { q: "ನಲ್ಲಿ", cluster: "HOME_SERVICES" });

      expect(serverApi.searchCategories).toHaveBeenCalledWith("kn", "ನಲ್ಲಿ", "HOME_SERVICES");
      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("“ನಲ್ಲಿ” ಗೆ ಹೊಂದುವ ವರ್ಗಗಳು");
      expect(breadcrumb()).toEqual([
        ["ಎಲ್ಲಾ ವರ್ಗಗಳು", "/kn/categories"],
        ["Home services", "/kn/categories?cluster=HOME_SERVICES"],
      ]);
      expect(hiddenCluster()).toBe("HOME_SERVICES");
    });

    it("says when nothing matches", async () => {
      serverApi.searchCategories.mockResolvedValue({ status: "found", value: [] });

      await renderCategories("en", { q: "zzz" });

      expect(screen.getByText("No categories match “zzz”.")).toBeVisible();
    });

    it("cuts a query to the 60 UTF-16 code units the API accepts", async () => {
      await renderCategories("en", { q: "a".repeat(70) });

      expect(serverApi.searchCategories).toHaveBeenCalledWith("en", "a".repeat(60), undefined);
      expect(screen.getByRole("textbox", { name: "Search categories" })).toHaveAttribute(
        "maxlength",
        "60",
      );
    });

    it("drops a space the cut ends on", async () => {
      await renderCategories("en", { q: `${"a".repeat(59)} b` });

      expect(serverApi.searchCategories).toHaveBeenCalledWith("en", "a".repeat(59), undefined);
    });

    it("cuts a long Kannada query on whole characters", async () => {
      // "ಕಿ" is one character of 2 code units; 1 + 2 × 30 = 61, so the last "ಕಿ" is left out whole.
      await renderCategories("kn", { q: `ಅ${"ಕಿ".repeat(30)}` });

      expect(serverApi.searchCategories).toHaveBeenCalledWith(
        "kn",
        `ಅ${"ಕಿ".repeat(29)}`,
        undefined,
      );
    });
  });

  // SCR-WC-03 category pages are the indexed ones.
  it("is kept out of search indexes, with its links followed", () => {
    expect(metadata.robots).toEqual({ index: false, follow: true });
  });

  it("returns 404 for an unsupported locale without calling the API", async () => {
    await expectNotFound(
      Categories({ params: Promise.resolve({ locale: "fr" }), searchParams: Promise.resolve({}) }),
    );
    expect(api.getClusters).not.toHaveBeenCalled();
  });
});
