import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { EnforcementChange } from "@/lib/enforcement-api";
import type * as EnforcementApi from "@/lib/enforcement-api";
import { fieldErrors } from "@/test/field-errors";
import { EnforcementAction } from "./EnforcementAction";

// ST-081 slice 3 (design §2, §7; UX-AD-03): what will happen, the reason, the note, a new code.

const api = vi.hoisted(() => ({
  buyGrant: vi.fn<typeof EnforcementApi.buyGrant>(),
  enforce: vi.fn<typeof EnforcementApi.enforce>(),
}));
vi.mock("@/lib/enforcement-api", () => api);

const suspend: EnforcementChange = { kind: "businesses", id: "business-1", action: "suspend" };
const note = "Two callers never got what they paid for.";
const onDone = vi.fn();
const onReload = vi.fn();

beforeEach(() => {
  onDone.mockReset();
  onReload.mockReset();
  api.buyGrant.mockReset().mockResolvedValue({ status: "done", value: "grant-1" });
  api.enforce.mockReset().mockResolvedValue({ status: "done", value: "SUSPENDED" });
});

function open(change: EnforcementChange = suspend, name = "Suspend this business") {
  const rendered = render(
    <EnforcementAction
      change={change}
      returnTo="/admin/businesses/business-1"
      onDone={onDone}
      onReload={onReload}
    />,
  );
  fireEvent.click(screen.getByRole("button", { name }));
  return rendered;
}

const reasonField = () => screen.getByRole("combobox", { name: "Reason" });
const noteField = () => screen.getByRole("textbox", { name: "Note for other staff (required)" });
const codeField = () => screen.getByRole("textbox", { name: "Code from your authenticator app" });

function fill(code = "123456") {
  fireEvent.change(reasonField(), { target: { value: "FRAUD" } });
  fireEvent.change(noteField(), { target: { value: `  ${note} ` } });
  fireEvent.change(codeField(), { target: { value: code } });
}

async function press(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

const unlockAfter = (lockReason: string | null): EnforcementChange => ({
  kind: "users",
  id: "user-9",
  action: "unlock",
  lockReason,
});

// ST-122, DEC-109: whoever holds the number after a SIM swap passes a code or a call.
describe("unlocking an account that someone else was using", () => {
  const proof = (name: RegExp) => screen.getByRole("checkbox", { name });
  const papers = /papers their business was approved on/;

  function openStolen() {
    open(unlockAfter("ACCOUNT_COMPROMISED"), "Unlock this account");
    fireEvent.change(noteField(), { target: { value: note } });
    fireEvent.change(codeField(), { target: { value: "123456" } });
  }
  const choose = (value: string) => fireEvent.change(reasonField(), { target: { value } });

  it("offers its owner's proofs or a mistake, and no other reason", () => {
    openStolen();
    expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual([
      "Choose a reason",
      "The owner has shown it is their account",
      "It was a mistake",
    ]);
    expect(screen.queryByRole("checkbox")).not.toBeInTheDocument();
  });

  it("asks for two proofs before it spends the code, and says why a call isn't one", async () => {
    openStolen();
    choose("OWNER_CONFIRMED");
    expect(screen.getByRole("group", { name: /Choose at least two/ })).toHaveAccessibleDescription(
      /a code or a call to it proves nothing/,
    );
    fireEvent.click(proof(papers));
    await press("Unlock");
    expect(fieldErrors()).toEqual(["Choose at least two. With fewer, the account stays locked."]);
    expect(proof(/phone company/)).toHaveFocus();
    expect(api.buyGrant).not.toHaveBeenCalled();

    fireEvent.click(proof(/phone company/));
    fireEvent.click(proof(/a contact we had before/));
    fireEvent.click(proof(papers));
    expect(fieldErrors()).toEqual([]);
    await press("Unlock");
    expect(api.enforce.mock.calls[0][1]).toEqual({
      reasonCode: "OWNER_CONFIRMED",
      note,
      proofs: ["OPERATOR_CONFIRMED", "KNOWN_CONTACT"],
    });
  });

  it("sends no proofs with a mistake, even when some were ticked first", async () => {
    openStolen();
    choose("OWNER_CONFIRMED");
    fireEvent.click(proof(papers));
    choose("MISTAKE");
    await press("Unlock");
    expect(api.enforce.mock.calls[0][1]).toEqual({ reasonCode: "MISTAKE", note });
  });

  it("reads the page again when the account was locked for this since it was opened", async () => {
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "proofs-required" });
    open(unlockAfter(null), "Unlock this account");
    fireEvent.change(noteField(), { target: { value: note } });
    fireEvent.change(codeField(), { target: { value: "123456" } });
    choose("RESOLVED");
    await press("Unlock");
    expect(screen.getByText(/unlock it with two proofs of its owner/)).toBeVisible();
    await press("Reload");
    expect(onReload).toHaveBeenCalled();
  });
});

