import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Category, Lookup } from "@/lib/api";
import type { Session } from "@/lib/auth";
import type { ClaimsOutcome, CreatedBusiness, NewBusiness } from "@/lib/claims-api";
import { fieldErrors } from "@/test/field-errors";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BasicsStep, EMPTY_BASICS, type BasicsForm } from "./BasicsStep";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f, step 2 (design §27.2, §28.3 U34, U46, U47; PROV-07; API-40.3, API-20.6;
// AC-f2): the new business's names, categories and description, and what its create answers.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/onboarding" }));
type Create = (
  business: NewBusiness,
  acknowledge: boolean,
  key: string,
) => Promise<ClaimsOutcome<CreatedBusiness>>;
const api = vi.hoisted(() => ({ createBusiness: vi.fn<Create>() }));
vi.mock("@/lib/claims-api", () => api);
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

function aCategory(id: string, name: string): Category {
  return { id, slug: id, name, kind: "SERVICE", cluster: null, hasChildren: false } as Category;
}

const categories = [
  "Tailoring",
  "Alterations",
  "Embroidery",
  "Boutique",
  "Laundry",
  "Dyeing",
  "Ironing",
].map((name, index) => aCategory(`c-${index + 1}`, name));

const handlers = { onBack: vi.fn(), onCreated: vi.fn(), onClaim: vi.fn() };
let latest: BasicsForm = EMPTY_BASICS;

function Harness({ initial }: { initial: BasicsForm }) {
  const [form, setForm] = useState(initial);
  latest = form;
  return (
    <BasicsStep
      form={form}
      onChange={setForm}
      onBack={handlers.onBack}
      onCreated={handlers.onCreated}
      onClaim={handlers.onClaim}
    />
  );
}

async function renderStep(initial: Partial<BasicsForm> = {}) {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <Harness initial={{ ...EMPTY_BASICS, name: "Meera Tailors", ...initial }} />
      </ProviderLocaleProvider>,
    ),
  );
}

async function change(label: string, value: string) {
  await act(async () => fireEvent.change(screen.getByLabelText(label), { target: { value } }));
}

async function click(element: HTMLElement) {
  await act(async () => fireEvent.click(element));
}

const button = (name: string | RegExp) => screen.getByRole("button", { name });
const primaryRadio = (name: string) =>
  screen.getByRole("radio", { name: `Main category: ${name}` });
const alsoBox = (name: string) => screen.getByRole("checkbox", { name: `Also ${name}` });
const keyOfCall = (index: number) => api.createBusiness.mock.calls[index][2];

beforeEach(() => {
  auth.session = signedIn();
  api.createBusiness
    .mockReset()
    .mockResolvedValue({ status: "found", value: { id: "b-5", displayName: "Meera Tailors" } });
  taxonomy.getCategories.mockReset().mockResolvedValue({ status: "found", value: categories });
  for (const handler of Object.values(handlers)) handler.mockReset();
});

afterEach(() => {
  vi.restoreAllMocks();
});

const categorySearch = () => screen.getByRole("searchbox");

