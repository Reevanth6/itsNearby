import { act, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import type { Claim, ClaimsOutcome, NewClaim } from "@/lib/claims-api";
import { aClaim } from "../claim-fixtures";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { RelationshipStep } from "./RelationshipStep";

// Every write names the signed-in person (security S-48).
const PERSON = expect.objectContaining({ userId: "user-1" });

// ST-053 slice f, step 3 (design §27.2, §28.3 U34, U44; API-40.18; AC-f1, AC-f2): how the person
// is related to the business, and the claim's create.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));
const router = vi.hoisted(() => ({ push: vi.fn<(path: string) => void>() }));
vi.mock("next/navigation", () => ({
  useRouter: () => router,
  usePathname: () => "/provider/onboarding",
}));
const api = vi.hoisted(() => ({
  createClaim: vi.fn<(claim: NewClaim, key: string) => Promise<ClaimsOutcome<Claim>>>(),
}));
vi.mock("@/lib/claims-api", () => api);
vi.mock("@/lib/provider-api", () => ({ saveLanguage: vi.fn(() => Promise.resolve(true)) }));

function signedIn(): Session {
  return {
    status: "signed-in",
    user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
  };
}

const onChange = vi.fn();

async function renderStep() {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <RelationshipStep
          business={{ businessId: "business-1", name: "Meera Tailors" }}
          onChange={onChange}
        />
      </ProviderLocaleProvider>,
    ),
  );
}

async function click(element: HTMLElement) {
  await act(async () => fireEvent.click(element));
}

const start = () => screen.getByRole("button", { name: "Start verification" });
const owner = () => screen.getByRole("radio", { name: "I own this business" });
const noteBox = () => screen.getByLabelText("Anything our team should know? (optional)");
const keyOfCall = (index: number) => api.createClaim.mock.calls[index][1];

beforeEach(() => {
  auth.session = signedIn();
  router.push.mockReset();
  onChange.mockReset();
  api.createClaim
    .mockReset()
    .mockResolvedValue({ status: "found", value: aClaim({ id: "claim/7" }) });
});

afterEach(() => {
  vi.restoreAllMocks();
});

describe("RelationshipStep", () => {
  it("names the business, and Change goes back", async () => {
    await renderStep();
    expect(screen.getByText("Claiming: Meera Tailors")).toBeVisible();
    await click(screen.getByRole("button", { name: "Change" }));
    expect(onChange).toHaveBeenCalled();
  });

  it("U44: asks for the relationship before sending, said with each choice", async () => {
    await renderStep();
    expect(owner()).not.toHaveAttribute("aria-describedby");
    await click(start());
    expect(api.createClaim).not.toHaveBeenCalled();
    expect(owner()).toHaveFocus();
    for (const choice of screen.getAllByRole("radio"))
      expect(choice).toHaveAccessibleDescription("Choose one.");
    await click(owner());
    expect(owner()).not.toHaveAttribute("aria-describedby");
    expect(screen.queryByText("Choose one.")).toBeNull();
  });

  it("AC-f1: starts the claim with the trimmed note and opens its page", async () => {
    await renderStep();
    await click(
      screen.getByRole("radio", { name: "I run it for the owner, with their permission" }),
    );
    expect(noteBox()).toHaveAttribute("maxLength", "1000");
    await act(async () => fireEvent.change(noteBox(), { target: { value: "  Since 2010 " } }));
    await click(start());
    expect(api.createClaim).toHaveBeenCalledWith(
      { businessId: "business-1", relationship: "AUTHORIZED_REPRESENTATIVE", note: "Since 2010" },
      expect.any(String),
      PERSON,
    );
    expect(router.push).toHaveBeenCalledWith("/provider/claims/claim%2F7");
  });

  it("sends a blank note as none", async () => {
    await renderStep();
    await click(owner());
    await act(async () => fireEvent.change(noteBox(), { target: { value: "   " } }));
    await click(start());
    expect(api.createClaim.mock.calls[0][0].note).toBeNull();
  });

  it.each<[string, string, boolean]>([
    ["claim_already_open", "You already have a claim for this business.", false],
    ["conflict", "You have 3 open claims. Withdraw one, or wait for a decision.", false],
    ["ownership_transfer_required", "This business already has a verified owner.", true],
  ])("U44, U59: a %s refusal says so in its own words", async (code, line, hasSupport) => {
    api.createClaim.mockResolvedValue({ status: "refused", code });
    await renderStep();
    await click(owner());
    await click(start());
    expect(screen.getByRole("alert")).toHaveTextContent(line);
    expect(screen.queryByRole("link", { name: "Contact support" }) !== null).toBe(hasSupport);
    // U59: a claim of the person's own is in the way, so the line leads to their claims.
    expect(screen.queryByRole("link", { name: "See your claims" })?.getAttribute("href")).toBe(
      hasSupport ? undefined : "/provider",
    );
    expect(router.push).not.toHaveBeenCalled();
  });

  it("says an unlisted refusal in general words, with no reload", async () => {
    api.createClaim.mockResolvedValue({ status: "refused", code: "invalid_state_transition" });
    await renderStep();
    await click(owner());
    await click(start());
    expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong. Try again.");
    expect(screen.queryByRole("button", { name: /Reload the latest/ })).toBeNull();
  });

  it("§27.3: a retry sends the same key; a changed claim sends a new one", async () => {
    api.createClaim.mockResolvedValue({ status: "unavailable" });
    await renderStep();
    await click(owner());
    await click(start());
    await click(start());
    expect(keyOfCall(1)).toBe(keyOfCall(0));
    await act(async () => fireEvent.change(noteBox(), { target: { value: "Since 2010" } }));
    await click(start());
    expect(keyOfCall(2)).not.toBe(keyOfCall(0));
  });

  it("is busy while it sends, then clears the last refusal on the next try", async () => {
    api.createClaim.mockResolvedValueOnce({ status: "offline" });
    await renderStep();
    await click(owner());
    await click(start());
    expect(screen.getByRole("alert")).toHaveTextContent("You're offline");
    let answer: (outcome: ClaimsOutcome<Claim>) => void = () => {};
    api.createClaim.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    await click(start());
    expect(screen.queryByRole("alert")).toBeNull();
    expect(start()).toBeDisabled();
    expect(start()).toHaveAttribute("aria-busy", "true");
    await act(async () => answer({ status: "found", value: aClaim() }));
    expect(router.push).toHaveBeenCalledWith("/provider/claims/claim-1");
  });

  it("§12: offline, it says so and the button waits", async () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    await renderStep();
    expect(screen.getByText("You're offline – changes can't be saved now.")).toBeVisible();
    expect(start()).toBeDisabled();
  });

  it("U51: Start verification with no choice focuses the first relationship", async () => {
    await renderStep();
    await click(start());
    expect(owner()).toHaveFocus();
    expect(owner()).toHaveAttribute("aria-invalid", "true");
  });

  it("sends one claim, even when the form is sent twice before the next render", async () => {
    api.createClaim.mockReturnValue(new Promise(() => {}));
    await renderStep();
    await click(owner());
    const form = start().closest("form") as HTMLFormElement;
    await act(async () => {
      fireEvent.submit(form);
      fireEvent.submit(form);
    });
    expect(api.createClaim).toHaveBeenCalledOnce();
  });
});
