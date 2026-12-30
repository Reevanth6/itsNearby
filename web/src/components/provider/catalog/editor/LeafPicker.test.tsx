import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, CategoryFilter, Cluster, Lookup } from "@/lib/api";
import type { CategoryFacts } from "@/lib/catalog-categories";
import { LeafPicker } from "./LeafPicker";
import type { PickerRow } from "./own-categories";
import { ProviderLocaleProvider } from "../../ProviderLocale";

// ST-053 slice e2's leaf picker (design §41.10 "The picker", D-E2-2, E2-UX1): own categories
// first, a search of the others with clusters, children opened by `?parentId=`, a leaf chosen.

const api = vi.hoisted(() => ({
  getCategories: vi.fn<(lang: string, filter?: CategoryFilter) => Promise<Lookup<Category[]>>>(),
  getClusters:
    vi.fn<(lang: string, options: { shortcuts: boolean }) => Promise<Lookup<Cluster[]>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => api);
const facts = vi.hoisted(() => ({
  readCategoryFacts: vi.fn<(id: string, locale: string) => Promise<CategoryFacts>>(),
}));
vi.mock("@/lib/catalog-categories", () => facts);
vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "guest", user: null }),
  restoreSession: () => Promise.resolve(),
}));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));

const category = (id: string, name: string, more: Partial<Category> = {}): Category => ({
  id,
  slug: id,
  name,
  kind: "PRODUCT",
  cluster: null,
  hasChildren: false,
  iconUrl: null,
  ...more,
});
const found = <T,>(value: T) => Promise.resolve({ status: "found" as const, value });
const NAMES: Record<string, string> = { fans: "Fans", home: "Home", hidden: "Hidden" };
const CHILDREN: Record<string, Category[]> = {
  home: [category("kitchen", "Kitchen", { hasChildren: true }), category("lamps", "Lamps")],
  kitchen: [category("mixers", "Mixers")],
  fans: [],
};

beforeEach(() => {
  facts.readCategoryFacts
    .mockReset()
    .mockImplementation((id) =>
      Promise.resolve(
        id === "hidden"
          ? { status: "gone" }
          : { status: "found", name: NAMES[id] ?? id, takesOffers: true, kind: "general" },
      ),
    );
  api.getCategories.mockReset().mockImplementation((_, filter = {}) => {
    if (filter.parentId !== undefined) return found(CHILDREN[filter.parentId] ?? []);
    return found(filter.q === "mixer" ? [category("mixers", "Mixers", { cluster: "HOME" })] : []);
  });
  api.getClusters
    .mockReset()
    .mockImplementation(() =>
      found([{ code: "HOME", name: "Home and kitchen", isRestricted: false }]),
    );
});

type Harness = { chosen: PickerRow[]; setPath: (path: string[] | null) => void };

async function renderPicker(props: { ids?: string[]; isLocked?: boolean; error?: string } = {}) {
  const harness: Harness = { chosen: [], setPath: () => undefined };
  function Picker() {
    const [path, setPath] = useState<string[] | null>(null);
    harness.setPath = setPath;
    return (
      <LeafPicker
        ownCategoryIds={props.ids ?? ["fans", "home", "hidden", "fans"]}
        chosenPath={path}
        error={props.error ?? null}
        isLocked={props.isLocked ?? false}
        onChoose={(row) => {
          harness.chosen.push(row);
          setPath(["Home", row.name]);
        }}
      />
    );
  }
  const view = await act(async () =>
    render(
      <ProviderLocaleProvider>
        <Picker />
      </ProviderLocaleProvider>,
    ),
  );
  return { harness, view };
}

const click = (name: string | RegExp) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));

async function search(text: string) {
  fireEvent.change(screen.getByLabelText("Search categories"), { target: { value: text } });
  await act(async () =>
    fireEvent.keyDown(screen.getByLabelText("Search categories"), { key: "Enter" }),
  );
}

