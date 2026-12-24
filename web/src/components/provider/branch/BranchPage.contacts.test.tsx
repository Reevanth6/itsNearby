import { act, fireEvent, render, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BranchDetailsPage from "@/app/(console)/provider/b/[businessId]/branches/[branchId]/page";
import type { CallGuard } from "@/lib/auth";
import type { ContactInput, ContactsAnswer } from "@/lib/branch-settings-api";
import type {
  BranchChanges,
  BranchContact,
  BranchOutcome,
  ProviderBranch,
} from "@/lib/branches-api";
import type { BranchSummary, ProviderOutcome } from "@/lib/provider-api";
import { aBranch, aBusiness } from "../fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { BusinessContext } from "../useProviderBusiness";
import { aProviderBranch } from "./branch-fixtures";
import { click, found, PERSON, section, signedIn, type } from "./branch-test-kit";

// ST-053 slice c2, the contacts (AC-c7; design §33.3; API-40.9; ST-041 S-5, security S-59): one
// to three phones with one called first, WhatsApp as one of them, and an email customers see
// only when the owner ticks it, unticked again when its address changes.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ branchId: "branch-1" }),
  usePathname: () => "/provider/b/business-1/branches/branch-1",
  useRouter: () => ({ push: vi.fn() }),
}));
const list = vi.hoisted(() => ({
  readBusinessBranches:
    vi.fn<(id: string, locale: string) => Promise<ProviderOutcome<BranchSummary[]>>>(),
  saveLanguage: vi.fn(() => Promise.resolve(true)),
}));
vi.mock("@/lib/provider-api", () => list);
const api = vi.hoisted(() => ({
  readBranch: vi.fn<(id: string, guard: CallGuard) => Promise<BranchOutcome<ProviderBranch>>>(),
  updateBranch:
    vi.fn<
      (
        branch: { id: string; version: number },
        changes: BranchChanges,
        guard: CallGuard,
      ) => Promise<BranchOutcome<ProviderBranch>>
    >(),
}));
vi.mock("@/lib/branches-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branches-api")>()),
  ...api,
}));
const settings = vi.hoisted(() => ({
  setContacts:
    vi.fn<
      (
        branch: { id: string; version: number },
        contacts: ContactInput[],
        guard: CallGuard,
      ) => Promise<BranchOutcome<ContactsAnswer>>
    >(),
}));
vi.mock("@/lib/branch-settings-api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/branch-settings-api")>()),
  ...settings,
}));
vi.mock("@/lib/branch-preview-api", () => ({ readPreview: () => new Promise(() => {}) }));
const page = () => (
  <ProviderLocaleProvider>
    <BusinessContext.Provider
      value={{ business: aBusiness(), replace: vi.fn(), reload: vi.fn(), refresh: vi.fn() }}
    >
      <BranchDetailsPage />
    </BusinessContext.Provider>
  </ProviderLocaleProvider>
);

async function renderPage(branch: ProviderBranch) {
  api.readBranch.mockResolvedValue(found(branch));
  return act(async () => render(page()));
}

const phone = (value: string, isPrimary = true): BranchContact => ({
  kind: "PHONE",
  value,
  isPrimary,
  isPublic: true,
});
const contacts = () => section("Contacts");
const field = (label: string) => within(contacts()).getByLabelText(label);
const emailPublic = () => field("Show this email to customers");

beforeEach(() => {
  auth.session = signedIn();
  list.readBusinessBranches.mockReset().mockResolvedValue({ status: "found", value: [aBranch()] });
  api.readBranch.mockReset();
  api.updateBranch
    .mockReset()
    .mockImplementation(async (branch) => found(aProviderBranch({ version: branch.version + 1 })));
  settings.setContacts.mockReset().mockImplementation(async (branch, sent) => ({
    status: "found",
    value: {
      contacts: sent.map((contact) => ({ isPublic: true, ...contact })),
      version: branch.version + 1,
    },
  }));
});

