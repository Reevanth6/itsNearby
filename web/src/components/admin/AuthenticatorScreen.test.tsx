import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import AuthenticatorPage from "@/app/(console)/admin/authenticator/page";
import type { Challenge, Session } from "@/lib/auth";
import type { CodeOutcome, EnrolOutcome } from "@/lib/staff-factor";

// ST-091 (UX-AD-01, DEC-040): staff type their authenticator code once per session, or set the app
// up with a one-time code from an admin and a WhatsApp code, then go back to the admin page.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
const stepUp = vi.hoisted(() => ({
  startStepUp: vi.fn<(purpose: string, locale: string, mobile?: string) => Promise<Challenge>>(),
  grantStepUp: vi.fn<(challengeId: string, code: string, purpose: string) => Promise<string>>(),
}));
vi.mock("@/lib/step-up", () => stepUp);
vi.mock("@/lib/auth", async (importOriginal) => ({
  ApiError: (await importOriginal<typeof import("@/lib/auth")>()).ApiError,
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const factor = vi.hoisted(() => ({
  verify: vi.fn<(code: string) => Promise<CodeOutcome>>(),
  confirm: vi.fn<(code: string) => Promise<CodeOutcome>>(),
  enrol: vi.fn<(enrolmentCode: string, stepUpToken: string) => Promise<EnrolOutcome>>(),
}));
vi.mock("@/lib/staff-factor", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/staff-factor")>()),
  ...factor,
}));

const navigation = vi.hoisted(() => ({
  replace: vi.fn(),
  params: new URLSearchParams("returnTo=/admin/zero-results"),
}));
vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: navigation.replace }),
  useSearchParams: () => navigation.params,
}));

const staff: Session = {
  status: "signed-in",
  user: { id: "user-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
};

async function renderPage(session: Session = staff) {
  auth.session = session;
  render(<AuthenticatorPage />);
  await act(async () => {});
}

async function typeCode(label: string, code: string, button: string) {
  fireEvent.change(screen.getByLabelText(label), { target: { value: code } });
  fireEvent.click(screen.getByRole("button", { name: button }));
  await act(async () => {});
}

beforeEach(() => {
  navigation.replace.mockReset();
  navigation.params = new URLSearchParams("returnTo=/admin/zero-results");
  Object.values(factor).forEach((mock) => mock.mockReset());
  Object.values(stepUp).forEach((mock) => mock.mockReset());
});

describe("the code prompt", () => {
  it("waits for the session, and asks a guest to sign in first", async () => {
    await renderPage({ status: "unknown", user: null });
    expect(screen.getByText("Loading…")).toBeVisible();

    await renderPage({ status: "guest", user: null });
    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fadmin%2Fauthenticator%3FreturnTo%3D%252Fadmin%252Fzero-results",
    );
  });

  it("goes back to the admin page once the code is right", async () => {
    factor.verify.mockResolvedValueOnce({ status: "verified" });
    await renderPage();

    await typeCode("Authenticator code", "12a3456", "Continue");

    expect(factor.verify).toHaveBeenCalledWith("123456");
    expect(navigation.replace).toHaveBeenCalledWith("/admin/zero-results");
  });

  it("goes to the console's home when the return path isn't an admin page", async () => {
    navigation.params = new URLSearchParams("returnTo=//evil.example");
    factor.verify.mockResolvedValueOnce({ status: "verified" });
    await renderPage();

    await typeCode("Authenticator code", "123456", "Continue");

    expect(navigation.replace).toHaveBeenCalledWith("/admin");
  });

  it("says why a code was refused, and clears the field", async () => {
    factor.verify.mockResolvedValueOnce({ status: "locked" });
    await renderPage();

    await typeCode("Authenticator code", "123456", "Continue");

    expect(screen.getByRole("alert")).toHaveTextContent("Too many wrong codes.");
    expect(screen.getByLabelText("Authenticator code")).toHaveValue("");
    expect(screen.getByLabelText("Authenticator code")).toHaveAttribute("aria-invalid", "true");
  });

  it("moves to the set-up when no app is set up, or when asked", async () => {
    factor.verify.mockResolvedValueOnce({ status: "not-enrolled" });
    await renderPage();
    await typeCode("Authenticator code", "123456", "Continue");
    expect(screen.getByRole("heading", { name: "Set up an authenticator app" })).toBeVisible();

    await renderPage();
    fireEvent.click(screen.getAllByRole("button", { name: "Set up an authenticator app" })[0]);
    expect(screen.getAllByRole("heading", { name: "Set up an authenticator app" })).toHaveLength(2);
  });

  it("keeps Continue off until six digits are typed", async () => {
    await renderPage();

    fireEvent.change(screen.getByLabelText("Authenticator code"), { target: { value: "12345" } });

    expect(screen.getByRole("button", { name: "Continue" })).toBeDisabled();
  });

  it("offers sign-in, and the way back, when the session ended while here", async () => {
    factor.verify.mockResolvedValueOnce({ status: "signed-out" });
    await renderPage();

    await typeCode("Authenticator code", "123456", "Continue");

    expect(screen.getByRole("link", { name: "Sign in" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fadmin%2Fauthenticator%3FreturnTo%3D%252Fadmin%252Fzero-results",
    );
  });
});
