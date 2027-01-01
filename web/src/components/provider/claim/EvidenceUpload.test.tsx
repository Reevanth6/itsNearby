import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Claim, ClaimsOutcome } from "@/lib/claims-api";
import { aClaim, anEvidence } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { EvidenceSection } from "./EvidenceSection";
import type { ChainContext, UploadEnd, UploadRequest } from "./upload-chain";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f (design §27.2, §27.3, §28.1 A9, §28.2 S-32, S-34 to S-37, §28.3 U33, U40): a
// claim's files, Remove, and "Add a file" with its stages, Cancel, Retry and Refresh.

const auth = vi.hoisted(() => ({
  session: {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/claims/claim-1" }));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const api = vi.hoisted(() => ({
  removeEvidence: vi.fn<(claimId: string, evidenceId: string) => Promise<ClaimsOutcome<true>>>(),
}));
vi.mock("@/lib/claims-api", () => api);
const chain = vi.hoisted(() => ({
  uploadEvidence: vi.fn<(request: UploadRequest, context: ChainContext) => Promise<UploadEnd>>(),
  resumeEvidence:
    vi.fn<(request: UploadRequest, mediaId: string, context: ChainContext) => Promise<UploadEnd>>(),
}));
vi.mock("./upload-chain", () => chain);

const onReload = vi.fn();
const onBusy = vi.fn<(isBusy: boolean) => void>();

/** An upload the test ends, with the context it was given. */
function heldUpload(mock: typeof chain.uploadEvidence | typeof chain.resumeEvidence) {
  const held = {
    context: null as ChainContext | null,
    end: (_: UploadEnd) => {},
  };
  mock.mockImplementation((...args: unknown[]) => {
    held.context = args[args.length - 1] as ChainContext;
    return new Promise<UploadEnd>((resolve) => (held.end = resolve));
  });
  return held;
}

async function renderSection(claim: Claim = aClaim()) {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <EvidenceSection claim={claim} onReload={onReload} onBusy={onBusy} />
      </ProviderLocaleProvider>,
    ),
  );
}

const aPdf = () => new File(["%PDF"], "bill.pdf", { type: "application/pdf" });
const status = () =>
  within(screen.getByRole("region", { name: "Add a file" })).getAllByRole("status")[0];
const uploadButton = () => screen.getByRole("button", { name: "Upload" });

function chooseFile(file: File | null) {
  const input = screen.getByLabelText("Choose the file") as HTMLInputElement;
  fireEvent.change(input, { target: { files: file === null ? [] : [file] } });
}

async function fillAndSend(type = "Electricity or water bill with the shop's address") {
  fireEvent.click(screen.getByRole("radio", { name: type }));
  chooseFile(aPdf());
  fireEvent.click(screen.getByRole("checkbox", { name: /I may share these files/ }));
  await act(async () => fireEvent.click(uploadButton()));
}

function setOnline(isOnline: boolean) {
  Object.defineProperty(navigator, "onLine", { configurable: true, get: () => isOnline });
  window.dispatchEvent(new Event(isOnline ? "online" : "offline"));
}

beforeEach(() => {
  onReload.mockReset();
  onBusy.mockReset();
  api.removeEvidence.mockReset();
  chain.uploadEvidence.mockReset();
  chain.resumeEvidence.mockReset();
});

afterEach(() => setOnline(true));