describe("EnforcementAction", () => {
  it("says what will happen before it asks for anything, and takes the keyboard", () => {
    open();
    expect(screen.getByRole("heading", { name: "Suspend this business" })).toHaveFocus();
    expect(screen.getByText(/Customers stop seeing the business/)).toBeVisible();
  });

  it("goes back to its button on Cancel, with nothing sent", async () => {
    open();
    await press("Cancel");
    expect(screen.getByRole("button", { name: "Suspend this business" })).toHaveFocus();
    expect(api.buyGrant).not.toHaveBeenCalled();
  });

  it("buys a grant with the code, spends it on the change, and says it is done", async () => {
    open();
    fill();
    await press("Suspend");
    expect(api.buyGrant).toHaveBeenCalledWith("123456");
    const [change, reason, sent] = api.enforce.mock.calls[0];
    expect(change).toEqual(suspend);
    expect(reason).toEqual({ reasonCode: "FRAUD", note: `  ${note} ` });
    expect(sent.grant).toBe("grant-1");
    expect(sent.idempotencyKey).not.toBe("");
    expect(onDone).toHaveBeenCalledWith(expect.stringContaining("The business is suspended."));
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
  });

  it.each([
    ["a reason", reasonField, "", "Choose a reason."],
    ["a note", noteField, " short ", "Say why, in at least 10 characters."],
    ["a whole code", codeField, "12a3", "Enter the 6 digits your authenticator app shows now."],
  ])(
    "asks for %s first, on its field, and spends no code",
    async (_what, field, typed, message) => {
      open();
      fill();
      fireEvent.change(field(), { target: { value: typed } });
      await press("Suspend");
      expect(field()).toHaveFocus();
      expect(field()).toHaveAttribute("aria-invalid", "true");
      expect(field()).toHaveAccessibleDescription(expect.stringContaining(message));
      expect(api.buyGrant).not.toHaveBeenCalled();
      expect(fieldErrors()).toEqual([message]);
      fill();
      expect(fieldErrors()).toEqual([]);
    },
  );

  it("offers only the reasons of what it does", () => {
    open(unlockAfter("FRAUD"), "Unlock this account");
    expect(screen.getAllByRole("option").map((option) => option.textContent)).toEqual([
      "Choose a reason",
      "The problem is solved",
      "It was a mistake",
      "Other",
    ]);
  });

  it.each([
    ["when it buys", api.buyGrant, "code-invalid" as const, /isn't right, or was used already/],
    ["when it spends", api.enforce, "code-again" as const, /ran out/],
  ])("empties a refused code and asks for the next, %s", async (_when, call, refusal, text) => {
    call.mockResolvedValueOnce({ status: "refused", refusal });
    open();
    fill();
    await press("Suspend");
    // At the box and red, as a code that wasn't typed (BUG-050); the focus on the box reads it.
    expect(fieldErrors()).toEqual([expect.stringMatching(text)]);
    expect(codeField()).toBeInvalid();
    expect(codeField()).toHaveAccessibleDescription(text);
    expect(screen.queryByRole("alert")).toBeNull();
    expect(codeField()).toHaveValue("");
    expect(codeField()).toHaveFocus();
    expect(noteField()).toHaveValue(`  ${note} `);
    fireEvent.change(codeField(), { target: { value: "654321" } });
    expect(fieldErrors()).toEqual([]);
    await press("Suspend");
    expect(api.buyGrant).toHaveBeenLastCalledWith("654321");
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("sends the same change, key and grant again when the answer was lost", async () => {
    // API-03: the change may be made and the code is spent, so a new one would only fail.
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    open();
    fill();
    await press("Suspend");
    expect(screen.getByRole("alert")).toHaveTextContent("We don't know if it was saved");
    expect(reasonField()).toBeDisabled();
    expect(
      screen.queryByRole("textbox", { name: "Code from your authenticator app" }),
    ).not.toBeInTheDocument();
    await press("Try again");
    expect(api.buyGrant).toHaveBeenCalledTimes(1);
    expect(api.enforce.mock.calls[1]).toEqual(api.enforce.mock.calls[0]);
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("reads the page again on Cancel after a lost answer, as the change may be made", async () => {
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    open();
    fill();
    await press("Suspend");
    await press("Cancel");
    expect(onReload).toHaveBeenCalledTimes(1);
  });

  it("offers a reload when someone else changed it first", async () => {
    api.enforce.mockResolvedValueOnce({ status: "refused", refusal: "changed" });
    open();
    fill();
    await press("Suspend");
    await press("Reload");
    expect(onReload).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    expect(codeField()).toHaveValue("");
  });

  it("neither spends the grant nor says anything once the page is left", async () => {
    let answer: (value: { status: "done"; value: string }) => void = () => {};
    api.buyGrant.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const { unmount } = open();
    fill();
    await press("Suspend");
    // It keeps the keyboard while it sends, and a second press sends nothing.
    const sending = screen.getByRole("button", { name: "Saving…" });
    expect(sending).toHaveAttribute("aria-disabled", "true");
    expect(sending).toBeEnabled();
    await press("Saving…");
    expect(api.buyGrant).toHaveBeenCalledTimes(1);
    unmount();
    await act(async () => answer({ status: "done", value: "grant-1" }));
    expect(api.enforce).not.toHaveBeenCalled();
    expect(onDone).not.toHaveBeenCalled();
  });

  it("doesn't answer for a page that was left while the change was sent", async () => {
    let answer: (value: { status: "done"; value: string }) => void = () => {};
    api.enforce.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const { unmount } = open();
    fill();
    await press("Suspend");
    unmount();
    await act(async () => answer({ status: "done", value: "SUSPENDED" }));
    expect(onDone).not.toHaveBeenCalled();
  });

  it("names the branch on its button among others", () => {
    render(
      <EnforcementAction
        change={{ kind: "branches", id: "branch-1", action: "suspend" }}
        subject="Koramangala shop"
        returnTo="/admin/businesses/business-1"
        onDone={onDone}
        onReload={onReload}
      />,
    );
    fireEvent.click(screen.getByRole("button", { name: "Suspend: Koramangala shop" }));
    expect(screen.getByRole("heading")).toHaveTextContent("Suspend this branch: Koramangala shop");
  });
});
