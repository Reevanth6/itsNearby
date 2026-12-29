import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useEffect } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ApiError, type CallGuard } from "@/lib/auth";
import { t } from "@/lib/i18n";
import { consentsGiven, notingMissingConsents } from "@/lib/missing-consents";
import { closeDialogs, consents, openDialogs, refuse, signedIn } from "@/test/consents";
import { fieldErrors } from "@/test/field-errors";
import { ConsentsSheetHost } from "./ConsentsSheetHost";

// BUG-038 (ID-02.0, DEC-006, LEG-04): new Terms came while an owner or a member of staff was signed
// in. The API refuses their calls, and the page asks them to accept, over what they were doing.

const auth = vi.hoisted(() => ({
  useSession: vi.fn(),
  getWithSession: vi.fn(),
  sendWithSession: vi.fn(),
}));
vi.mock("@/lib/auth", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/auth")>()),
  ...auth,
}));

const pageRead = vi.fn();
function Page() {
  useEffect(() => pageRead(), []);
  return <input aria-label="Description" defaultValue="" />;
}

const sheet = () => screen.queryByRole("dialog", { name: "Accept our terms to continue" });
const terms = () => screen.getByRole("checkbox", { name: /Terms of Use.*Privacy Notice/ });
const adult = () => screen.getByRole("checkbox", { name: "I am 18 or older" });
const goOn = () => act(async () => void fireEvent.click(screen.getByText("Continue")));
const sentGuard = () => auth.getWithSession.mock.calls[0][1] as CallGuard;

function openPage() {
  render(
    <ConsentsSheetHost locale="en">
      <Page />
    </ConsentsSheetHost>,
  );
}

async function accept() {
  fireEvent.click(terms());
  fireEvent.click(adult());
  await goOn();
}

beforeEach(() => {
  openDialogs();
  act(consentsGiven); // nothing is left of the test before
  pageRead.mockReset();
  auth.useSession.mockReset().mockReturnValue(signedIn("u1"));
  auth.getWithSession.mockReset().mockImplementation(async () => consents("TERMS"));
  auth.sendWithSession.mockReset().mockResolvedValue(new Response("{}"));
});
afterEach(() => {
  cleanup();
  closeDialogs();
});

describe("when the API asks for the consents", () => {
  it("asks once they are missing, records them, and the page reads again", async () => {
    openPage();
    expect(sheet()).toBeNull();

    await refuse("u1", true);
    expect(sheet()).toBeVisible();
    // Nothing is ticked for the person (security ST-043 S-3), and each document can be read first.
    expect(terms()).not.toBeChecked();
    expect(adult()).not.toBeChecked();
    expect(screen.getByRole("link", { name: "Terms of Use" })).toHaveAttribute(
      "href",
      "/en/legal/terms",
    );
    await accept();

    expect(auth.sendWithSession.mock.calls[0].slice(0, 3)).toEqual([
      "/v1/me/consents",
      "PUT",
      { consents: [{ type: "TERMS", granted: true, policyVersion: "2027-01" }] },
    ]);
    expect(sheet()).toBeNull();
    expect(pageRead).toHaveBeenCalledTimes(2);
  });

  it("keeps what was typed when a save was refused", async () => {
    openPage();
    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "Fans, wires" } });
    await refuse("u1", false);

    await accept();

    expect(sheet()).toBeNull();
    expect(screen.getByLabelText("Description")).toHaveValue("Fans, wires");
    expect(pageRead).toHaveBeenCalledOnce();
  });

  it("reads again when a read was refused and then a save", async () => {
    openPage();
    await refuse("u1", true);
    await refuse("u1", false);

    await accept();

    expect(pageRead).toHaveBeenCalledTimes(2);
  });

  it("doesn't read again for a read that someone before them was refused", async () => {
    openPage();
    await refuse("u0", true);
    await refuse("u1", false);

    await accept();

    expect(pageRead).toHaveBeenCalledOnce();
  });

  it("asks nothing for another refusal, or for someone else's", async () => {
    openPage();

    await refuse("u1", true, "forbidden");
    expect(sheet()).toBeNull();
    await refuse("u2", true);
    expect(sheet()).toBeNull();
  });

  // A page makes several calls at once, and on a slow network their refusals come one by one.
  it.each([
    ["given", accept, 2],
    ["put off", async () => void fireEvent.click(screen.getByRole("button", { name: "Close" })), 1],
  ])(
    "doesn't ask again for a refusal on its way when they were %s",
    async (_how, answer, reads) => {
      openPage();
      await refuse("u1", true);
      let refuseLate: (error: ApiError) => void = () => undefined;
      const late = notingMissingConsents(
        "u1",
        true,
        () => new Promise((_resolve, reject) => (refuseLate = reject)),
      ).catch(() => undefined);
      await answer();

      await act(async () => {
        refuseLate(new ApiError(403, "consent_required", null));
        await late;
      });

      expect(sheet()).toBeNull();
      expect(pageRead).toHaveBeenCalledTimes(reads);
    },
  );

  it("can be put off, and comes back with the next refused call", async () => {
    openPage();
    await refuse("u1", true);

    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(sheet()).toBeNull();
    expect(pageRead).toHaveBeenCalledOnce();

    fireEvent.change(screen.getByLabelText("Description"), { target: { value: "Fans" } });
    await refuse("u1", false);
    await accept();
    expect(screen.getByLabelText("Description")).toHaveValue("Fans");
  });
});

