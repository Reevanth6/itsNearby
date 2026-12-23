import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import ClaimStatusPage from "@/app/(console)/provider/claims/[claimId]/page";
import type { Session } from "@/lib/auth";
import type { AppealBody, Claim, ClaimsOutcome } from "@/lib/claims-api";
import { aClaim, anEvidence } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import type { ChainContext, UploadEnd, UploadRequest } from "./upload-chain";

// ST-093 W-UX8: what sends a claim's files (Submit, a reply, an appeal) waits for an upload or a
// removal on its way, and for the read that shows its result, so no file is left out.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({
  useParams: () => ({ claimId: "claim-1" }),
  usePathname: () => "/provider/claims/claim-1",
}));
const api = vi.hoisted(() => ({
  readClaim: vi.fn<(id: string) => Promise<ClaimsOutcome<Claim>>>(),
  submitClaim: vi.fn(),
  withdrawClaim: vi.fn(),
  appealClaim:
    vi.fn<(id: string, appeal: AppealBody, key: string) => Promise<ClaimsOutcome<Claim>>>(),
  respondToClaim: vi.fn(),
  removeEvidence: vi.fn<(claimId: string, evidenceId: string) => Promise<ClaimsOutcome<true>>>(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));
const chain = vi.hoisted(() => ({
  uploadEvidence: vi.fn<(request: UploadRequest, context: ChainContext) => Promise<UploadEnd>>(),
  resumeEvidence: vi.fn(),
}));
vi.mock("./upload-chain", () => chain);

const signedIn: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};
const BUSY = "Your files are being updated. You can send once that's done.";
const found = (claim: Claim): ClaimsOutcome<Claim> => ({ status: "found", value: claim });
const added = (id: string) => anEvidence({ id, createdAt: "2026-12-21T05:30:00Z" });

function claimIn(status: string, evidence = [added("e-1")]): Claim {
  return aClaim({
    status,
    appealable: status === "REJECTED",
    evidence,
    history: [{ status, at: "2026-12-20T05:00:00Z" }],
  });
}

/** A promise the test settles. */
function held<T>() {
  let settle: (value: T) => void = () => {};
  const promise = new Promise<T>((resolve) => (settle = resolve));
  return { promise, settle: (value: T) => act(async () => settle(value)) };
}

async function renderPage(claim: Claim) {
  api.readClaim.mockResolvedValue(found(claim));
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <ClaimStatusPage />
      </ProviderLocaleProvider>,
    ),
  );
}

async function startUpload() {
  const type = "Electricity or water bill with the shop's address";
  fireEvent.click(screen.getByRole("radio", { name: type }));
  fireEvent.change(screen.getByLabelText("Choose the file"), {
    target: { files: [new File(["%PDF"], "bill.pdf", { type: "application/pdf" })] },
  });
  fireEvent.click(screen.getByRole("checkbox", { name: /I may share these files/ }));
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Upload" })));
}

const button = (name: string) => screen.getByRole("button", { name });

beforeEach(() => {
  auth.session = signedIn;
  for (const call of [...Object.values(api), ...Object.values(chain)]) call.mockReset();
});

describe.each([
  ["DRAFT", "Submit for review"],
  ["INFO_REQUESTED", "Send"],
  ["REJECTED", "Send appeal"],
])("%s: %s waits for the claim's files", (status, name) => {
  it("while a file uploads, and until the claim shows it", async () => {
    await renderPage(claimIn(status));
    expect(button(name)).toBeEnabled();
    expect(button(name)).not.toHaveAccessibleDescription(new RegExp(BUSY));

    const upload = held<UploadEnd>();
    chain.uploadEvidence.mockReturnValue(upload.promise);
    await startUpload();
    expect(button(name)).toBeDisabled();
    expect(button(name)).toHaveAccessibleDescription(new RegExp(BUSY));

    const read = held<ClaimsOutcome<Claim>>();
    api.readClaim.mockReturnValue(read.promise);
    await upload.settle({ kind: "added" });
    expect(button(name)).toBeDisabled();

    await read.settle(found(claimIn(status, [added("e-1"), added("e-2")])));
    expect(button(name)).toBeEnabled();
    expect(screen.queryByText(BUSY)).toBeNull();
  });
});