describe("the files list", () => {
  it("A9: counts the files, lists each with status and date, or says there are none", async () => {
    const { unmount } = await renderSection();
    expect(screen.getByText("0 of 5 files")).toBeVisible();
    expect(screen.getByText("No files added yet.")).toBeVisible();
    expect(screen.getByText(/Add one document from the list/)).toBeVisible();
    unmount();
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    expect(screen.getByText("1 of 5 files")).toBeVisible();
    expect(screen.getByRole("listitem")).toHaveTextContent(
      "Electricity or water bill with the shop's address – Added, 18 Dec 2026",
    );
  });

  it("U40: at 5 files it says so instead of offering the upload", async () => {
    const evidence = [1, 2, 3, 4, 5].map((n) => anEvidence({ id: `e-${n}` }));
    await renderSection(aClaim({ evidence }));
    expect(
      screen.getByText("A claim holds at most 5 files. Remove one to add another."),
    ).toBeVisible();
    expect(screen.queryByRole("region", { name: "Add a file" })).toBeNull();
  });

  it("offers neither the upload nor Remove once the claim no longer takes files", async () => {
    await renderSection(aClaim({ status: "SUBMITTED", evidence: [anEvidence()] }));
    expect(screen.queryByRole("region", { name: "Add a file" })).toBeNull();
    expect(screen.queryByText(/Add one document from the list/)).toBeNull();
    expect(screen.queryByRole("button", { name: /^Remove/ })).toBeNull();
  });

  it("API-40.19b: removes a file, says so, and reads the claim again", async () => {
    let answer: (outcome: ClaimsOutcome<true>) => void = () => {};
    api.removeEvidence.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    const remove = screen.getByRole("button", {
      name: "Remove Electricity or water bill with the shop's address",
    });
    await act(async () => fireEvent.click(remove));
    expect(api.removeEvidence).toHaveBeenCalledWith("claim-1", "evidence-1", PERSON);
    expect(remove).toBeDisabled();
    expect(remove).toHaveAttribute("aria-busy", "true");
    await act(async () => answer({ status: "found", value: true }));
    expect(screen.getByText("File removed")).toHaveAttribute("role", "status");
    expect(onReload).toHaveBeenCalledOnce();
  });

  it("clears File removed once an upload ends, and says it for the next removal", async () => {
    api.removeEvidence.mockResolvedValue({ status: "found", value: true });
    const upload = heldUpload(chain.uploadEvidence);
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    const remove = () => screen.getByRole("button", { name: /^Remove / });
    await act(async () => fireEvent.click(remove()));
    expect(screen.getByText("File removed")).toBeVisible();
    await fillAndSend();
    await act(async () => upload.end({ kind: "added" }));
    expect(screen.queryByText("File removed")).toBeNull();
    await act(async () => fireEvent.click(remove()));
    expect(screen.getByText("File removed")).toBeVisible();
  });

  it("clears File removed before a second removal says it, so it is announced again", async () => {
    api.removeEvidence.mockResolvedValue({ status: "found", value: true });
    await renderSection(aClaim({ evidence: [anEvidence(), anEvidence({ id: "evidence-2" })] }));
    const region = screen.getAllByRole("status").find((item) => item.closest("li") === null);
    const changes: string[] = [];
    const observer = new MutationObserver((records) => {
      const text = (nodes: NodeList) => [...nodes].map((node) => node.textContent).join("");
      for (const record of records)
        changes.push(`${text(record.removedNodes)}>${text(record.addedNodes)}`);
    });
    observer.observe(region as HTMLElement, { childList: true, subtree: true });
    for (const button of screen.getAllByRole("button", { name: /^Remove / })) {
      await act(async () => fireEvent.click(button));
    }
    observer.disconnect();
    expect(changes).toEqual([">File removed", "File removed>", ">File removed"]);
  });

  it("S-49: a refused removal (403) keeps the file and says so, never File removed", async () => {
    api.removeEvidence.mockResolvedValue({ status: "not-found" });
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: /^Remove/ })));
    expect(screen.queryByText("File removed")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("We can't find this page");
    expect(onReload).not.toHaveBeenCalled();
  });

  it("says a file the team has seen can't be removed, keeping it listed", async () => {
    api.removeEvidence.mockResolvedValue({ status: "refused", code: "conflict" });
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    await act(async () => fireEvent.click(screen.getByRole("button", { name: /^Remove/ })));
    expect(screen.getByRole("alert")).toHaveTextContent("our team has already seen it");
    expect(screen.getByRole("button", { name: /^Remove/ })).toBeEnabled();
    expect(onReload).not.toHaveBeenCalled();
  });

  it("INFO_REQUESTED: Remove only for a file added after the latest request", async () => {
    const claim = aClaim({
      status: "INFO_REQUESTED",
      history: [
        { status: "INFO_REQUESTED", at: "2026-12-18T04:00:00Z" },
        { status: "INFO_REQUESTED", at: "2026-12-18T06:00:00Z" },
      ],
      evidence: [
        anEvidence({ id: "before", createdAt: "2026-12-18T05:30:00Z" }),
        anEvidence({
          id: "after",
          evidenceType: "STOREFRONT_PHOTO",
          createdAt: "2026-12-18T07:00:00Z",
        }),
      ],
    });
    await renderSection(claim);
    const removes = screen.getAllByRole("button", { name: /^Remove/ });
    expect(removes).toHaveLength(1);
    expect(removes[0]).toHaveAccessibleName(/^Remove Photo of your shop front/);
  });

  it("names a file type or status it has no words for by its code", async () => {
    await renderSection(
      aClaim({
        status: "SUBMITTED",
        evidence: [anEvidence({ evidenceType: "NEW_KIND", status: "ODD" })],
      }),
    );
    expect(screen.getByRole("listitem")).toHaveTextContent("NEW_KIND – ODD, 18 Dec 2026");
  });

  it("disables Remove offline", async () => {
    setOnline(false);
    await renderSection(aClaim({ evidence: [anEvidence()] }));
    expect(screen.getByRole("button", { name: /^Remove/ })).toBeDisabled();
  });
});

