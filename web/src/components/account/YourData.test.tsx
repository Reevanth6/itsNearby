import { act, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { AccountRequest, ClosingBusiness } from "@/lib/account-api";
import { ApiError, type Session } from "@/lib/auth";
import {
  button,
  challenge,
  click,
  enterCode,
  file,
  making,
  open,
  setUpPage,
  sheet,
  tearDownPage,
  user,
} from "@/test/your-data";

// ST-115 (SCR-MC-15 on the web, DEC-092 item 4): who the page is for, and the person's file.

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

describe("who the page is for", () => {
  it("shows nothing until the session is known, and restores it", async () => {
    auth.useSession.mockReturnValue({ status: "unknown", user: null });

    await open();

    expect(auth.restoreSession).toHaveBeenCalledOnce();
    expect(document.body).toHaveTextContent("");
    expect(api.accountRequests).not.toHaveBeenCalled();
  });

  it("asks a guest to sign in, and comes back here", async () => {
    auth.useSession.mockReturnValue({ status: "guest", user: null });

    await open();

    expect(screen.getByRole("link", { name: "Sign in to see your data" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fen%2Faccount",
    );
    expect(api.accountRequests).not.toHaveBeenCalled();
  });

  it("names the account by its masked number", async () => {
    await open();

    expect(screen.getByText("Signed in as +91******0001")).toBeVisible();
  });

  it("says that it is loading", async () => {
    api.accountRequests.mockReturnValueOnce(new Promise(() => undefined));

    await open();

    expect(screen.getByRole("status")).toHaveTextContent("Loading…");
  });

  it("says when it can't be read, and tries again", async () => {
    api.closingBusinesses.mockRejectedValueOnce(new ApiError(0, "network", null));
    await open();
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this.");

    await click("Try again");

    expect(button("Get my data")).toBeVisible();
  });
});

describe("download your data", () => {
  it("sends a code that gets the file and nothing else, then waits for the file", async () => {
    await open();
    expect(screen.getByText(/Our staff's private notes/)).toBeVisible();

    await click("Get my data");
    expect(stepUp.startStepUp).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "en");
    expect(sheet()).toHaveTextContent(
      "We sent a code to +91******0001. It gets your file and does nothing else.",
    );
    expect(screen.queryByRole("button", { name: "Change number" })).toBeNull();
    await enterCode();

    expect(stepUp.grantStepUp).toHaveBeenCalledWith("step-1", "417123", "DATA_EXPORT");
    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "token-1", null);
    expect(sheet()).toBeNull();
    // The button is gone: a keyboard or a screen reader goes on from what took its place.
    expect(screen.getByRole("status")).toHaveFocus();
    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");
    api.accountRequests.mockResolvedValueOnce([making]);
    await act(() => vi.advanceTimersByTimeAsync(3_000));
    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");
    api.accountRequests.mockRejectedValueOnce(new ApiError(0, "network", null)); // the next may
    await act(() => vi.advanceTimersByTimeAsync(3_000));
    api.accountRequests.mockResolvedValueOnce([file()]);
    await act(() => vi.advanceTimersByTimeAsync(3_000));

    expect(screen.getByRole("status")).toHaveTextContent("Your file is ready until 2 Jan 2027");
    await click("Download");
    expect(api.downloadFile).toHaveBeenCalledExactlyOnceWith("file-1", undefined);
  });

  it("stops asking after a minute and says to come back", async () => {
    api.accountRequests.mockResolvedValue([making]);
    await open();
    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");

    await act(() => vi.advanceTimersByTimeAsync(63_000));
    expect(screen.getByRole("status")).toHaveTextContent("This takes longer than usual.");
    const asked = api.accountRequests.mock.calls.length;
    await act(() => vi.advanceTimersByTimeAsync(60_000));

    expect(api.accountRequests).toHaveBeenCalledTimes(asked);
  });

  it("doesn't start the minute again when the last answer comes late", async () => {
    let answer: (requests: AccountRequest[]) => void = () => undefined;
    api.accountRequests.mockResolvedValue([making]);
    await open();
    await act(() => vi.advanceTimersByTimeAsync(57_000));
    api.accountRequests.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));

    await act(() => vi.advanceTimersByTimeAsync(6_000));
    await act(async () => answer([making]));

    expect(screen.getByRole("status")).toHaveTextContent("This takes longer than usual.");
  });

  it("waits for the newer file while an older one is still in the list", async () => {
    api.accountRequests.mockResolvedValue([making, file()]); // newest first (accountRequests)

    await open();

    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");
    expect(screen.queryByRole("button", { name: "Download" })).toBeNull();
  });

  it.each([
    ["a deletion is no file", [{ ...making, kind: "ACCOUNT_DELETION" }]],
    ["an old file is gone", [file({ fileId: null, readyUntil: null })]],
    ["a file without its last day isn't offered", [file({ readyUntil: null })]],
  ])("offers a new file when %s", async (_why, requests) => {
    api.accountRequests.mockResolvedValue(requests);

    await open();

    expect(button("Get my data")).toBeEnabled();
    expect(screen.queryByRole("button", { name: "Download" })).toBeNull();
  });

  it("asks for a new code when this browser didn't just confirm the file", async () => {
    api.accountRequests.mockResolvedValue([file()]);
    api.downloadFile.mockRejectedValueOnce(new ApiError(403, "step_up_required", null));
    await open();

    await click("Download");
    await enterCode();

    expect(api.downloadFile).toHaveBeenLastCalledWith("file-1", "token-1");
    expect(api.askFor).not.toHaveBeenCalled();
    expect(sheet()).toBeNull();
  });

  it("says that a file is gone, and offers a new one", async () => {
    api.accountRequests.mockResolvedValue([file()]);
    api.downloadFile.mockRejectedValue(new ApiError(404, "not_found", null));
    await open();

    await click("Download");

    expect(screen.getByRole("status")).toHaveTextContent("This file is no longer here.");
    await click("Get my data");
    await enterCode();
    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "token-1", "file-1");
  });

  it.each([
    [new ApiError(0, "network", null), /connection/i],
    [new Error("a bug"), /went wrong/i],
  ])("says why it couldn't download (%s)", async (error, words) => {
    api.accountRequests.mockResolvedValue([file()]);
    api.downloadFile.mockRejectedValue(error);
    await open();

    await click("Download");

    expect(screen.getByRole("alert")).toHaveTextContent(words);
    expect(button("Download")).toBeEnabled();
  });
});

it("is there in the Kannada pages too", async () => {
  api.accountRequests.mockResolvedValue([file()]);

  await open("kn");

  expect(button("Download")).toBeVisible();
});
