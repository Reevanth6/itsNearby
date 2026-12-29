import { act, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import type { ClaimsOutcome, DuplicateCandidate } from "@/lib/claims-api";
import { fieldErrors } from "@/test/field-errors";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { FindStep, nationalPhone, type FindForm } from "./FindStep";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f, step 1 (design §27.2, §28.3 U31, U32; API-40.2; AC-f1): the name and phone,
// checked from the Search button, and the answer said where focus goes.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
vi.mock("next/navigation", () => ({ usePathname: () => "/provider/onboarding" }));
const api = vi.hoisted(() => ({
  checkDuplicates:
    vi.fn<(name: string, phone: string | null) => Promise<ClaimsOutcome<DuplicateCandidate[]>>>(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));

function signedIn(preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

const handlers = { onClaim: vi.fn(), onCreate: vi.fn() };

function Harness() {
  const [form, setForm] = useState<FindForm>({ name: "", phone: "" });
  return (
    <FindStep
      form={form}
      onChange={setForm}
      onClaim={handlers.onClaim}
      onCreate={handlers.onCreate}
    />
  );
}

async function renderStep() {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <Harness />
      </ProviderLocaleProvider>,
    ),
  );
}

const nameBox = () => screen.getByLabelText("Business name");
const phoneBox = () => screen.getByLabelText("Business phone (optional)");

async function fill(name: string, phone = "") {
  await act(async () => fireEvent.change(nameBox(), { target: { value: name } }));
  await act(async () => fireEvent.change(phoneBox(), { target: { value: phone } }));
}

async function search() {
  await act(async () => fireEvent.click(screen.getByRole("button", { name: "Search" })));
}

beforeEach(() => {
  auth.session = signedIn();
  api.checkDuplicates.mockReset().mockResolvedValue({ status: "found", value: [] });
  handlers.onClaim.mockReset();
  handlers.onCreate.mockReset();
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe("nationalPhone", () => {
  it.each([
    ["9845012345", "9845012345"],
    ["+91 98450 12345", "9845012345"],
    ["919845012345", "9845012345"],
    ["09845012345", "9845012345"],
    ["(984) 501-2345", "9845012345"],
  ])("API-40.2: reads %s as %s", (text, digits) => {
    expect(nationalPhone(text)).toBe(digits);
  });

  it.each(["0845012345", "98450", "98450123456", "+1 9845012345", "phone"])(
    "refuses %s",
    (text) => {
      expect(nationalPhone(text)).toBeNull();
    },
  );
});

describe("FindStep", () => {
  it("U32: checks nothing until Search, then says a short name is wrong", async () => {
    await renderStep();
    expect(nameBox()).toHaveAttribute("aria-invalid", "false");
    await fill(" M ");
    expect(nameBox()).toHaveAttribute("aria-invalid", "false");
    await search();
    expect(api.checkDuplicates).not.toHaveBeenCalled();
    expect(nameBox()).toHaveAttribute("aria-invalid", "true");
    expect(nameBox()).toHaveAccessibleDescription(
      "As it is written on your shop's board. Use at least 2 characters.",
    );
    await fill("Meera");
    expect(fieldErrors()).toEqual([]);
  });

  it("says a name over 120 characters is too long", async () => {
    await renderStep();
    await fill("M".repeat(121));
    await search();
    expect(nameBox()).toHaveAccessibleDescription(
      "As it is written on your shop's board. Use at most 120 characters.",
    );
    expect(api.checkDuplicates).not.toHaveBeenCalled();
  });

  it("says a phone that isn't Indian is wrong, and sends nothing", async () => {
    await renderStep();
    await fill("Meera Tailors", "12345");
    await search();
    expect(phoneBox()).toHaveAttribute("aria-invalid", "true");
    expect(phoneBox()).toHaveAccessibleDescription(
      "The number customers call, with or without +91. Enter a 10-digit Indian phone number.",
    );
    expect(nameBox()).toHaveAttribute("aria-invalid", "false");
    expect(api.checkDuplicates).not.toHaveBeenCalled();
  });

  it("API-40.2: sends the trimmed name and the 10 digits, and says none were found", async () => {
    await renderStep();
    await fill("  Meera Tailors ", "+91 98450 12345");
    await search();
    expect(api.checkDuplicates).toHaveBeenCalledWith("Meera Tailors", "9845012345", PERSON);
    expect(phoneBox()).toHaveAttribute("aria-invalid", "false");
    const status = screen.getByRole("status");
    expect(status).toHaveTextContent("We didn't find your business. You can add it now.");
    expect(status).toHaveFocus();
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Add your business" })),
    );
    expect(handlers.onCreate).toHaveBeenCalledWith(false);
  });

  it("U31: lists candidates; a claimable one is claimed, another points at support", async () => {
    api.checkDuplicates.mockResolvedValue({
      status: "found",
      value: [
        { businessId: "b-1", name: "Lakshmi Stores", claimable: true },
        { businessId: "b-2", name: "Lakshmi Traders", claimable: false },
      ],
    });
    await renderStep();
    await fill("Lakshmi");
    await search();
    expect(screen.getByRole("status")).toHaveTextContent("Is it one of these?");
    expect(screen.getAllByRole("button", { name: /^Claim / })).toHaveLength(1);
    expect(screen.getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "Claim Lakshmi Stores" })),
    );
    expect(handlers.onClaim).toHaveBeenCalledWith({ businessId: "b-1", name: "Lakshmi Stores" });
    await act(async () =>
      fireEvent.click(screen.getByRole("button", { name: "None of these – create new" })),
    );
    expect(handlers.onCreate).toHaveBeenCalledWith(true);
  });

  it("is busy while it searches, and can't search twice", async () => {
    let answer: (outcome: ClaimsOutcome<DuplicateCandidate[]>) => void = () => {};
    api.checkDuplicates.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await renderStep();
    await fill("Meera");
    await search();
    const button = screen.getByRole("button", { name: "Search" });
    expect(button).toBeDisabled();
    expect(button).toHaveAttribute("aria-busy", "true");
    await act(async () => answer({ status: "found", value: [] }));
    expect(button).toBeEnabled();
  });

  it.each<[number | null, string]>([
    [90, "Too many searches. Try again in 2 minutes."],
    [null, "Too many searches. Try again later."],
  ])("U32: a 429 after %s seconds says so in words", async (retryAfterSeconds, line) => {
    api.checkDuplicates.mockResolvedValue({ status: "rate-limited", retryAfterSeconds });
    await renderStep();
    await fill("Meera");
    await search();
    expect(screen.getByRole("alert")).toHaveTextContent(line);
  });

  it("says another refusal as every step says it, leaving the typing", async () => {
    api.checkDuplicates.mockResolvedValue({ status: "offline" });
    await renderStep();
    await fill("Meera");
    await search();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "You're offline – changes can't be saved now.",
    );
    expect(nameBox()).toHaveValue("Meera");
  });

  it("§12: offline, it says so and the button waits", async () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    await renderStep();
    expect(screen.getByText("You're offline – changes can't be saved now.")).toBeVisible();
    expect(screen.getByRole("button", { name: "Search" })).toBeDisabled();
  });

  it("U51: a refused Search focuses the first field in error, then the next one", async () => {
    await renderStep();
    await fill("M", "12");
    await search();
    expect(nameBox()).toHaveFocus();
    await fill("Meera Tailors", "12");
    await search();
    expect(phoneBox()).toHaveFocus();
  });

  it("searches once, even when the form is sent twice before the next render", async () => {
    api.checkDuplicates.mockReturnValue(new Promise(() => {}));
    await renderStep();
    await fill("Meera Tailors");
    const form = nameBox().closest("form") as HTMLFormElement;
    await act(async () => {
      fireEvent.submit(form);
      fireEvent.submit(form);
    });
    expect(api.checkDuplicates).toHaveBeenCalledOnce();
  });
});