describe("adding a file", () => {
  it("U33: offers the document types, then the photo, with the privacy notice", async () => {
    await renderSection();
    const radios = screen.getAllByRole("radio").map((radio) => (radio as HTMLInputElement).value);
    expect(radios).toEqual([
      "GST_CERTIFICATE",
      "SHOP_ESTABLISHMENT_LICENSE",
      "UTILITY_BILL",
      "TRADE_LICENSE",
      "UDYAM_REGISTRATION",
      "STOREFRONT_PHOTO",
    ]);
    expect(screen.getByRole("link", { name: "Privacy notice" })).toHaveAttribute(
      "href",
      "/en/legal/privacy",
    );
    expect(
      screen.getByText("Uploads in progress stop if you leave or reload this page."),
    ).toBeVisible();
  });

  it("BUG-106: says not to send an Aadhaar card, and to cover the number on another paper", async () => {
    await renderSection();
    expect(
      screen.getByText(
        "Don't send an Aadhaar card. If another paper shows an Aadhaar number, cover the number " +
          "before you take the photo or scan it.",
      ),
    ).toBeVisible();
  });

  it("U52, S-50: the privacy notice says how long files are kept in every case", async () => {
    await renderSection();
    const notice = screen.getByText(/Only our verification team sees these files/);
    for (const part of [
      "If a photo of your shop front has a location, we check it against your shop's location. " +
        "We remove the location from every photo.",
      "a claim's files and messages for 1 year after it is turned down, withdrawn or closed",
      "3 years after it is approved or the verification is withdrawn",
      "If you withdraw a claim before you submit it, or don't submit it within 90 days, its files",
      "deleted within 30 days",
    ]) {
      expect(notice).toHaveTextContent(part);
    }
  });

  it("S-35: the file input takes a photo's types for the photo, else a document's", async () => {
    await renderSection();
    const input = screen.getByLabelText("Choose the file");
    expect(input).toHaveAttribute("accept", "application/pdf,image/jpeg,image/png");
    expect(screen.getByText("PDF, JPG or PNG, up to 10 MB.")).toBeVisible();
    fireEvent.click(screen.getByRole("radio", { name: /^Photo of your shop front/ }));
    expect(input).toHaveAttribute("accept", "image/jpeg,image/png");
    expect(screen.getByText("JPG or PNG, up to 10 MB.")).toBeVisible();
  });

  it("says what is missing only after Upload, sending nothing until it is there", async () => {
    await renderSection();
    expect(screen.queryByText("Choose what the file is.")).toBeNull();
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getByText("Choose what the file is.")).toBeVisible();
    expect(screen.getByText("Choose a file.")).toBeVisible();
    expect(screen.getByText("Tick the box to confirm you may share these files.")).toBeVisible();
    const input = screen.getByLabelText("Choose the file");
    expect(input).toHaveAttribute("aria-invalid", "true");
    expect(input.getAttribute("aria-describedby")).toMatch(/file-hint .*file-error$/);
    const licence = screen.getByRole("radio", { name: "Trade licence" });
    expect(licence).toHaveAccessibleDescription("Choose what the file is.");
    fireEvent.click(screen.getByRole("radio", { name: "Trade licence" }));
    chooseFile(aPdf());
    expect(screen.queryByText("Choose a file.")).toBeNull();
    expect(licence).not.toHaveAttribute("aria-describedby");
    chooseFile(null);
    expect(screen.getByText("Choose a file.")).toBeVisible();
    expect(chain.uploadEvidence).not.toHaveBeenCalled();
  });

  it("BUG-050: a GSTIN begun after a refused Upload isn't called wrong yet", async () => {
    await renderSection();
    fireEvent.click(screen.getByRole("radio", { name: "GST certificate" }));
    await act(async () => fireEvent.click(uploadButton()));
    fireEvent.change(screen.getByLabelText("GSTIN (optional)"), { target: { value: "29A" } });
    expect(screen.queryByText(/Check the GSTIN/)).toBeNull();
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getByText(/Check the GSTIN/)).toBeVisible();
  });

  it("U51: a refused Upload focuses the first field in error", async () => {
    await renderSection();
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getAllByRole("radio")[0]).toHaveFocus();
    fireEvent.click(screen.getByRole("radio", { name: "Trade licence" }));
    chooseFile(aPdf());
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getByRole("checkbox", { name: /I may share these files/ })).toHaveFocus();
  });

  it("S-36: a GST certificate's optional GSTIN is upper-cased and checked first", async () => {
    heldUpload(chain.uploadEvidence);
    await renderSection();
    expect(screen.queryByLabelText("GSTIN (optional)")).toBeNull();
    fireEvent.click(screen.getByRole("radio", { name: "GST certificate" }));
    const gstin = screen.getByLabelText("GSTIN (optional)");
    fireEvent.change(gstin, { target: { value: "29abcde 1234f1z5x" } });
    expect(gstin).toHaveValue("29ABCDE1234F1Z5X");
    chooseFile(aPdf());
    fireEvent.click(screen.getByRole("checkbox"));
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getByText(/Check the GSTIN/)).toBeVisible();
    expect(gstin).toHaveAttribute("aria-invalid", "true");
    expect(chain.uploadEvidence).not.toHaveBeenCalled();
    fireEvent.change(gstin, { target: { value: "29abcde1234f1z5" } });
    expect(gstin).toHaveAttribute("aria-invalid", "false");
    await act(async () => fireEvent.click(uploadButton()));
    expect(chain.uploadEvidence.mock.calls[0][0]).toMatchObject({
      claimId: "claim-1",
      businessId: "business-1",
      evidenceType: "GST_CERTIFICATE",
      reference: "29ABCDE1234F1Z5",
    });
  });

  it("sends no reference for a GST certificate without a GSTIN, nor for another type", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "problem", problem: "blocked" });
    await renderSection();
    await fillAndSend("GST certificate");
    expect(chain.uploadEvidence.mock.calls[0][0].reference).toBeNull();
    fireEvent.change(screen.getByLabelText("GSTIN (optional)"), {
      target: { value: "29ABCDE1234F1Z5" },
    });
    fireEvent.click(screen.getByRole("radio", { name: "Trade licence" }));
    await act(async () => fireEvent.click(uploadButton()));
    expect(chain.uploadEvidence.mock.calls[1][0]).toMatchObject({
      evidenceType: "TRADE_LICENSE",
      reference: null,
    });
    // S-51: a new file is a new ticket key; its retries keep it (the Try again test).
    const [first, second] = chain.uploadEvidence.mock.calls.map((call) => call[0].ticketKey);
    expect(second).not.toBe(first);
  });

  it("U33: says each stage in one polite line, the percentage shown but not read out", async () => {
    const upload = heldUpload(chain.uploadEvidence);
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent("Preparing…");
    expect(uploadButton()).toBeDisabled();
    expect(upload.context?.userId).toBe("user-1");
    await act(async () => upload.context?.onStage("uploading", 40));
    expect(status()).toHaveTextContent("Uploading…");
    expect(screen.getByText("Uploading 40%")).toHaveAttribute("aria-hidden", "true");
    await act(async () => upload.context?.onStage("checking", 100));
    expect(status()).toHaveTextContent("Checking the file…");
    expect(screen.queryByText(/Uploading \d+%/)).toBeNull();
  });

  it("S-37: once added, says so, clears the file and GSTIN, reads the claim again", async () => {
    const upload = heldUpload(chain.uploadEvidence);
    await renderSection();
    fireEvent.click(screen.getByRole("radio", { name: "GST certificate" }));
    fireEvent.change(screen.getByLabelText("GSTIN (optional)"), {
      target: { value: "29ABCDE1234F1Z5" },
    });
    chooseFile(aPdf());
    const picked = screen.getByLabelText("Choose the file");
    fireEvent.click(screen.getByRole("checkbox"));
    await act(async () => fireEvent.click(uploadButton()));
    await act(async () => upload.end({ kind: "added" }));
    expect(status()).toHaveTextContent("Added");
    expect(screen.getByLabelText("GSTIN (optional)")).toHaveValue("");
    // A new, empty file input: the browser keeps no picked file to send twice.
    expect(screen.getByLabelText("Choose the file")).not.toBe(picked);
    expect(onReload).toHaveBeenCalledOnce();
    await act(async () => fireEvent.click(uploadButton()));
    expect(screen.getByText("Choose a file.")).toBeVisible();
    expect(chain.uploadEvidence).toHaveBeenCalledOnce();
  });

  it("ends an upload that faults, not leaving it Preparing, and offers a retry", async () => {
    const warn = vi.spyOn(console, "warn").mockImplementation(() => {});
    chain.uploadEvidence.mockRejectedValueOnce(new Error("the file could not be read"));
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent("This file couldn't be uploaded. Try again.");
    expect(screen.getByRole("button", { name: "Try again" })).toBeVisible();
    expect(warn).toHaveBeenCalledWith("Upload stopped by an unexpected error");
    warn.mockRestore();
  });

  it("asks for the box again for the next file", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "added" });
    await renderSection();
    await fillAndSend();
    expect(screen.getByRole("checkbox", { name: /I may share these files/ })).not.toBeChecked();
  });

  it("S-34: Cancel stops the upload and says so, and nothing is retried", async () => {
    const upload = heldUpload(chain.uploadEvidence);
    await renderSection();
    await fillAndSend();
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Cancel" })));
    expect(upload.context?.signal.aborted).toBe(true);
    // A stage the chain reports after the cancel isn't shown.
    await act(async () => upload.context?.onStage("uploading", 80));
    expect(screen.queryByText("Uploading 80%")).toBeNull();
    await act(async () => upload.end({ kind: "aborted" }));
    expect(status()).toHaveTextContent("Upload cancelled.");
    expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
    expect(onReload).not.toHaveBeenCalled();
  });

  it("uploads one file at a time, even if the form is submitted again meanwhile", async () => {
    heldUpload(chain.uploadEvidence);
    await renderSection();
    await fillAndSend();
    await act(async () => fireEvent.submit(uploadButton().closest("form") as HTMLFormElement));
    expect(chain.uploadEvidence).toHaveBeenCalledOnce();
  });

  it.each([
    ["connectionLost", "Connection lost. Try again."],
    ["failed", "This file couldn't be uploaded. Try again."],
  ] as const)("S-34: after %s, Try again sends the same file again", async (problem, line) => {
    chain.uploadEvidence.mockResolvedValueOnce({ kind: "problem", problem });
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent(line);
    const first = chain.uploadEvidence.mock.calls[0][0];
    const upload = heldUpload(chain.uploadEvidence);
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(chain.uploadEvidence.mock.calls[1][0]).toBe(first);
    // S-51: one key per picked file, kept for its retries.
    expect(first.ticketKey).toEqual(expect.any(String));
    expect(upload.context?.signal.aborted).toBe(false);
  });

  it.each([
    ["tooBig", "This file is over 10 MB."],
    ["wrongType", "Use a PDF, JPG or PNG file."],
    ["wrongTypePhoto", "Use a JPG or PNG photo."],
    ["dailyLimit", "You've uploaded the most files allowed today (20). Try again tomorrow."],
    ["blocked", "This file couldn't be accepted. Try a different file."],
  ] as const)("S-35: says %s, with no retry of the same file", async (problem, line) => {
    chain.uploadEvidence.mockResolvedValue({ kind: "problem", problem });
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent(line);
    expect(screen.queryByRole("button", { name: "Try again" })).toBeNull();
    expect(onReload).not.toHaveBeenCalled();
  });

  it("A8: a file still being checked offers Refresh, checking the same upload", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "still-checking", mediaId: "media-1" });
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent("Still checking this file. Refresh in a minute.");
    const request = chain.uploadEvidence.mock.calls[0][0];
    chain.resumeEvidence.mockResolvedValue({ kind: "added" });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Refresh" })));
    expect(chain.resumeEvidence).toHaveBeenCalledWith(request, "media-1", expect.anything());
    expect(status()).toHaveTextContent("Added");
  });

  it("§27.3: a claim that changed meanwhile is read again", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "claim-changed" });
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent("This claim has changed. Reload to see the latest.");
    expect(onReload).toHaveBeenCalledOnce();
  });

  it("says a sign-out on the way", async () => {
    chain.uploadEvidence.mockResolvedValue({ kind: "signed-out" });
    await renderSection();
    await fillAndSend();
    expect(status()).toHaveTextContent("You were signed out.");
  });

  it("S-38: leaving the page stops the upload", async () => {
    const upload = heldUpload(chain.uploadEvidence);
    const { unmount } = await renderSection();
    await fillAndSend();
    unmount();
    expect(upload.context?.signal.aborted).toBe(true);
  });

  it("S-38: with nobody signed in, the upload names no person, so nothing is sent", async () => {
    const signedIn = auth.session;
    auth.session = { status: "guest", user: null };
    try {
      chain.uploadEvidence.mockResolvedValue({ kind: "signed-out" });
      await renderSection();
      await fillAndSend();
      expect(chain.uploadEvidence.mock.calls[0][1].userId).toBe("");
    } finally {
      auth.session = signedIn;
    }
  });

  it("disables Upload offline", async () => {
    setOnline(false);
    await renderSection();
    expect(uploadButton()).toBeDisabled();
  });
});
