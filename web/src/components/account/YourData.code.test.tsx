import { act, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { AccountRequest, ClosingBusiness } from "@/lib/account-api";
import { ApiError, type Session } from "@/lib/auth";
import {
  button,
  challenge,
  click,
  enterCode,
  inSeconds,
  open,
  setUpPage,
  sheet,
  tearDownPage,
  user,
} from "@/test/your-data";

// ST-115 (API-10.6, security review S-7): the code that comes before the file or the deletion.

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

beforeEach(() => {
  setUpPage();
  auth.useSession.mockReturnValue({ status: "signed-in", user });
  auth.restoreSession.mockReset().mockResolvedValue(undefined);
  api.accountRequests.mockReset().mockResolvedValue([]);
  api.closingBusinesses.mockReset().mockResolvedValue([]);
  api.askFor.mockReset().mockResolvedValue(undefined);
  api.downloadFile.mockReset().mockResolvedValue(undefined);
  stepUp.startStepUp.mockReset().mockImplementation(async () => challenge());
  stepUp.grantStepUp.mockReset().mockResolvedValue("token-1");
});
afterEach(tearDownPage);

describe("the code", () => {
  it("is asked for again only when it was wrong", async () => {
    stepUp.grantStepUp.mockRejectedValueOnce(new ApiError(401, "otp_invalid", null));
    await open();
    await click("Get my data");

    await enterCode("000000");
    expect(screen.getByRole("alert")).toHaveTextContent("Incorrect code. 4 attempts left.");
    await enterCode();

    expect(api.askFor).toHaveBeenCalledOnce();
  });

  it("isn't used twice when what it is for failed: a retry sends the same token", async () => {
    api.askFor.mockRejectedValueOnce(new ApiError(0, "network", null));
    await open();
    await click("Get my data");

    await enterCode();
    expect(screen.getByRole("alert")).toHaveTextContent(/connection/i);
    await enterCode();

    expect(stepUp.grantStepUp).toHaveBeenCalledOnce();
    expect(api.askFor).toHaveBeenCalledTimes(2);
  });

  it("needs a new one once its token is too old", async () => {
    api.askFor.mockRejectedValueOnce(new ApiError(403, "step_up_required", null));
    await open();
    await click("Get my data");

    await enterCode();

    expect(screen.getByRole("alert")).toHaveTextContent(/expired/i);
    await click("Get a new code");
    expect(stepUp.startStepUp).toHaveBeenCalledTimes(2);
    await enterCode();
    expect(stepUp.grantStepUp).toHaveBeenCalledTimes(2);
  });

  it("passes on what isn't an API problem as something that went wrong", async () => {
    api.askFor.mockRejectedValueOnce(new Error("a bug"));
    await open();
    await click("Get my data");

    await enterCode();

    expect(screen.getByRole("alert")).toHaveTextContent(/went wrong/i);
  });

  it("can be sent again after the API's wait", async () => {
    auth.resendChallenge.mockImplementation(async () => ({ resendAvailableAt: inSeconds(30) }));
    await open();
    await click("Get my data");
    expect(button("Resend code in 30 s")).toBeDisabled();

    await act(() => vi.advanceTimersByTimeAsync(30_000));
    await click("Resend code");

    expect(auth.resendChallenge).toHaveBeenCalledExactlyOnceWith("step-1", "en");
  });

  // BUG-064: a 503 that names a wait means that codes to this number are paused (DEC-005).
  it.each([
    [new ApiError(429, "rate_limited", 40), "Too many attempts. Try again in 40 s."],
    [
      new ApiError(503, "dependency_unavailable", 40),
      "We can't send codes right now. Try again in 40 seconds.",
    ],
  ])("isn't sent while the API says to wait, and the page counts it down (%s)", async (...row) => {
    const [refusal, words] = row;
    stepUp.startStepUp.mockRejectedValueOnce(refusal);
    await open();

    await click("Get my data");

    expect(sheet()).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent(words);
    expect(button("Get my data")).toBeDisabled();
    await act(() => vi.advanceTimersByTimeAsync(40_000));
    expect(screen.queryByRole("alert")).toBeNull();
    expect(button("Get my data")).toBeEnabled();
  });

  it("says why no code was sent", async () => {
    stepUp.startStepUp.mockRejectedValueOnce(new ApiError(0, "network", null));
    await open();

    await click("Get my data");

    expect(screen.getByRole("alert")).toHaveTextContent(/connection/i);
  });

  it("closes without doing anything", async () => {
    await open();
    await click("Get my data");

    await click("Close");

    expect(sheet()).toBeNull();
    expect(api.askFor).not.toHaveBeenCalled();
  });
});
