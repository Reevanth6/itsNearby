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
    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "token-1", {
      isRepeat: false,
    });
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

  // BUG-036: the job that makes a file can fail for good; asking again starts it once more.
  it("offers to ask again once a file takes longer, and waits a full minute for it", async () => {
    api.accountRequests.mockResolvedValue([making]);
    await open();
    expect(screen.queryByRole("button", { name: "Ask again" })).toBeNull();
    await act(() => vi.advanceTimersByTimeAsync(63_000));

    await click("Ask again");
    await enterCode();

    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "token-1", {
      isRepeat: true,
    });
    expect(screen.getByRole("status")).toHaveFocus();
    // The request keeps its first date, so the list still shows an old one.
    await act(() => vi.advanceTimersByTimeAsync(57_000));
    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");
    api.accountRequests.mockResolvedValue([file()]);
    await act(() => vi.advanceTimersByTimeAsync(3_000));
    expect(button("Download")).toBeVisible();
  });

  it("shows a file that an answer brings after the minute, and looks no more", async () => {
    let answer: (requests: AccountRequest[]) => void = () => undefined;
    api.accountRequests.mockResolvedValue([making]);
    await open();
    await act(() => vi.advanceTimersByTimeAsync(57_000));
    api.accountRequests.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await act(() => vi.advanceTimersByTimeAsync(6_000));
    expect(button("Ask again")).toBeVisible();
    expect(vi.getTimerCount()).toBe(0);

    await act(async () => answer([file()]));

    expect(button("Download")).toBeVisible();
  });

  it("looks for nothing when nothing was asked for", async () => {
    await open();

    await act(() => vi.advanceTimersByTimeAsync(60_000));

    expect(api.accountRequests).toHaveBeenCalledOnce();
  });

  it("offers it at once for a file asked for long ago, and still looks for the file", async () => {
    const asked = { ...making, requestedAt: "2026-12-26T05:58:59Z" }; // 61 s before
    api.accountRequests.mockResolvedValue([asked]);

    await open();

    expect(screen.getByRole("status")).toHaveTextContent("or ask for it again");
    expect(button("Ask again")).toBeEnabled();
    await act(() => vi.advanceTimersByTimeAsync(3_000));
    expect(button("Ask again")).toBeEnabled();
    api.accountRequests.mockResolvedValue([file()]);
    await act(() => vi.advanceTimersByTimeAsync(3_000));
    expect(button("Download")).toBeVisible();
    const reads = api.accountRequests.mock.calls.length;
    await act(() => vi.advanceTimersByTimeAsync(60_000));
    expect(api.accountRequests).toHaveBeenCalledTimes(reads); // it is here: nothing to look for
  });

  it("downloads the file that came while the code for another was typed", async () => {
    const asked = { ...making, requestedAt: "2026-12-25T06:00:00Z" };
    api.accountRequests.mockResolvedValue([asked]);
    await open();
    await click("Ask again");
    api.accountRequests.mockResolvedValue([file()]);
    await act(() => vi.advanceTimersByTimeAsync(3_000));

    await enterCode();

    expect(api.downloadFile).toHaveBeenCalledExactlyOnceWith("file-1", "token-1");
    expect(api.askFor).not.toHaveBeenCalled();
  });

  it("starts the minute again when it is asked again while it looks", async () => {
    const asked = { ...making, requestedAt: "2026-12-25T06:00:00Z" };
    api.accountRequests.mockResolvedValue([asked]);
    await open();
    await act(() => vi.advanceTimersByTimeAsync(57_000));

    await click("Ask again");
    await enterCode();
    await act(() => vi.advanceTimersByTimeAsync(57_000));

    expect(screen.getByRole("status")).toHaveTextContent("Preparing your file…");
    await act(() => vi.advanceTimersByTimeAsync(6_000));
    expect(button("Ask again")).toBeEnabled();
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
    expect(api.askFor).toHaveBeenCalledExactlyOnceWith("DATA_EXPORT", "token-1", {
      oldFileId: "file-1",
    });
  });

  it.each([
    [new ApiError(0, "network", null), /connection/i],
    [new Error("a bug"), /went wrong/i],
    [new ApiError(429, "rate_limited", 40), "Too many attempts. Try again in 40 s."],
    [new ApiError(429, "rate_limited", null), "Too many attempts. Try again in 60 s."],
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