it("an upload that is cancelled or fails lets the appeal go again", async () => {
  await renderPage(claimIn("REJECTED"));
  const upload = held<UploadEnd>();
  chain.uploadEvidence.mockReturnValue(upload.promise);
  await startUpload();
  await upload.settle({ kind: "problem", problem: "failed" });
  expect(button("Send appeal")).toBeEnabled();
});

it("a removal holds the appeal until the claim is read without the file", async () => {
  await renderPage(claimIn("REJECTED", [added("e-1"), added("e-2")]));
  const removal = held<ClaimsOutcome<true>>();
  api.removeEvidence.mockReturnValue(removal.promise);
  await act(async () => fireEvent.click(screen.getAllByRole("button", { name: /^Remove / })[0]));
  expect(button("Send appeal")).toBeDisabled();

  const read = held<ClaimsOutcome<Claim>>();
  api.readClaim.mockReturnValue(read.promise);
  await removal.settle({ status: "found", value: true });
  expect(button("Send appeal")).toBeDisabled();

  await read.settle(found(claimIn("REJECTED", [added("e-2")])));
  expect(button("Send appeal")).toBeEnabled();
  expect(screen.getByText("1 new file goes with your appeal.")).toBeVisible();
});

describe("when the answer to an attach or a removal is lost (S-7)", () => {
  const listed = () => screen.getByRole("region", { name: "Your documents" });

  it.each<[string, UploadEnd]>([
    ["a cancel", { kind: "aborted", mayBeAttached: true }],
    ["a lost answer", { kind: "problem", problem: "connectionLost", mayBeAttached: true }],
  ])("%s during the attach reads the claim before the appeal can go", async (_, end) => {
    await renderPage(claimIn("REJECTED", []));
    const upload = held<UploadEnd>();
    chain.uploadEvidence.mockReturnValue(upload.promise);
    await startUpload();
    const read = held<ClaimsOutcome<Claim>>();
    api.readClaim.mockReturnValue(read.promise);
    await upload.settle(end);
    expect(button("Send appeal")).toBeDisabled();
    await read.settle(found(claimIn("REJECTED", [added("e-1")])));
    expect(button("Send appeal")).toBeEnabled();
    expect(screen.getByText("1 new file goes with your appeal.")).toBeVisible();
  });

  it("a cancel before the attach reads nothing again", async () => {
    await renderPage(claimIn("REJECTED"));
    chain.uploadEvidence.mockResolvedValue({ kind: "aborted" });
    await startUpload();
    expect(api.readClaim).toHaveBeenCalledTimes(1);
  });

  it.each(["offline", "unavailable"] as const)("a removal that ends %s", async (status) => {
    await renderPage(claimIn("REJECTED"));
    api.removeEvidence.mockResolvedValue({ status });
    api.readClaim.mockResolvedValue(found(claimIn("REJECTED", [])));
    const remove = within(listed()).getByRole("button", { name: /^Remove / });
    await act(async () => fireEvent.click(remove));
    expect(within(listed()).queryByRole("listitem")).toBeNull();
    expect(screen.getByText("No new files go with your appeal.")).toBeVisible();
  });
});

