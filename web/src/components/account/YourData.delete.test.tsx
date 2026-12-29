import { act, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { AccountRequest, ClosingBusiness } from "@/lib/account-api";
import { ApiError, type Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import {
  button,
  challenge,
  click,
  enterCode,
  open,
  setUpPage,
  sheet,
  shop,
  tearDownPage,
  user,
} from "@/test/your-data";

// ST-115 (ID-05.1, ID-05.2, V2-LIF-01.2): closing the account, and what is said before it.

const auth = vi.hoisted(() => ({
  useSession: vi.fn<() => Session>(),
  restoreSession: vi.fn(),
  signOut: vi.fn(),
  resendChallenge: vi.fn(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));
const api = vi.hoisted(() => ({
  accountRequests: vi.fn<() => Promise<AccountRequest[]>>(),
  closingBusinesses: vi.fn<() => Promise<ClosingBusiness[]>>(),
  askFor: vi.fn(),
  downloadFile: vi.fn(),
}));
vi.mock("@/lib/account-api", () => api);
const stepUp = vi.hoisted(() => ({ startStepUp: vi.fn(), grantStepUp: vi.fn() }));
vi.mock("@/lib/step-up", () => stepUp);
const loadPage = vi.hoisted(() => vi.fn());
vi.mock("@/lib/navigate", () => ({ loadPage }));
const forgetThisDevice = vi.hoisted(() => vi.fn());
vi.mock("@/lib/forget-device", () => ({ forgetThisDevice }));
beforeEach(() => {
  setUpPage();
  auth.useSession.mockReturnValue({ status: "signed-in", user });
  auth.restoreSession.mockReset().mockResolvedValue(undefined);
  auth.signOut.mockReset().mockResolvedValue(undefined);
  loadPage.mockClear();
  forgetThisDevice.mockClear();
  api.accountRequests.mockReset().mockResolvedValue([]);
  api.closingBusinesses.mockReset().mockResolvedValue([]);
  api.askFor.mockReset().mockResolvedValue(undefined);
  api.downloadFile.mockReset().mockResolvedValue(undefined);
  stepUp.startStepUp.mockReset().mockImplementation(async () => challenge());
  stepUp.grantStepUp.mockReset().mockResolvedValue("token-1");
});
afterEach(tearDownPage);

describe("delete your account", () => {
  it("DEC-099: says how long a claim's papers and messages stay, and that it does", async () => {
    await open();

    const stays = screen.getByText("What stays, and for how long").closest("details");
    expect(stays).toHaveTextContent("Papers and messages of a claim you submitted: 1 to 3 years");
    expect(stays).toHaveTextContent(
      "That you claimed a business, when, and the result, without your name or number",
    );
  });

  it("says of each shop what happens to it", async () => {
    api.closingBusinesses.mockResolvedValue([
      shop("Kaveri Fans"),
      shop("Meera Tailoring", { hasPublicPlace: false }),
      shop("Asha Sweets", { outcome: "STAYS_WITH_CO_OWNER", hasPublicPlace: false }),
      shop("Ravi Tools", { outcome: "STAYS_SUSPENDED" }),
      shop("Old Draft", { outcome: "REMOVED" }),
    ]);

    await open();

    const unmanaged =
      `Stays on ${BRAND_NAME} as "not managed by its owner". Its phone numbers are removed, and ` +
      "someone else may claim it.";
    const said = screen.getAllByRole("listitem").map((item) => item.textContent);
    expect(said.slice(0, 5)).toEqual([
      `Kaveri Fans${unmanaged}`,
      `Meera Tailoring${unmanaged}You run it from home: its name and area stay too. ` +
        "After this, you can ask us to remove them.",
      "Asha SweetsStays with its other owner.",
      "Ravi ToolsStays suspended, and nobody sees it.",
      "Old DraftIt was never published. It is removed.",
    ]);
    expect(
      screen.getByText("Your shop's public page, with its name, texts and photos"),
    ).toBeInTheDocument();
  });

  it("asks someone without a shop only whether they mean it", async () => {
    await open();
    expect(screen.queryByRole("heading", { name: "Your shops" })).toBeNull();
    expect(screen.queryByText(/Your shop's public page/)).toBeNull();

    await click("Delete my account");

    expect(sheet("Delete your account?")).toHaveAccessibleDescription("This can't be undone.");
    expect(button("Keep my account")).toHaveFocus();
    await click("Keep my account");
    expect(sheet("Delete your account?")).toBeNull();
    expect(stepUp.startStepUp).not.toHaveBeenCalled();
  });

  it("reads the shops again before it asks, as a co-owner may have left", async () => {
    api.closingBusinesses
      .mockResolvedValueOnce([shop("Kaveri Fans", { outcome: "STAYS_WITH_CO_OWNER" })])
      .mockResolvedValueOnce([
        shop("Kaveri Fans"),
        shop("Ravi Tools", { outcome: "STAYS_SUSPENDED" }),
      ]);
    await open();

    await click("Delete my account");

    expect(sheet("Delete your account?")).toHaveAccessibleDescription(
      `This can't be undone. Kaveri Fans and Ravi Tools will have no owner on ${BRAND_NAME}.`,
    );
  });

  it("doesn't ask when it can't say what would happen", async () => {
    await open();
    api.closingBusinesses.mockRejectedValueOnce(new ApiError(0, "network", null));

    await click("Delete my account");

    expect(sheet("Delete your account?")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this.");
  });

  async function reachCode() {
    await open();
    await click("Delete my account");
    await click("Send me a code to delete it");
  }
  const confirm = () => enterCode("417123", "Delete my account");

  it("needs a code that says what it does, forgets this device, signs out and goes", async () => {
    let signedOut: () => void = () => undefined;
    auth.signOut.mockReturnValue(new Promise<void>((resolve) => (signedOut = resolve)));
    await reachCode();
    expect(stepUp.startStepUp).toHaveBeenCalledExactlyOnceWith("ACCOUNT_DELETION", "en");
    expect(sheet()).toHaveTextContent("It deletes your account and does nothing else.");

    await confirm();

    expect(stepUp.grantStepUp).toHaveBeenCalledWith("step-1", "417123", "ACCOUNT_DELETION");
    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("ACCOUNT_DELETION", "token-1");
    expect(forgetThisDevice).toHaveBeenCalledOnce();
    // Signed out in this tab already: it never shows "Sign in" on the way.
    auth.useSession.mockReturnValue({ status: "guest", user: null });
    expect(screen.getByRole("status")).toHaveTextContent("Deleting your account…");
    expect(loadPage).not.toHaveBeenCalled();
    await act(async () => signedOut());
    expect(loadPage).toHaveBeenCalledExactlyOnceWith("/en/account/deleted");
  });

  it("tells the only admin to hand over first", async () => {
    api.askFor.mockRejectedValue(new ApiError(409, "last_platform_admin", null));
    await reachCode();

    await confirm();

    expect(sheet()).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("You are the only admin.");
    expect(loadPage).not.toHaveBeenCalled();
  });

  it.each([new ApiError(0, "network", null), new Error("a bug")])(
    "stays on the page when it may not have arrived (%s)",
    async (error) => {
      api.askFor.mockRejectedValue(error);
      await reachCode();

      await confirm();

      expect(sheet()).toBeVisible();
      expect(forgetThisDevice).not.toHaveBeenCalled();
      expect(loadPage).not.toHaveBeenCalled();
    },
  );
});
