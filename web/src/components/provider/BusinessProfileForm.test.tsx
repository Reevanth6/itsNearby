import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { t } from "@/lib/i18n";
import type {
  BusinessChanges,
  ProviderBusiness,
  ProviderOutcome,
  ProviderRefusal,
} from "@/lib/provider-api";
import { fieldErrors } from "@/test/field-errors";
import { BusinessProfileForm } from "./BusinessProfileForm";
import { aBusiness } from "./fixtures";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-053 slice b (SCR-WP-04; design §12, §17.3, §20 U5/U6, §21.4; AC-b5–AC-b7, AC-b9).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1/profile" }));

type Update = (
  business: Pick<ProviderBusiness, "id" | "version">,
  changes: BusinessChanges,
) => Promise<ProviderOutcome<ProviderBusiness>>;
const api = vi.hoisted(() => ({
  updateBusiness: vi.fn<Update>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => api);

const shell = vi.hoisted(() => ({ reload: vi.fn() }));

function signedIn(preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

/** The shell's part: the business, replaced by a save. */
function Shell({ first }: { first: ProviderBusiness }) {
  const [business, setBusiness] = useState(first);
  const [isLeft, setIsLeft] = useState(false);
  return (
    <BusinessContext.Provider
      value={{ business, replace: setBusiness, reload: shell.reload, refresh: vi.fn() }}
    >
      {!isLeft && <BusinessProfileForm categoryNames={["Tailors", "Boutiques"]} />}
      <button type="button" onClick={() => setIsLeft(true)}>
        leave
      </button>
      <p data-testid="version">{business.version}</p>
    </BusinessContext.Provider>
  );
}

async function renderForm(business = aBusiness()) {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <Shell first={business} />
      </ProviderLocaleProvider>,
    ),
  );
}

function field(name: string | RegExp): HTMLInputElement {
  return screen.getByLabelText(name);
}

function type(name: string | RegExp, value: string) {
  fireEvent.change(field(name), { target: { value } });
}

async function save() {
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Save" })));
}

function refuse(refusal: ProviderRefusal) {
  api.updateBusiness.mockResolvedValue(refusal);
}

let isOnline: boolean;

beforeEach(() => {
  auth.session = signedIn();
  shell.reload.mockReset();
  isOnline = true;
  vi.spyOn(navigator, "onLine", "get").mockImplementation(() => isOnline);
  api.updateBusiness.mockReset().mockImplementation(async (business, changes) => ({
    status: "found",
    value: aBusiness({ ...changes, version: business.version + 1 }),
  }));
});

describe("read-only details", () => {
  it("AC-b9: a branch manager sees the details and categories, and can't change them", async () => {
    await renderForm(
      aBusiness({
        roles: ["BRANCH_MANAGER"],
        permissions: ["branch.edit"],
        displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್",
        website: "https://meera.in",
      }),
    );
    expect(screen.getByText("Only the owner can change these details.")).toBeInTheDocument();
    expect(screen.getByText("Meera Tailors")).toBeInTheDocument();
    expect(screen.getByText("ಮೀರಾ ಟೈಲರ್ಸ್")).toHaveAttribute("lang", "kn");
    expect(screen.getByText("Blouses and alterations")).toBeInTheDocument();
    expect(screen.getByText("https://meera.in")).toBeInTheDocument();
    expect(screen.queryByRole("textbox")).toBeNull();
    expect(screen.queryByRole("button", { name: "Save" })).toBeNull();
    const categories = screen.getByRole("region", { name: "Categories" });
    expect(categories).toHaveTextContent("Tailors, Boutiques");
    expect(categories).toHaveTextContent("To change your categories, contact support.");
    expect(within(categories).getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
  });

  it("shows a suspended owner the details, without the owner-only line or empty rows", async () => {
    await renderForm(aBusiness({ operationalStatus: "SUSPENDED", description: null }));
    expect(screen.queryByText("Only the owner can change these details.")).toBeNull();
    expect(screen.queryByText("Description")).toBeNull();
    expect(screen.queryByText("Name in Kannada")).toBeNull();
    expect(screen.queryByRole("textbox")).toBeNull();
  });
});

describe("saving", () => {
  it("saves only what changed, then says so, and the next save names the new version", async () => {
    await renderForm();
    expect(screen.getByText(/new name is checked by our team/)).toBeInTheDocument();
    expect(screen.queryByText(/Not published/)).toBeNull();
    expect(screen.getByRole("button", { name: "Save" })).toBeDisabled();

    type("Description", "Blouses, alterations and repairs");
    await save();
    expect(api.updateBusiness).toHaveBeenCalledWith(expect.objectContaining({ version: 4 }), {
      description: "Blouses, alterations and repairs",
    });
    expect(screen.getByText("Saved")).toHaveAttribute("role", "status");
    expect(screen.getByTestId("version")).toHaveTextContent("5");
    expect(screen.getByRole("button", { name: "Save" })).toBeDisabled();

    type("Website (starts with https://)", "https://meera.in");
    expect(screen.queryByText("Saved")).toBeNull();
    await save();
    expect(api.updateBusiness).toHaveBeenLastCalledWith(expect.objectContaining({ version: 5 }), {
      website: "https://meera.in",
    });
  });

  it("AC-b5: an unverified business says customers see changes after verification", async () => {
    await renderForm(aBusiness({ verificationStatus: "UNVERIFIED" }));
    expect(
      screen.getByText(/customers will see this after your business is verified/),
    ).toBeVisible();
    expect(screen.queryByText(/new name is checked by our team/)).toBeNull();
  });

  it("locks the fields while saving, and drops the answer once the form has gone", async () => {
    let answer: (outcome: ProviderOutcome<ProviderBusiness>) => void = () => {};
    api.updateBusiness.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderForm();
    type("Description", "New");
    await save();
    expect(field("Description")).toBeDisabled();
    expect(screen.getByRole("button", { name: "Save" })).toHaveAttribute("aria-busy", "true");
    // Another page of the same shell: the answer doesn't reach the shell from a form that's gone.
    fireEvent.click(screen.getByRole("button", { name: "leave" }));
    await act(async () => answer({ status: "found", value: aBusiness({ version: 9 }) }));
    expect(screen.getByTestId("version")).toHaveTextContent("4");
  });

  it("marks the Kannada name's language, and announces the counter near its limit", async () => {
    await renderForm();
    expect(field("Name in Kannada")).toHaveAttribute("lang", "kn");
    expect(field("Business name")).not.toHaveAttribute("lang");
    expect(field("Website (starts with https://)")).toHaveAttribute("type", "url");
    const counter = screen.getByText("23 of 2000 characters");
    expect(field("Description")).toHaveAttribute("aria-describedby", counter.id);
    expect(counter).not.toHaveAttribute("aria-live");
    // U16: the polite region is there from the start, empty until the last 10 % of the limit.
    const announced = document.querySelector('[aria-live="polite"]');
    expect(announced).toHaveTextContent("");

    type("Description", "x".repeat(1799));
    expect(announced).toHaveTextContent("");
    type("Description", "x".repeat(1800));
    expect(announced).toHaveTextContent("1800 of 2000 characters");
  });
});

describe("refusals", () => {
  it("AC-b7: names each refused field; the summary takes focus and links to each", async () => {
    refuse({
      status: "invalid",
      fields: [
        { field: "website", code: "https_required" },
        { field: "categoryIds", code: "invalid" },
      ],
    });
    await renderForm();
    type("Website (starts with https://)", "http://meera.in");
    await save();
    // A named group, read once by its focus: an alert is read again each time it gets shorter.
    const summary = screen.getByRole("group", {
      name: "Your changes weren't saved. Fix 2 fields:",
    });
    expect(summary).toHaveFocus();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(within(summary).getByRole("link")).toHaveAttribute("href", "#profile-website");
    expect(within(summary).getByRole("link")).toHaveTextContent(
      "Website (starts with https://): Enter a web address that starts with https://",
    );
    expect(within(summary).getAllByRole("listitem")[1]).toHaveTextContent("Check this field.");
    const website = field("Website (starts with https://)");
    expect(website).toHaveAttribute("aria-invalid", "true");
    expect(website).toHaveAttribute("aria-describedby", "profile-website-error");
    expect(website).toHaveValue("http://meera.in");
    expect(field("Description")).toHaveAttribute("aria-invalid", "false");
    expect(field("Description")).toHaveAttribute("aria-describedby", "profile-description-counter");

    // BUG-050: the message stays while the address is wrong, and goes when it is right.
    type("Website (starts with https://)", "http://meera.example");
    expect(fieldErrors()).toEqual(["Enter a web address that starts with https://"]);
    type("Website (starts with https://)", "https://meera.in");
    expect(fieldErrors()).toEqual([]);
    expect(website).toHaveAttribute("aria-invalid", "false");
    expect(within(summary).getAllByRole("listitem")).toHaveLength(1);
  });

  it("says a refusal that names no field as a general one", async () => {
    refuse({ status: "invalid", fields: [] });
    await renderForm();
    type("Description", "New");
    await save();
    expect(screen.getByRole("alert")).toHaveTextContent(t("en", "err.GENERIC"));
  });

  it.each([{ status: "conflict" }, { status: "not-allowed" }] as const)(
    "AC-b6: a %j save keeps what was typed and offers the latest",
    async (refusal) => {
      refuse(refusal);
      await renderForm();
      type("Description", "Mine");
      await save();
      expect(screen.getByRole("alert")).toHaveTextContent(
        "This was changed by someone else – reload to see the latest.",
      );
      expect(field("Description")).toHaveValue("Mine");
      fireEvent.click(screen.getByRole("button", { name: /Reload the latest/ }));
      expect(shell.reload).toHaveBeenCalledOnce();
    },
  );

  it("asks to sign in again after a sign-out", async () => {
    refuse({ status: "signed-out" });
    await renderForm();
    type("Description", "Mine");
    await save();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "You were signed out. Copy anything you typed first – it isn't kept when you sign in again.",
    );
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent("/provider/b/business-1/profile")}`,
    );
    expect(field("Description")).toHaveValue("Mine");
  });

  it.each([
    [{ status: "rate-limited", retryAfterSeconds: 30 }, "Try again in 30 seconds."],
    [{ status: "rate-limited", retryAfterSeconds: null }, "Too many changes. Try again later."],
    [{ status: "rate-limited", retryAfterSeconds: 10_800 }, "Try again in 3 hours."],
    [{ status: "not-found" }, "We can't find this page, or you don't have access to it."],
    [{ status: "unavailable" }, t("en", "err.NETWORK")],
  ] as const)("explains %j", async (refusal, says) => {
    refuse(refusal);
    await renderForm();
    type("Description", "New");
    await save();
    expect(screen.getByRole("alert")).toHaveTextContent(says);
  });
});

describe("offline", () => {
  it("says so and disables saving until the browser is back online", async () => {
    isOnline = false;
    await renderForm(
      aBusiness({ pendingName: { displayName: "Meera", displayNameKn: null, requestedAt: "t" } }),
    );
    type("Description", "New");
    expect(screen.getByText(/You're offline/)).toHaveAttribute("role", "status");
    expect(screen.getByRole("button", { name: "Save" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Keep the current name" })).toBeDisabled();

    isOnline = true;
    act(() => {
      window.dispatchEvent(new Event("online"));
    });
    expect(screen.queryByText(/You're offline/)).toBeNull();
    expect(screen.getByRole("button", { name: "Save" })).toBeEnabled();
  });
});

describe("a waiting website (ST-121, DEC-107)", () => {
  const website = "https://meera.example.in";
  const takeBack = () =>
    act(async () => fireEvent.click(screen.getByRole("button", { name: "Take the link back" })));

  it("says that customers don't see it yet, and takes a first link back to none", async () => {
    await renderForm(aBusiness({ website, websiteReview: { approved: null } }));
    expect(
      screen.getByText(
        `Waiting for our team to check your website: ${website}. ` +
          "Customers don't see it until then.",
      ),
    ).toBeVisible();
    expect(field("Website (starts with https://)")).toHaveValue(website);

    type("Description", "Typed meanwhile");
    await takeBack();
    expect(api.updateBusiness).toHaveBeenCalledWith(expect.anything(), { website: "" });
    expect(field("Description")).toHaveValue("Typed meanwhile");
  });

  it("says which link customers see meanwhile, and takes a new one back to it", async () => {
    const approved = "https://old.example.in";
    await renderForm(aBusiness({ website, websiteReview: { approved } }));
    expect(screen.getByText(/^Waiting for our team/)).toHaveTextContent(
      `check your website: ${website}. Customers see ${approved} until then.`,
    );

    await takeBack();
    expect(api.updateBusiness).toHaveBeenCalledWith(expect.anything(), { website: approved });
  });

  it("says nothing of a link that doesn't wait", async () => {
    await renderForm(aBusiness({ website }));
    expect(screen.queryByRole("button", { name: "Take the link back" })).toBeNull();
    expect(screen.queryByText(/check your website/)).toBeNull();
  });
});

describe("a waiting rename", () => {
  it("DEC-055: shows the name asked for and takes it back, keeping other edits", async () => {
    await renderForm(
      aBusiness({
        pendingName: { displayName: "Meera Boutique", displayNameKn: null, requestedAt: "t" },
      }),
    );
    expect(
      screen.getByText(
        "Waiting for our team to check the new name: Meera Boutique. " +
          "Customers see Meera Tailors until then.",
      ),
    ).toBeInTheDocument();
    expect(field("Business name")).toHaveValue("Meera Boutique");

    type("Description", "Typed meanwhile");
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Keep the current name" })),
    );
    expect(api.updateBusiness).toHaveBeenCalledWith(expect.anything(), {
      displayName: "Meera Tailors",
      displayNameKn: "",
    });
    expect(field("Business name")).toHaveValue("Meera Tailors");
    expect(field("Description")).toHaveValue("Typed meanwhile");
    expect(screen.queryByRole("button", { name: "Keep the current name" })).toBeNull();
  });
});