describe("LeafPicker", () => {
  it("lists the business's own categories first, once each, without the hidden one", async () => {
    await renderPicker();
    const yours = screen.getByRole("region", { name: "Your business's categories" });
    expect(
      within(yours)
        .getAllByRole("button")
        .map((button) => button.textContent),
    ).toEqual(["Choose Fans", "See categories in Home"]);
    expect(facts.readCategoryFacts).toHaveBeenCalledTimes(3);
  });

  it("chooses a leaf, then shows its path with a way to change it", async () => {
    const { harness } = await renderPicker();
    await click("Choose Fans");
    expect(harness.chosen).toEqual([
      { id: "fans", name: "Fans", hasChildren: false, cluster: null },
    ]);
    expect(screen.getByText(/Category:/).textContent).toBe("Category: Home › Fans");
    expect(screen.queryByRole("region", { name: "Your business's categories" })).toBeNull();
    await click("Change category");
    expect(screen.getByRole("button", { name: "Choose Fans" })).toBeVisible();
    expect(screen.queryByRole("button", { name: "Change category" })).toBeNull();
  });

  it("shows the rows again when what was chosen comes to nothing", async () => {
    const { harness } = await renderPicker();
    await click("Choose Fans");
    await act(async () => harness.setPath(null));
    expect(screen.getByRole("button", { name: "Choose Fans" })).toBeVisible();
  });

  it("opens a category's children, deeper, and back, moving focus to what it opened", async () => {
    const { harness } = await renderPicker();
    await click("See categories in Home");
    expect(document.activeElement?.textContent).toMatch(/^Home has more specific/);
    expect(api.getCategories).toHaveBeenLastCalledWith("en", { parentId: "home" });
    await click("See categories in Kitchen");
    expect(document.activeElement?.textContent).toMatch(/^Kitchen has more specific/);
    await click("Back to Home");
    expect(document.activeElement?.textContent).toMatch(/^Home has more specific/);
    await click("Back to all categories");
    expect(screen.getByRole("region", { name: "Your business's categories" })).toBeVisible();
    await click("See categories in Home");
    await click("Choose Lamps");
    expect(harness.chosen.map((row) => row.id)).toEqual(["lamps"]);
    await click("Change category");
    expect(screen.getByRole("button", { name: "See categories in Home" })).toBeVisible();
  });

  it("says so when a category's children come back empty", async () => {
    await renderPicker();
    api.getCategories.mockResolvedValue({ status: "found", value: [] });
    await click("See categories in Home");
    expect(screen.getByText("No category matches. Try other words.")).toBeVisible();
  });

  it("searches the other categories on Enter and shows each row's cluster", async () => {
    await renderPicker();
    await search("  mixer ");
    expect(api.getCategories).toHaveBeenLastCalledWith("en", { q: "mixer" });
    const others = screen.getByRole("region", { name: "Other categories" });
    expect(within(others).getByRole("listitem").textContent).toBe("Choose Mixers Home and kitchen");
    await search("nothing");
    expect(screen.getByRole("status").textContent).toBe("No category matches. Try other words.");
  });

  it("searches nothing for empty words, and with the button too", async () => {
    await renderPicker();
    const reads = api.getCategories.mock.calls.length;
    await search("   ");
    expect(api.getCategories.mock.calls.length).toBe(reads);
    fireEvent.change(screen.getByLabelText("Search categories"), { target: { value: "mixer" } });
    fireEvent.keyDown(screen.getByLabelText("Search categories"), { key: "a" });
    expect(api.getCategories.mock.calls.length).toBe(reads);
    await click("Search");
    expect(screen.getByRole("button", { name: "Choose Mixers" })).toBeVisible();
  });

  it("keeps focus in the picker after Choose, Change and Back to all (B3)", async () => {
    await renderPicker();
    await click("Choose Fans");
    expect(document.activeElement?.textContent).toBe("Category: Home › Fans");
    await click("Change category");
    expect(screen.getByRole("heading", { name: "Your business's categories" })).toHaveFocus();
    await click("See categories in Home");
    await click("Back to all categories");
    expect(screen.getByRole("heading", { name: "Your business's categories" })).toHaveFocus();
  });

  it("goes to the search after Change when the business has no category of its own", async () => {
    await renderPicker({ ids: [] });
    await search("mixer");
    await click("Choose Mixers");
    await click("Change category");
    expect(screen.getByLabelText("Search categories")).toHaveFocus();
  });

  it("describes a row by its cluster, and says no match in a region there before", async () => {
    await renderPicker();
    const status = screen.getByRole("status");
    expect(status.textContent).toBe("");
    await search("mixer");
    expect(screen.getByRole("button", { name: "Choose Mixers" })).toHaveAccessibleDescription(
      "Home and kitchen",
    );
    await search("nothing");
    expect(screen.getByRole("status")).toBe(status);
    expect(status.textContent).toBe("No category matches. Try other words.");
  });

  it("leaves out a row or a cluster of another shape (S-99)", async () => {
    api.getCategories.mockImplementation((_, filter = {}) =>
      filter.parentId !== undefined
        ? found([])
        : found([
            { id: "bad", name: 7, hasChildren: false, cluster: null },
            { id: "worse", name: "Worse", hasChildren: "no", cluster: null },
            { id: "odd", name: "Odd", hasChildren: false, cluster: 3 },
            null,
            category("mixers", "Mixers", { cluster: "HOME" }),
          ] as unknown as Category[]),
    );
    api.getClusters.mockImplementation(() =>
      found([
        { code: "HOME", name: { en: "x" } },
        { code: "SHOP", name: "Shopping" },
      ] as unknown as Cluster[]),
    );
    await renderPicker();
    await search("mixer");
    const others = screen.getByRole("region", { name: "Other categories" });
    expect(
      within(others)
        .getAllByRole("listitem")
        .map((row) => row.textContent),
    ).toEqual(["Choose Mixers"]);
  });

  it("says a search whose rows are all of another shape found nothing", async () => {
    api.getCategories.mockImplementation((_, filter = {}) =>
      found(filter.parentId !== undefined ? [] : ([{ id: 1 }] as unknown as Category[])),
    );
    await renderPicker();
    await search("mixer");
    expect(screen.getByRole("status").textContent).toBe("No category matches. Try other words.");
  });

  it("shows no cluster it can't name", async () => {
    api.getClusters.mockReset().mockResolvedValue({ status: "unavailable" });
    await renderPicker();
    await search("mixer");
    expect(screen.getByRole("button", { name: "Choose Mixers" }).parentElement?.textContent).toBe(
      "Choose Mixers",
    );
  });

  it("says a failed search, and reads it again on Retry", async () => {
    await renderPicker();
    api.getCategories.mockResolvedValueOnce({ status: "unavailable" });
    await search("mixer");
    expect(screen.getByRole("alert").textContent).toContain("We couldn't load categories.");
    await click("Try again");
    expect(screen.getByRole("button", { name: "Choose Mixers" })).toBeVisible();
  });

  it("says when its own categories can't be read, and reads them again", async () => {
    facts.readCategoryFacts.mockResolvedValueOnce({ status: "unavailable" });
    await renderPicker({ ids: ["fans"] });
    await click("Try again");
    expect(screen.getByRole("button", { name: "Choose Fans" })).toBeVisible();
  });

  it("can't read its own categories when their children can't be", async () => {
    api.getCategories.mockResolvedValueOnce({ status: "unavailable" });
    await renderPicker({ ids: ["fans"] });
    expect(screen.getByRole("alert")).toBeVisible();
  });

  it("leaves out the section when the business has no category to show", async () => {
    await renderPicker({ ids: ["hidden"] });
    expect(screen.queryByRole("region", { name: "Your business's categories" })).toBeNull();
    await renderPicker({ ids: [] });
    expect(screen.getAllByRole("region", { name: "Other categories" })).toHaveLength(2);
  });

  it("takes nothing while a save is under way, and says its problem", async () => {
    await renderPicker({ isLocked: true, error: "Fill this in." });
    expect(screen.getByRole("button", { name: "Choose Fans" })).toBeDisabled();
    expect(screen.getByLabelText("Search categories")).toBeDisabled();
    expect(screen.getByRole("group", { name: "Category" })).toHaveAccessibleDescription(
      /Fill this in\./,
    );
  });

  it("drops answers that come after it is gone", async () => {
    let answer: (value: Lookup<Cluster[]>) => void = () => undefined;
    api.getClusters.mockReset().mockReturnValue(new Promise((resolve) => (answer = resolve)));
    let named: (value: CategoryFacts) => void = () => undefined;
    facts.readCategoryFacts.mockReturnValue(new Promise((resolve) => (named = resolve)));
    const { view } = await renderPicker({ ids: ["fans"] });
    view.unmount();
    await act(async () => answer({ status: "found", value: [] }));
    await act(async () =>
      named({ status: "found", name: "Fans", takesOffers: true, kind: "general" }),
    );
    expect(screen.queryByRole("group")).toBeNull();
  });
});