describe("BasicsStep", () => {
  it("U47: asks for the name and the main category before sending anything", async () => {
    await renderStep({ name: " M " });
    await click(button("Continue"));
    expect(api.createBusiness).not.toHaveBeenCalled();
    expect(screen.getByLabelText("Business name")).toHaveAccessibleDescription(
      "Use at least 2 characters.",
    );
    expect(screen.getByLabelText("Business name")).toHaveAttribute("aria-invalid", "true");
    expect(screen.getByRole("group", { name: "Categories" })).toHaveAccessibleDescription(
      "Can't find yours? Choose the closest.",
    );
    // At the search, which takes the focus: not every screen reader reads a group's description.
    expect(categorySearch()).toHaveAccessibleDescription("Choose the main category.");

    fireEvent.change(screen.getByLabelText("Business name"), { target: { value: "Meera" } });
    expect(fieldErrors()).toEqual(["Choose the main category."]);
    await click(primaryRadio("Tailoring"));
    expect(fieldErrors()).toEqual([]);
  });

  it("AC-f2: sends the trimmed basics, empty optional ones as null, and goes on", async () => {
    await renderStep({ name: "  Meera Tailors " });
    expect(screen.getByLabelText("Name in Kannada (optional)")).toHaveAttribute("lang", "kn");
    expect(screen.getByLabelText("Business name")).toHaveAttribute("maxLength", "120");
    expect(screen.getByLabelText("Description (optional)")).toHaveAttribute("maxLength", "2000");
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(api.createBusiness).toHaveBeenCalledWith(
      {
        displayName: "Meera Tailors",
        displayNameKn: null,
        primaryCategoryId: "c-1",
        categoryIds: [],
        description: null,
      },
      false,
      expect.any(String),
      PERSON,
    );
    expect(handlers.onCreated).toHaveBeenCalledWith({ businessId: "b-5", name: "Meera Tailors" });
  });

  it("sends the Kannada name, the other categories and the description when given", async () => {
    await renderStep();
    await change("Name in Kannada (optional)", " ಮೀರಾ ");
    await change("Description (optional)", " Blouses ");
    await click(primaryRadio("Tailoring"));
    await click(alsoBox("Embroidery"));
    await click(button("Continue"));
    expect(api.createBusiness.mock.calls[0][0]).toEqual({
      displayName: "Meera Tailors",
      displayNameKn: "ಮೀರಾ",
      primaryCategoryId: "c-1",
      categoryIds: ["c-3"],
      description: "Blouses",
    });
  });

  it("sends the acknowledgement the person gave in step 1", async () => {
    await renderStep({ acknowledged: true });
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(api.createBusiness).toHaveBeenCalledWith(
      expect.anything(),
      true,
      expect.any(String),
      PERSON,
    );
  });

  it("U34, §27.3: a 409 lists candidates with focus; None of these resends, own key", async () => {
    api.createBusiness.mockResolvedValueOnce({
      status: "duplicates",
      candidates: [{ businessId: "b-9", name: "Meera Tailors Jayanagar", claimable: true }],
    });
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    const found = screen.getByText("We found businesses with this name. Is yours one of them?");
    expect(found.parentElement).toHaveFocus();
    await click(button("Claim Meera Tailors Jayanagar"));
    expect(handlers.onClaim).toHaveBeenCalledWith({
      businessId: "b-9",
      name: "Meera Tailors Jayanagar",
    });
    await click(button("None of these – create new"));
    expect(api.createBusiness).toHaveBeenLastCalledWith(
      expect.anything(),
      true,
      expect.any(String),
      PERSON,
    );
    expect(latest.acknowledged).toBe(true);
    expect(keyOfCall(1)).not.toBe(keyOfCall(0));
  });

  it("§27.3: a retry of the same basics sends the same key; changed basics a new one", async () => {
    api.createBusiness.mockResolvedValue({ status: "unavailable" });
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    await click(button("Continue"));
    expect(keyOfCall(1)).toBe(keyOfCall(0));
    await change("Description (optional)", "Blouses");
    await click(button("Continue"));
    expect(keyOfCall(2)).not.toBe(keyOfCall(0));
  });

  it("U6: says each field the API refused next to it", async () => {
    api.createBusiness.mockResolvedValue({
      status: "invalid",
      fields: [
        { field: "displayName", code: "too_long" },
        { field: "displayNameKn", code: "too_short" },
        { field: "description", code: "contact_details_not_allowed" },
        { field: "categoryIds", code: "unknown_category" },
      ],
    } as ClaimsOutcome<CreatedBusiness>);
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(screen.getByLabelText("Business name")).toHaveAccessibleDescription(
      "Use at most 120 characters.",
    );
    expect(screen.getByLabelText("Name in Kannada (optional)")).toHaveAccessibleDescription(
      "Use at least 2 characters.",
    );
    expect(screen.getByLabelText("Description (optional)")).toHaveAttribute("aria-invalid", "true");
    expect(categorySearch()).toHaveAccessibleDescription("Check this field.");
    expect(screen.queryByRole("alert")).toBeNull();

    // BUG-050: what only the API can tell goes with the field's next edit.
    const description = screen.getByLabelText("Description (optional)");
    fireEvent.change(description, { target: { value: "Blouses" } });
    expect(description).toHaveAttribute("aria-invalid", "false");
    expect(fieldErrors()).toHaveLength(3);
  });

  it("ST-064: says why a category was refused as closed since it was chosen", async () => {
    api.createBusiness.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "categoryIds", code: "category_closed" }],
    } as ClaimsOutcome<CreatedBusiness>);
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(categorySearch()).toHaveAccessibleDescription(
      expect.stringContaining("We can't list this kind of business yet."),
    );
    expect(screen.queryByText("Check this field.")).toBeNull();
  });

  it("says the main category's refusal on the picker too", async () => {
    api.createBusiness.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "primaryCategoryId", code: "unknown_category" }],
    } as ClaimsOutcome<CreatedBusiness>);
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(screen.getByText("Check this field.")).toBeVisible();
  });

  it.each<[ClaimsOutcome<CreatedBusiness>, string]>([
    [
      { status: "rate-limited", retryAfterSeconds: 30 },
      "Too many searches. Try again in 30 seconds.",
    ],
    [{ status: "invalid", fields: [] }, "Something went wrong. Try again."],
    [{ status: "offline" }, "You're offline – changes can't be saved now."],
  ])("says %o in words, keeping the typing", async (outcome, line) => {
    api.createBusiness.mockResolvedValue(outcome);
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(screen.getByRole("alert")).toHaveTextContent(line);
    expect(screen.getByLabelText("Business name")).toHaveValue("Meera Tailors");
    expect(handlers.onCreated).not.toHaveBeenCalled();
  });

  it("is busy while it sends; Back goes back", async () => {
    let answer: (outcome: ClaimsOutcome<CreatedBusiness>) => void = () => {};
    api.createBusiness.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(button("Continue")).toBeDisabled();
    expect(button("Continue")).toHaveAttribute("aria-busy", "true");
    await act(async () => answer({ status: "unavailable" }));
    expect(button("Continue")).toBeEnabled();
    await click(button("Back"));
    expect(handlers.onBack).toHaveBeenCalled();
  });

  it("§12: offline, it says so and Continue waits", async () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    await renderStep();
    expect(screen.getByText("You're offline – changes can't be saved now.")).toBeVisible();
    expect(button("Continue")).toBeDisabled();
  });
});