describe("when the claim can't be read again", () => {
  const reason = "The bill is for this shop, at its old name.";

  it("keeps the page and what was typed, sends nothing, and offers a retry", async () => {
    await renderPage(claimIn("REJECTED", []));
    const box = screen.getByLabelText("Why should we look again?");
    fireEvent.change(box, { target: { value: reason } });
    api.readClaim.mockResolvedValue({ status: "offline" });
    chain.uploadEvidence.mockResolvedValue({ kind: "added" });
    await startUpload();
    expect(box).toHaveValue(reason);
    expect(button("Send appeal")).toBeDisabled();

    const read = held<ClaimsOutcome<Claim>>();
    api.readClaim.mockReturnValue(read.promise);
    await act(async () => fireEvent.click(button("Try again")));
    expect(screen.queryByRole("alert")).toBeNull();
    await read.settle(found(claimIn("REJECTED", [added("e-1")])));
    expect(button("Send appeal")).toBeEnabled();
    expect(box).toHaveValue(reason);
  });

  it("a claim that is gone still replaces the page", async () => {
    await renderPage(claimIn("REJECTED", []));
    api.readClaim.mockResolvedValue({ status: "not-found" });
    chain.uploadEvidence.mockResolvedValue({ kind: "added" });
    await startUpload();
    expect(screen.queryByRole("button", { name: "Send appeal" })).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("We can't find this page");
  });

  it("a withdrawal that went clears the notice", async () => {
    await renderPage(claimIn("INFO_REQUESTED", []));
    api.readClaim.mockResolvedValue({ status: "offline" });
    chain.uploadEvidence.mockResolvedValue({ kind: "added" });
    await startUpload();
    expect(screen.getByRole("alert")).toBeVisible();
    HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
      this.setAttribute("open", "");
    };
    HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
      this.removeAttribute("open");
    };
    api.withdrawClaim.mockResolvedValue(found(claimIn("WITHDRAWN", [])));
    await act(async () => fireEvent.click(button("Withdraw claim")));
    await act(async () => fireEvent.click(button("Withdraw")));
    expect(screen.getByText("Claim withdrawn")).toBeVisible();
    expect(screen.queryByRole("alert")).toBeNull();
  });
});

it("a refused removal lets the appeal go again", async () => {
  await renderPage(claimIn("REJECTED"));
  api.removeEvidence.mockResolvedValue({ status: "refused", code: "conflict" });
  await act(async () =>
    fireEvent.click(button("Remove " + "Electricity or water bill with the shop's address")),
  );
  expect(button("Send appeal")).toBeEnabled();
});

describe("a file gone elsewhere (400)", () => {
  const invalid = { status: "invalid", fields: [] } as unknown as ClaimsOutcome<Claim>;
  const reason = "The bill is for this shop, at its old name.";

  it("offers the latest claim, keeping the reason of the appeal", async () => {
    await renderPage(claimIn("REJECTED"));
    const box = screen.getByLabelText("Why should we look again?");
    fireEvent.change(box, { target: { value: reason } });
    api.appealClaim.mockResolvedValue(invalid);
    await act(async () => fireEvent.click(button("Send appeal")));
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("This claim has changed. Reload to see the latest.");

    api.readClaim.mockResolvedValue(found(claimIn("REJECTED", [])));
    await act(async () => fireEvent.click(within(alert).getByRole("button")));
    expect(screen.getByText("No new files go with your appeal.")).toBeVisible();
    expect(box).toHaveValue(reason);
    // A-UX4: the refusal goes with its button, and focus isn't lost.
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByRole("heading", { name: "Send appeal" })).toHaveFocus();
  });

  it("offers it for a reply too", async () => {
    await renderPage(claimIn("INFO_REQUESTED"));
    fireEvent.change(screen.getByRole("textbox", { name: "Your reply" }), {
      target: { value: "Here it is." },
    });
    api.respondToClaim.mockResolvedValue(invalid);
    await act(async () => fireEvent.click(button("Send")));
    const alert = screen.getByRole("alert");
    expect(alert).toHaveTextContent("This claim has changed.");
    await act(async () => fireEvent.click(within(alert).getByRole("button")));
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByRole("heading", { name: "Your reply" })).toHaveFocus();
  });

  it("stays a general refusal when no file was sent", async () => {
    await renderPage(claimIn("REJECTED", []));
    fireEvent.change(screen.getByLabelText("Why should we look again?"), {
      target: { value: reason },
    });
    api.appealClaim.mockResolvedValue(invalid);
    await act(async () => fireEvent.click(button("Send appeal")));
    expect(screen.getByRole("alert")).not.toHaveTextContent("This claim has changed.");
  });
});