describe("the step", () => {
  beforeEach(async () => {
    openPage();
    await refuse("u1", true);
  });

  it("needs the terms accepted, and says so at the box", async () => {
    fireEvent.click(adult());

    await goOn();

    expect(fieldErrors()).toEqual([t("en", "signin.consent.legalRequired")]);
    expect(terms()).toBeInvalid();
    expect(terms()).toHaveAccessibleDescription(/Accept the Terms of Use/);
    expect(auth.getWithSession).not.toHaveBeenCalled();
  });

  it("lets someone under 18 go on as a guest does (LEG-02)", async () => {
    fireEvent.click(terms());

    await goOn();

    expect(screen.getByRole("status")).toHaveTextContent("You need to be 18 or older");
    expect(screen.getByRole("link", { name: "Continue browsing" })).toHaveAttribute("href", "/en");
    expect(auth.getWithSession).not.toHaveBeenCalled();
    fireEvent.click(adult());
    await goOn();
    expect(sheet()).toBeNull();
  });

  it("says one thing at a time", async () => {
    auth.sendWithSession.mockRejectedValue(new Error("a bug"));
    await goOn();
    expect(fieldErrors()).toEqual([t("en", "signin.consent.legalRequired")]);

    fireEvent.click(terms());
    expect(fieldErrors()).toEqual([]);
    await goOn();
    expect(screen.queryByRole("alert")).toBeNull();
    expect(screen.getByRole("status")).toHaveTextContent("You need to be 18 or older");

    fireEvent.click(adult());
    await goOn();
    expect(screen.queryByRole("status")).toBeNull();
    expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong");
    expect(terms()).toBeValid();
  });

  it.each([
    [new ApiError(0, "network", null), /Check your connection/],
    [new ApiError(500, "internal", null), "Something went wrong. Try again."],
    [new Error("a bug"), "Something went wrong. Try again."],
  ])("says why they couldn't be recorded, and tries again (%s)", async (error, words) => {
    auth.sendWithSession.mockRejectedValueOnce(error);

    await accept();
    expect(screen.getByRole("alert")).toHaveTextContent(words);
    expect(pageRead).toHaveBeenCalledOnce();

    await goOn();
    expect(sheet()).toBeNull();
  });

  it("records for the person who was asked alone, and once", async () => {
    auth.sendWithSession.mockReturnValue(new Promise(() => undefined));

    await accept();

    expect(screen.getByRole("button", { name: "Continue" })).toBeDisabled();
    expect(sentGuard().userId).toBe("u1");
    expect(sentGuard().signal.aborted).toBe(false);
    // Closed on the way: nothing more is sent (CallGuard).
    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(sentGuard().signal.aborted).toBe(true);
  });
});