/** The count of the others chosen: the picker's first status; the second is for closed ones. */
const chosenCount = () => screen.getAllByRole("status")[0];

describe("CategoryPicker", () => {
  it("API-20.6: lists the root categories first, then what a search finds", async () => {
    await renderStep();
    expect(taxonomy.getCategories).toHaveBeenCalledWith("en", {});
    expect(screen.getAllByRole("radio")).toHaveLength(categories.length);
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: [categories[0]] });
    await change("Find a category", "  tail ");
    await click(button("Find"));
    expect(taxonomy.getCategories).toHaveBeenLastCalledWith("en", { q: "tail" });
    expect(screen.getAllByRole("radio")).toHaveLength(1);
    expect(screen.getByLabelText("Find a category")).toHaveAttribute("maxLength", "60");
  });

  it("Enter in the search box searches instead of sending the step; other keys don't", async () => {
    await renderStep();
    await change("Find a category", "tail");
    await act(async () =>
      fireEvent.keyDown(screen.getByLabelText("Find a category"), { key: "a" }),
    );
    expect(taxonomy.getCategories).toHaveBeenCalledTimes(1);
    await act(async () =>
      fireEvent.keyDown(screen.getByLabelText("Find a category"), { key: "Enter" }),
    );
    expect(taxonomy.getCategories).toHaveBeenLastCalledWith("en", { q: "tail" });
    expect(api.createBusiness).not.toHaveBeenCalled();
  });

  it("U46: keeps what is chosen listed, first, whatever is searched next", async () => {
    await renderStep();
    await click(primaryRadio("Embroidery"));
    await click(alsoBox("Laundry"));
    taxonomy.getCategories.mockResolvedValue({
      status: "found",
      value: [categories[2], categories[0]],
    });
    await change("Find a category", "t");
    await click(button("Find"));
    const names = screen.getAllByRole("radio").map((radio) => radio.getAttribute("aria-label"));
    expect(names).toEqual([
      "Main category: Embroidery",
      "Main category: Laundry",
      "Main category: Tailoring",
    ]);
    expect(primaryRadio("Embroidery")).toBeChecked();
    expect(alsoBox("Laundry")).toBeChecked();
  });

  it("PROV-07: the main one can't also be another; choosing another as main moves it", async () => {
    await renderStep();
    await click(primaryRadio("Tailoring"));
    expect(alsoBox("Tailoring")).toBeDisabled();
    await click(alsoBox("Boutique"));
    expect(chosenCount()).toHaveTextContent("More categories (optional): 1 of 5 chosen");
    await click(primaryRadio("Boutique"));
    expect(latest.primary).toEqual({ id: "c-4", name: "Boutique" });
    expect(latest.more).toEqual([]);
    expect(alsoBox("Tailoring")).toBeEnabled();
    expect(chosenCount()).toHaveTextContent("0 of 5 chosen");
  });

  it("PROV-07: takes at most 5 more, and one can be taken off again", async () => {
    await renderStep();
    await click(primaryRadio("Tailoring"));
    for (const category of categories.slice(1, 6)) await click(alsoBox(category.name));
    expect(chosenCount()).toHaveTextContent("5 of 5 chosen");
    expect(alsoBox("Ironing")).toBeDisabled();
    expect(alsoBox("Dyeing")).toBeEnabled();
    await click(alsoBox("Dyeing"));
    expect(latest.more.map((item) => item.id)).toEqual(["c-2", "c-3", "c-4", "c-5"]);
    expect(alsoBox("Ironing")).toBeEnabled();
  });

  it("says when no category matches", async () => {
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: [] });
    await renderStep();
    expect(screen.getByText("No category matches. Try another word.")).toBeVisible();
  });

  it("shows a skeleton while reading, and retries the same search when it fails", async () => {
    let answer: (lookup: Lookup<Category[]>) => void = () => {};
    taxonomy.getCategories.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderStep();
    expect(document.querySelector('[aria-busy="true"].provider-skeleton')).not.toBeNull();
    await act(async () => answer({ status: "unavailable" }));
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("We couldn't load categories. Try again.");
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: categories });
    await click(within(alert).getByRole("button", { name: "Try again" }));
    expect(taxonomy.getCategories).toHaveBeenCalledTimes(2);
    expect(taxonomy.getCategories).toHaveBeenLastCalledWith("en", {});
    expect(screen.getAllByRole("radio")).toHaveLength(categories.length);
  });

  it("drops an answer to an earlier search", async () => {
    let early: (lookup: Lookup<Category[]>) => void = () => {};
    taxonomy.getCategories.mockReturnValueOnce(new Promise((resolve) => (early = resolve)));
    await renderStep();
    taxonomy.getCategories.mockResolvedValue({ status: "found", value: [categories[1]] });
    await change("Find a category", "alter");
    await click(button("Find"));
    await act(async () => early({ status: "found", value: categories }));
    expect(screen.getAllByRole("radio")).toHaveLength(1);
  });

  it("U51: a refused Continue focuses the name, else the category search", async () => {
    await renderStep({ name: "M" });
    await click(button("Continue"));
    expect(screen.getByLabelText("Business name")).toHaveFocus();
    await change("Business name", "Meera Tailors");
    await click(button("Continue"));
    expect(screen.getByLabelText("Find a category")).toHaveFocus();
    expect(api.createBusiness).not.toHaveBeenCalled();
  });

  it("creates once, even when the form is sent twice before the next render", async () => {
    api.createBusiness.mockReturnValue(new Promise(() => {}));
    await renderStep();
    await click(primaryRadio("Tailoring"));
    const form = button("Continue").closest("form") as HTMLFormElement;
    await act(async () => {
      fireEvent.submit(form);
      fireEvent.submit(form);
    });
    expect(api.createBusiness).toHaveBeenCalledOnce();
  });

  it("says a field error the form has no place for, instead of nothing", async () => {
    api.createBusiness.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "acknowledgeDuplicates", code: "invalid" }],
    });
    await renderStep();
    await click(primaryRadio("Tailoring"));
    await click(button("Continue"));
    expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong. Try again.");
  });
});
