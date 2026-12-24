import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import type { ClaimsRefusal } from "@/lib/claims-api";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { ClaimsRefusalLine, type CodeLine } from "./ClaimsRefusalLine";

// ST-053 slice f (design §12, §27.3, UX U31, U44): why a claim action did nothing, a line per
// refusal, what was typed left in the form.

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

const onReload = vi.fn();

async function renderLine(refusal: ClaimsRefusal | null, codes?: Record<string, CodeLine>) {
  return act(async () =>
    render(
      <ProviderLocaleProvider>
        <ClaimsRefusalLine refusal={refusal} codes={codes} onReload={onReload} />
      </ProviderLocaleProvider>,
    ),
  );
}

beforeEach(() => onReload.mockReset());

describe("ClaimsRefusalLine", () => {
  it("says nothing when nothing was refused", async () => {
    const { container } = await renderLine(null);
    expect(container).toBeEmptyDOMElement();
  });

  it("ST-064: says that this kind of business can't be listed yet, with support", async () => {
    const closed = { field: "categoryIds", code: "category_closed" };
    await renderLine({ status: "invalid", fields: [closed] });
    expect(screen.getByRole("alert")).toHaveTextContent("We can't list this kind of business yet.");
    expect(screen.getByRole("link", { name: "Contact support" })).toBeVisible();
  });

  it("U31: a listed code says its line, with support only when it asks for it", async () => {
    const codes = {
      first: { key: "wp.claim.evidence.removeSeen" },
      second: { key: "wp.claim.changed", withSupport: true },
      third: { key: "wp.claim.alreadyOpen", withClaims: true },
    } as const;
    await renderLine({ status: "refused", code: "first" }, codes);
    expect(screen.getByRole("alert")).toHaveTextContent("our team has already seen it");
    expect(screen.queryByRole("link", { name: "Contact support" })).toBeNull();
    await renderLine({ status: "refused", code: "second" }, codes);
    expect(screen.getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
    expect(screen.queryByRole("link", { name: "See your claims" })).toBeNull();
    // U59: a line about the person's own claims leads to them.
    await renderLine({ status: "refused", code: "third" }, codes);
    expect(screen.getByRole("link", { name: "See your claims" })).toHaveAttribute(
      "href",
      "/provider",
    );
  });

  it("§27.3: any other code means the claim changed, and offers to reload it", async () => {
    await renderLine({ status: "refused", code: "invalid_state_transition" });
    expect(screen.getByRole("alert")).toHaveTextContent(
      "This claim has changed. Reload to see the latest.",
    );
    fireEvent.click(screen.getByRole("button", { name: /Reload the latest/ }));
    expect(onReload).toHaveBeenCalledOnce();
  });

  it("before a claim exists, any other code is the general line, with no reload", async () => {
    await act(async () =>
      render(
        <ProviderLocaleProvider>
          <ClaimsRefusalLine refusal={{ status: "refused", code: "something_new" }} />
        </ProviderLocaleProvider>,
      ),
    );
    expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong. Try again.");
    expect(screen.queryByRole("button")).toBeNull();
  });

  it("leaves the form's own field errors to it, and says any other or unnamed one", async () => {
    const note = { field: "note", code: "too_long" };
    const ids = { field: "evidenceIds", code: "invalid" };
    const { container } = await act(async () =>
      render(
        <ProviderLocaleProvider>
          <ClaimsRefusalLine
            refusal={{ status: "invalid", fields: [note] }}
            formFields={["note"]}
          />
        </ProviderLocaleProvider>,
      ),
    );
    expect(container).toBeEmptyDOMElement();
    for (const fields of [[note, ids], [ids], []]) {
      const { unmount } = await renderLine({ status: "invalid", fields });
      expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong. Try again.");
      unmount();
    }
  });

  it("asks a signed-out person to sign in and come back to this page", async () => {
    await renderLine({ status: "signed-out" });
    expect(screen.getByRole("alert")).toHaveTextContent("You were signed out.");
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      "/en/signin?returnTo=%2Fprovider%2Fclaims%2Fclaim-1",
    );
  });

  it.each<[ClaimsRefusal, string]>([
    [{ status: "not-found" }, "We can't find this page, or you don't have access to it."],
    [{ status: "rate-limited", retryAfterSeconds: null }, "Too many changes. Try again later."],
    [
      { status: "rate-limited", retryAfterSeconds: 90 },
      "Too many changes. Try again in 2 minutes.",
    ],
    [{ status: "offline" }, "You're offline – changes can't be saved now."],
    [
      { status: "unavailable" },
      `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
    ],
    [
      { status: "too-large" },
      `We couldn't reach ${BRAND_NAME}. Check your connection and try again.`,
    ],
  ])("says %o as its line", async (refusal, line) => {
    await renderLine(refusal);
    expect(screen.getByRole("alert")).toHaveTextContent(line);
  });
});
