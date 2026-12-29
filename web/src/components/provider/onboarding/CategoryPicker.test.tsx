import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, Lookup } from "@/lib/api";
import type { Session } from "@/lib/auth";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { LanguageSwitch } from "../ProviderParts";
import { CategoryPicker, type ChosenCategory } from "./CategoryPicker";

// ST-053 slice f, step 2's category picker as the UX review of slice f left it (design §32 U53):
// the columns are named, the KN checkbox's name holds its visible words, and a chosen category is
// named in the page's language once a search finds it again. The picker's other rules are tested
// with its step (BasicsStep.test.tsx).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const taxonomy = vi.hoisted(() => ({
  getCategories: vi.fn<(lang: string, filter?: { q?: string }) => Promise<Lookup<Category[]>>>(),
  MAX_CATEGORY_QUERY_LENGTH: 60,
}));
vi.mock("@/lib/api", () => taxonomy);

function signedIn(): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  };
}

const tailoring = (name: string) =>
  ({
    id: "c-1",
    slug: "c-1",
    name,
    kind: "SERVICE",
    cluster: null,
    hasChildren: false,
  }) as Category;

function Harness() {
  const [primary, setPrimary] = useState<ChosenCategory | null>(null);
  const [more, setMore] = useState<ChosenCategory[]>([]);
  return (
    <>
      <LanguageSwitch />
      <CategoryPicker
        primary={primary}
        more={more}
        error={null}
        onPrimary={(next, rest) => {
          setPrimary(next);
          setMore(rest);
        }}
        onMore={setMore}
      />
    </>
  );
}

async function renderPicker() {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <Harness />
      </ProviderLocaleProvider>,
    ),
  );
}

beforeEach(() => {
  auth.session = signedIn();
  taxonomy.getCategories.mockReset().mockImplementation((lang) =>
    Promise.resolve({
      status: "found",
      value: [tailoring(lang === "kn" ? "ಟೈಲರಿಂಗ್" : "Tailoring")],
    }),
  );
});

describe("CategoryPicker after the UX review (U53)", () => {
  it("names its two columns above them", async () => {
    await renderPicker();
    expect(screen.getByText("Main category")).toBeVisible();
    expect(screen.getAllByText("Also")).toHaveLength(2);
  });

  it("names nothing above an empty list", async () => {
    taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
    await renderPicker();
    expect(screen.queryByText("Main category")).toBeNull();
  });

  it("ST-064: finds a closed category with the reason and nothing to choose", async () => {
    const clinics = {
      ...tailoring("Clinics & doctors"),
      id: "c-2",
      slug: "c-2",
      isClosedToBusinesses: true,
    };
    const open = { ...tailoring("Tailoring"), isClosedToBusinesses: false };
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: [clinics, open] });
    await renderPicker();
    const said = screen.getAllByRole("status").at(-1);
    expect(said).toHaveTextContent("Clinics & doctors: We can't list this kind of business yet.");
    expect(said).toHaveTextContent("please don't choose another category for it");
    expect(screen.getAllByRole("radio")).toHaveLength(1);
    expect(screen.getAllByRole("checkbox")).toHaveLength(1);
    expect(screen.getByRole("radio", { name: "Main category: Tailoring" })).toBeVisible();
  });

  it("BUG-081: says why, and who can join, once for each check that is missing", async () => {
    const closed = (slug: string, name: string) => ({
      ...tailoring(name),
      id: slug,
      slug,
      isClosedToBusinesses: true,
    });
    taxonomy.getCategories.mockResolvedValue({
      status: "found",
      value: [
        closed("clinics-doctors", "Clinics & doctors"),
        closed("home-made-food-tiffin", "Home-made food & tiffin services"),
        closed("dentist", "Dentist"),
      ],
    });
    await renderPicker();

    const said = within(screen.getAllByRole("status").at(-1)!);
    expect(said.getAllByRole("listitem").map((item) => item.textContent)).toEqual([
      "Clinics & doctors · Dentist: We can't list this kind of business yet. We can't check a " +
        "medical registration yet. Medicine shops, opticians and vets can join.",
      "Home-made food & tiffin services: We can't list this kind of business yet. We can't check " +
        "a food licence (FSSAI) yet. Restaurants, bakeries and caterers can join.",
    ]);
    const more = said.getByRole("link", { name: "See who can join (opens in a new tab)" });
    expect(more).toHaveAttribute("href", "/en/for-business#who-can-join");
    expect(more).toHaveAttribute("target", "_blank");
  });

  it("BUG-081: a search that finds nothing leads to who can join as well", async () => {
    taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: [] });
    await renderPicker();
    expect(screen.getByText("No category matches. Try another word.")).toBeVisible();
    expect(screen.getByRole("link", { name: /See who can join/ })).toBeVisible();
  });

  it("ST-064: a category closed after it was chosen stays chosen", async () => {
    await renderPicker();
    await act(async () =>
      fireEvent.click(screen.getByRole("radio", { name: "Main category: Tailoring" })),
    );
    taxonomy.getCategories.mockResolvedValue({
      status: "found",
      value: [{ ...tailoring("Tailoring"), isClosedToBusinesses: true }],
    });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Find" })));
    expect(screen.getByRole("radio", { name: "Main category: Tailoring" })).toBeChecked();
    expect(screen.queryByText(/We can't list/)).toBeNull();
  });

  it("re-names a chosen category in the new language; its KN box names its words", async () => {
    await renderPicker();
    await act(async () =>
      fireEvent.click(screen.getByRole("radio", { name: "Main category: Tailoring" })),
    );
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "ಕನ್ನಡ" })));
    expect(screen.getByRole("radio", { name: "ಮುಖ್ಯ ವರ್ಗ: ಟೈಲರಿಂಗ್" })).toBeChecked();
    expect(screen.getByRole("checkbox", { name: "ಟೈಲರಿಂಗ್ – ಇದೂ ಸಹ" })).toBeDisabled();
  });

  it("keeps the chosen name when the new search doesn't find it", async () => {
    await renderPicker();
    await act(async () =>
      fireEvent.click(screen.getByRole("radio", { name: "Main category: Tailoring" })),
    );
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: [] });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "ಕನ್ನಡ" })));
    expect(screen.getByRole("radio", { name: "ಮುಖ್ಯ ವರ್ಗ: Tailoring" })).toBeChecked();
  });
});
