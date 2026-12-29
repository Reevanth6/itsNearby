import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import { t } from "@/lib/i18n";
import type {
  OperationalChange,
  OperationalSaved,
  ProviderBusiness,
  ProviderOutcome,
} from "@/lib/provider-api";
import { fieldErrors } from "@/test/field-errors";
import { aBusiness } from "./fixtures";
import { OperationalStatusForm } from "./OperationalStatusForm";
import { ProviderLocaleProvider } from "./ProviderLocale";
import { BusinessContext } from "./useProviderBusiness";

// ST-053 slice b (SCR-WP-04; design §12, §17.3, §20 U5; API-40.15; AC-b8, AC-b9).

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/b/business-1/profile" }));

type SetStatus = (
  business: Pick<ProviderBusiness, "id" | "version">,
  change: OperationalChange,
) => Promise<ProviderOutcome<OperationalSaved>>;
const api = vi.hoisted(() => ({
  setOperationalStatus: vi.fn<SetStatus>(),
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

function Shell({ first }: { first: ProviderBusiness }) {
  const [business, setBusiness] = useState(first);
  const [isLeft, setIsLeft] = useState(false);
  return (
    <BusinessContext.Provider
      value={{ business, replace: setBusiness, reload: shell.reload, refresh: vi.fn() }}
    >
      {!isLeft && <OperationalStatusForm />}
      <button type="button" onClick={() => setIsLeft(true)}>
        leave
      </button>
      <p data-testid="state">
        {business.operationalStatus} {business.operationalReasonCode} {business.version}
      </p>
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

function pick(name: string) {
  fireEvent.click(screen.getByRole("radio", { name }));
}

function saveButton(): HTMLElement {
  return screen.getByRole("button", { name: "Save business status" });
}

async function save() {
  await act(async () => fireEvent.click(saveButton()));
}

let isOnline: boolean;

beforeEach(() => {
  auth.session = signedIn();
  shell.reload.mockReset();
  isOnline = true;
  vi.spyOn(navigator, "onLine", "get").mockImplementation(() => isOnline);
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
  api.setOperationalStatus.mockReset().mockImplementation(async (business, change) => ({
    status: "found",
    value: {
      operationalStatus: change.status,
      reasonCode: change.reasonCode,
      reopensOn: change.reopensOn,
      version: business.version + 1,
    },
  }));
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

describe("who sees it", () => {
  it("AC-b9: is hidden from a person who can't edit the business", async () => {
    await renderForm(aBusiness({ permissions: ["branch.edit"] }));
    expect(screen.queryByRole("region")).toBeNull();
  });

  it.each([
    ["PERMANENTLY_CLOSED", "Marked permanently closed. Contact support to reopen."],
    ["SUSPENDED", "It can't be changed while it is suspended."],
  ])("is read-only for a %s business", async (operationalStatus, says) => {
    await renderForm(aBusiness({ operationalStatus }));
    expect(screen.getByRole("region", { name: "Is your business open?" })).toHaveTextContent(says);
    expect(screen.queryByRole("radio")).toBeNull();
  });
});

describe("a temporary closure", () => {
  it("needs a reason, takes an optional date, and saves at the version read", async () => {
    await renderForm();
    expect(screen.getByRole("radio", { name: "Open for business" })).toBeChecked();
    expect(screen.getByText("These are separate from closing your account.")).toBeVisible();
    expect(saveButton()).toBeDisabled();

    pick("Temporarily closed");
    const reasons = screen.getByRole("group", { name: "Why? (required)" });
    expect(within(reasons).getAllByRole("radio")).toHaveLength(5);
    expect(saveButton()).toBeDisabled();

    pick("Holiday");
    fireEvent.change(screen.getByLabelText("Reopens on (optional)"), {
      target: { value: "2027-01-02" },
    });
    await save();
    expect(api.setOperationalStatus).toHaveBeenCalledWith(
      expect.objectContaining({ id: "business-1", version: 4 }),
      { status: "TEMPORARILY_CLOSED", reasonCode: "HOLIDAY", reopensOn: "2027-01-02" },
    );
    expect(screen.getByText("Saved")).toHaveAttribute("role", "status");
    expect(screen.getByTestId("state")).toHaveTextContent("TEMPORARILY_CLOSED HOLIDAY 5");
    expect(saveButton()).toBeDisabled();
  });

  it("starts a closed business from its reason and date, and reopens it", async () => {
    await renderForm(
      aBusiness({
        operationalStatus: "TEMPORARILY_CLOSED",
        operationalReasonCode: "RENOVATION",
        reopensOn: "2027-01-02",
      }),
    );
    expect(screen.getByRole("radio", { name: "Renovation or repairs" })).toBeChecked();
    expect(screen.getByLabelText("Reopens on (optional)")).toHaveValue("2027-01-02");
    expect(saveButton()).toBeDisabled();

    fireEvent.change(screen.getByLabelText("Reopens on (optional)"), { target: { value: "" } });
    expect(saveButton()).toBeEnabled();

    pick("Open for business");
    pick("Temporarily closed");
    expect(screen.getByRole("radio", { name: "Renovation or repairs" })).toBeChecked();
    pick("Open for business");
    await save();
    expect(api.setOperationalStatus).toHaveBeenCalledWith(expect.anything(), {
      status: "ACTIVE",
      reasonCode: "REOPENED",
      reopensOn: null,
    });
  });

  it("can't be saved offline", async () => {
    isOnline = false;
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    expect(screen.getByText(/You're offline/)).toHaveAttribute("role", "status");
    expect(saveButton()).toBeDisabled();
  });

  it("keeps the choice after a refusal and offers the latest", async () => {
    api.setOperationalStatus.mockResolvedValue({ status: "not-allowed" });
    await renderForm();
    pick("Temporarily closed");
    pick("Closed for the season");
    await save();
    expect(screen.getByRole("alert")).toHaveTextContent("changed by someone else");
    expect(screen.getByRole("radio", { name: "Closed for the season" })).toBeChecked();
    fireEvent.click(screen.getByRole("button", { name: /Reload the latest/ }));
    expect(shell.reload).toHaveBeenCalledOnce();
  });

  it("U20: says a refused date under the date, and offers dates from today in IST", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2026-12-19T20:00:00Z"));
    api.setOperationalStatus.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "reopensOn", code: "invalid" }],
    });
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    const date = screen.getByLabelText("Reopens on (optional)");
    expect(date).toHaveAttribute("min", "2026-12-20");
    expect(date).toHaveAttribute("aria-invalid", "false");
    fireEvent.change(date, { target: { value: "2026-12-20" } });
    await save();
    expect(api.setOperationalStatus).toHaveBeenCalledOnce();
    expect(date).toHaveAttribute("aria-invalid", "true");
    expect(date).toHaveAccessibleDescription("Choose today or a later date.");
    // Save lost the focus while it was sending; on the date, its message is heard (WCAG 4.1.3).
    expect(date).toHaveFocus();
    expect(screen.queryByRole("alert")).toBeNull();
    fireEvent.change(date, { target: { value: "2026-12-21" } });
    expect(date).toHaveAttribute("aria-invalid", "false");
    vi.useRealTimers();
  });

  it("checks the date itself, in the page's words and not the browser's (BUG-050)", async () => {
    vi.useFakeTimers({ toFake: ["Date"] });
    vi.setSystemTime(new Date("2026-12-19T20:00:00Z"));
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    const date = screen.getByLabelText("Reopens on (optional)");
    expect(date.closest("form")).toHaveAttribute("novalidate");
    fireEvent.change(date, { target: { value: "2026-12-19" } });
    await save();
    expect(fieldErrors()).toEqual(["Choose today or a later date."]);
    expect(date).toHaveFocus();
    fireEvent.change(date, { target: { value: "2026-12-20" } });
    expect(fieldErrors()).toEqual([]);
    expect(api.setOperationalStatus).not.toHaveBeenCalled();
    await save();
    expect(api.setOperationalStatus.mock.calls[0]![1]).toMatchObject({ reopensOn: "2026-12-20" });
    vi.useRealTimers();
  });

  it("doesn't leave a half-typed date out without a word", async () => {
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    const date = screen.getByLabelText("Reopens on (optional)");
    // As a browser has it for "29-12-yyyy": no value, and what is typed can't be read.
    Object.defineProperty(date, "validity", { value: { badInput: true }, configurable: true });
    await save();
    expect(fieldErrors()).toEqual(["Choose today or a later date."]);
    expect(api.setOperationalStatus).not.toHaveBeenCalled();
  });

  it("says a refused field it can't point at as the general line, never as nothing", async () => {
    api.setOperationalStatus.mockResolvedValue({
      status: "invalid",
      fields: [{ field: "reasonCode", code: "invalid" }],
    });
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    await save();
    expect(screen.getByRole("alert")).toHaveTextContent(t("en", "err.GENERIC"));
    expect(screen.getByLabelText("Reopens on (optional)")).toHaveAttribute("aria-invalid", "false");
  });

  it("drops the answer of a save once the form has gone", async () => {
    let answer: (outcome: ProviderOutcome<OperationalSaved>) => void = () => {};
    api.setOperationalStatus.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderForm();
    pick("Temporarily closed");
    pick("Holiday");
    await save();
    expect(saveButton()).toHaveAttribute("aria-busy", "true");
    fireEvent.click(screen.getByRole("button", { name: "leave" }));
    await act(async () =>
      answer({
        status: "found",
        value: {
          operationalStatus: "TEMPORARILY_CLOSED",
          reasonCode: "HOLIDAY",
          reopensOn: null,
          version: 9,
        },
      }),
    );
    expect(screen.getByTestId("state")).toHaveTextContent("ACTIVE 4");
  });
});

describe("a permanent closure", () => {
  it("AC-b8: asks first in a sheet that needs a reason, then saves", async () => {
    await renderForm(aBusiness({ branchCount: 4, publishedBranchCount: 3 }));
    pick("Permanently closed");
    expect(screen.queryByRole("group", { name: "Why? (required)" })).toBeNull();
    await save();
    expect(api.setOperationalStatus).not.toHaveBeenCalled();

    const sheet = screen.getByRole("dialog", {
      name: "Mark Meera Tailors as permanently closed?",
    });
    expect(sheet).toHaveAccessibleDescription(/all 3 branches/);
    expect(sheet).toHaveTextContent(`This doesn't close your ${BRAND_NAME} account.`);
    const confirm = within(sheet).getByRole("button", { name: "Mark as permanently closed" });
    expect(confirm).toBeDisabled();

    fireEvent.click(within(sheet).getByRole("radio", { name: "Moved to a new place" }));
    expect(confirm).toBeEnabled();
    await act(async () => fireEvent.click(confirm));
    expect(api.setOperationalStatus).toHaveBeenCalledWith(expect.anything(), {
      status: "PERMANENTLY_CLOSED",
      reasonCode: "MOVED",
      reopensOn: null,
    });
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByTestId("state")).toHaveTextContent("PERMANENTLY_CLOSED MOVED 5");
    expect(screen.getByText("Marked permanently closed. Contact support to reopen.")).toBeVisible();
    // U10: focus and the result are not lost with the form that went.
    expect(screen.getByRole("heading", { name: "Is your business open?" })).toHaveFocus();
    expect(screen.getByText("Saved")).toHaveAttribute("role", "status");
    expect(screen.getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
  });

  it("names one branch in the singular, and keeps the business open on Keep", async () => {
    await renderForm(aBusiness({ branchCount: 2, publishedBranchCount: 1 }));
    pick("Permanently closed");
    await save();
    expect(screen.getByRole("dialog")).toHaveAccessibleDescription(/on your branch,/);
    fireEvent.click(screen.getByRole("button", { name: "Keep it open" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(api.setOperationalStatus).not.toHaveBeenCalled();
  });

  it("U13: says what customers see when no branch is published", async () => {
    await renderForm(aBusiness({ publishedBranchCount: 0 }));
    pick("Permanently closed");
    await save();
    expect(screen.getByRole("dialog")).toHaveAccessibleDescription(
      "Your business will be marked “Permanently closed”. You can't undo this yourself – " +
        "contact support to reopen.",
    );
    expect(
      within(screen.getByRole("dialog")).getByRole("link", { name: "Contact support" }),
    ).toBeVisible();
  });

  it("closes the sheet after a refusal too, and says why", async () => {
    api.setOperationalStatus.mockResolvedValue({ status: "conflict" });
    await renderForm();
    pick("Permanently closed");
    await save();
    fireEvent.click(screen.getByRole("radio", { name: "I have closed the business" }));
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Mark as permanently closed" })),
    );
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("changed by someone else");
  });

  it("AC-b10: names the business in Kannada on a Kannada page", async () => {
    auth.session = signedIn("kn");
    await renderForm(aBusiness({ displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }));
    fireEvent.click(screen.getAllByRole("radio")[2]);
    const save = screen.getByRole("button", { name: "ವ್ಯಾಪಾರದ ಸ್ಥಿತಿ ಉಳಿಸಿ" });
    await act(async () => fireEvent.click(save));
    expect(
      screen.getByRole("dialog", {
        name: "ಮೀರಾ ಟೈಲರ್ಸ್ ಅನ್ನು ಶಾಶ್ವತವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ ಎಂದು ಗುರುತಿಸಬೇಕೇ?",
      }),
    ).toBeInTheDocument();
  });
});