describe("the contacts", () => {
  it("AC-c7: shows the saved phone as its ten digits, with nothing to save yet", async () => {
    await renderPage(aProviderBranch());
    expect(field("Phone number 1")).toHaveValue("9876543210");
    expect(field("Phone number 1")).toHaveAccessibleDescription(
      "A 10-digit mobile number, or a Bengaluru landline starting with 80.",
    );
    expect(field("WhatsApp number")).toHaveValue("");
    expect(emailPublic()).not.toBeChecked();
    expect(emailPublic()).toBeDisabled();
    expect(within(contacts()).getByRole("button", { name: "Save" })).toBeDisabled();
    expect(within(contacts()).queryByRole("button", { name: /Remove/ })).toBeNull();
  });

  it("AC-c7: saves phones, the first one called, WhatsApp and a public email", async () => {
    await renderPage(aProviderBranch({ version: 4 }));
    await click("Add another phone", contacts());
    // Its radio is named "Phone number 2" too while it is empty, so the box is found by its role.
    const second = within(contacts()).getByRole("textbox", { name: "Phone number 2" });
    fireEvent.change(second, { target: { value: "080 1234 5678" } });
    await click("Add another phone", contacts());
    expect(within(contacts()).queryByRole("button", { name: "Add another phone" })).toBeNull();
    await click("Remove phone number 3", contacts());
    const first = within(contacts()).getByRole("group", {
      name: "Which number should customers call first?",
    });
    await act(async () => within(first).getByRole("radio", { name: "080 1234 5678" }).click());
    type("WhatsApp number", "0");
    type("Email (optional)", " meera@example.in ");
    await act(async () => emailPublic().click());
    await click("Save", contacts());
    expect(settings.setContacts).toHaveBeenCalledWith(
      { id: "branch-1", version: 4 },
      [
        { kind: "PHONE", value: "+919876543210", isPrimary: false },
        { kind: "PHONE", value: "+918012345678", isPrimary: true },
        { kind: "WHATSAPP", value: "+919876543210", isPrimary: true },
        { kind: "EMAIL", value: "meera@example.in", isPrimary: true, isPublic: true },
      ],
      PERSON,
    );
    expect(within(contacts()).getByRole("status")).toHaveTextContent("Saved");
    // m1: the next save sends the version the contacts' answer named.
    type("Branch name", "Jayanagar East");
    await click("Save", section("Name"));
    expect(api.updateBranch.mock.calls[0]![0]).toEqual({ id: "branch-1", version: 5 });
  });

  it("names an empty phone by its place in the choices", async () => {
    await renderPage(aProviderBranch());
    await click("Add another phone", contacts());
    const first = within(contacts()).getByRole("group");
    expect(
      within(first)
        .getAllByRole("radio")
        .map((radio) => radio.parentElement?.textContent),
    ).toEqual(["9876543210", "Phone number 2"]);
    expect(
      within(field("WhatsApp number"))
        .getAllByRole("option")
        .map((o) => o.textContent),
    ).toEqual(["No WhatsApp", "9876543210", "Phone number 2"]);
  });

  it("S-59: shows the read email's choice, and unticks it when the address changes", async () => {
    const email: BranchContact = {
      kind: "EMAIL",
      value: "meera@example.in",
      isPrimary: true,
      isPublic: true,
    };
    await renderPage(aProviderBranch({ contacts: [phone("+919876543210"), email] }));
    expect(emailPublic()).toBeChecked();
    type("Email (optional)", "orders@example.in");
    expect(emailPublic()).not.toBeChecked();
    await click("Save", contacts());
    expect(settings.setContacts.mock.calls[0]![1].at(-1)).toEqual({
      kind: "EMAIL",
      value: "orders@example.in",
      isPrimary: true,
      isPublic: false,
    });
  });

  it("reads the saved WhatsApp as one of the phones, and drops it with its phone", async () => {
    const whatsApp: BranchContact = { ...phone("+918012345678"), kind: "WHATSAPP" };
    await renderPage(
      aProviderBranch({
        contacts: [phone("+919876543210"), phone("+918012345678", false), whatsApp],
      }),
    );
    expect(field("WhatsApp number")).toHaveValue("1");
    type("WhatsApp number", "");
    expect(field("WhatsApp number")).toHaveValue("");
    type("WhatsApp number", "1");
    await click("Remove phone number 2", contacts());
    expect(field("WhatsApp number")).toHaveValue("");
    await click("Save", contacts());
    expect(settings.setContacts.mock.calls[0]![1]).toEqual([
      { kind: "PHONE", value: "+919876543210", isPrimary: true },
    ]);
  });

  it("says a saved WhatsApp that is none of the phones, which the next save removes", async () => {
    // Architect review of main's c2 code: API-40.9 refuses it as a choice, so it is said instead.
    const whatsApp: BranchContact = { ...phone("+918012345678"), kind: "WHATSAPP" };
    await renderPage(aProviderBranch({ contacts: [phone("+919876543210"), whatsApp] }));
    expect(field("WhatsApp number")).toHaveValue("");
    expect(field("WhatsApp number")).toHaveAccessibleDescription(
      /^Your saved WhatsApp number 8012345678 isn't one of these phones\./,
    );
    type("Phone number 1", "9876500000");
    await click("Save", contacts());
    expect(settings.setContacts.mock.calls[0]![1]).toEqual([
      { kind: "PHONE", value: "+919876500000", isPrimary: true },
    ]);
  });

  it("says nothing of a WhatsApp number that is one of the phones", async () => {
    const whatsApp: BranchContact = { ...phone("+919876543210"), kind: "WHATSAPP" };
    await renderPage(aProviderBranch({ contacts: [phone("+919876543210"), whatsApp] }));
    expect(contacts()).not.toHaveTextContent("Your saved WhatsApp number");
    expect(field("WhatsApp number")).not.toHaveAttribute("aria-describedby");
  });

  it("refuses a number that isn't one, focusing it, and sends nothing", async () => {
    await renderPage(aProviderBranch());
    type("Phone number 1", "12345");
    type("Email (optional)", "meera@");
    await click("Save", contacts());
    expect(settings.setContacts).not.toHaveBeenCalled();
    expect(field("Phone number 1")).toHaveFocus();
    expect(field("Phone number 1")).toHaveAccessibleDescription(
      /Enter a 10-digit mobile number or a Bengaluru landline\./,
    );
    expect(field("Email (optional)")).toHaveAccessibleDescription(
      "Enter an email address like name@example.com.",
    );
  });

  it("starts a branch with no phone at one empty field", async () => {
    await renderPage(aProviderBranch({ contacts: [] }));
    expect(field("Phone number 1")).toHaveValue("");
  });

  it.each([
    [
      "a change by someone else",
      { status: "conflict" as const },
      "This was changed by someone else",
    ],
    ["a 400 naming no field", { status: "invalid" as const, fields: [] }, "Something went wrong"],
  ])("says the save was refused for %s, keeping what was typed", async (_, refusal, says) => {
    settings.setContacts.mockResolvedValue(refusal);
    await renderPage(aProviderBranch());
    type("Phone number 1", "9876500000");
    await click("Save", contacts());
    expect(within(contacts()).getByRole("alert")).toHaveTextContent(says);
    expect(field("Phone number 1")).toHaveValue("9876500000");
  });
});
