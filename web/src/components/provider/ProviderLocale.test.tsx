import { act, cleanup, fireEvent, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { closeDialogs, openDialogs, refuse } from "@/test/consents";
import { browserLocale, ProviderLocaleProvider, useProviderLocale } from "./ProviderLocale";

// ST-053 slice b (§20 U1, UX-I18N-01): the provider pages' language, and no English before it is
// known.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
}));

const api = vi.hoisted(() => ({ saveLanguage: vi.fn<(locale: string) => Promise<boolean>>() }));
vi.mock("@/lib/provider-api", () => api);

function signedIn(id: string, preferredLocale: string): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

/** Shows what the provider gives, and switches to the other language. */
function Probe() {
  const { locale, isUnsaved, choose } = useProviderLocale();
  return (
    <>
      <p data-testid="locale">{locale}</p>
      {isUnsaved && <p data-testid="unsaved" />}
      <button type="button" onClick={() => choose(locale === "en" ? "kn" : "en")}>
        switch
      </button>
    </>
  );
}

const tree = () => (
  <ProviderLocaleProvider>
    <Probe />
  </ProviderLocaleProvider>
);

function locale(): string | null {
  return screen.queryByTestId("locale")?.textContent ?? null;
}

let languages: string[];

beforeEach(() => {
  auth.session = { status: "unknown", user: null };
  auth.restoreSession.mockClear();
  api.saveLanguage.mockReset().mockResolvedValue(true);
  languages = ["en-GB"];
  vi.spyOn(navigator, "languages", "get").mockImplementation(() => languages);
});

afterEach(() => {
  document.documentElement.lang = "en";
});

describe("ProviderLocaleProvider", () => {
  it("shows a wordless skeleton until the session is known, and restores it", () => {
    const { container } = render(tree());
    expect(auth.restoreSession).toHaveBeenCalledOnce();
    expect(screen.getByRole("main")).toHaveAttribute("aria-busy", "true");
    expect(container.querySelector(".provider-skeleton")).not.toBeNull();
    expect(container.textContent).toBe("");
    expect(locale()).toBeNull();
  });

  it("U1: a signed-in Kannada user's first words are Kannada, and <html lang> follows", () => {
    auth.session = signedIn("user-1", "kn");
    const { unmount } = render(tree());
    expect(locale()).toBe("kn");
    expect(document.documentElement.lang).toBe("kn");
    unmount();
    expect(document.documentElement.lang).toBe("en");
  });

  it("falls back to the browser's language for an account language it doesn't know", () => {
    languages = ["kn-IN"];
    auth.session = signedIn("user-1", "fr");
    render(tree());
    expect(locale()).toBe("kn");
  });

  it("uses the browser's language for a guest", () => {
    languages = ["fr-FR", "kn-IN", "en"];
    auth.session = { status: "guest", user: null };
    render(tree());
    expect(locale()).toBe("kn");
  });

  it("switches a guest without saving anything", () => {
    auth.session = { status: "guest", user: null };
    render(tree());
    fireEvent.click(screen.getByRole("button", { name: "switch" }));
    expect(locale()).toBe("kn");
    expect(document.documentElement.lang).toBe("kn");
    expect(api.saveLanguage).not.toHaveBeenCalled();
  });

  it("saves a signed-in switch to the account, and says when it couldn't", async () => {
    auth.session = signedIn("user-1", "en");
    render(tree());
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "switch" })));
    expect(api.saveLanguage).toHaveBeenLastCalledWith("kn");
    expect(locale()).toBe("kn");
    expect(screen.queryByTestId("unsaved")).toBeNull();

    api.saveLanguage.mockResolvedValue(false);
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "switch" })));
    expect(locale()).toBe("en");
    expect(screen.getByTestId("unsaved")).toBeInTheDocument();
  });

  it("drops a late save after another sign-in, which starts from its own language", async () => {
    let answer: (isSaved: boolean) => void = () => {};
    api.saveLanguage.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    auth.session = signedIn("user-1", "en");
    const { rerender } = render(tree());
    fireEvent.click(screen.getByRole("button", { name: "switch" }));
    expect(locale()).toBe("kn");

    auth.session = signedIn("user-2", "en");
    rerender(tree());
    await act(async () => answer(false));
    expect(locale()).toBe("en");
    expect(screen.queryByTestId("unsaved")).toBeNull();
  });

  it("asks for missing consents over every provider page (BUG-038)", async () => {
    openDialogs();
    auth.session = signedIn("user-1", "en");
    render(tree());

    await refuse("user-1", true);

    expect(screen.getByRole("dialog", { name: "Accept our terms to continue" })).toBeVisible();
    cleanup();
    closeDialogs();
  });

  it("refuses to be read outside the provider", () => {
    vi.spyOn(console, "error").mockImplementation(() => {});
    expect(() => render(<Probe />)).toThrow("useProviderLocale outside ProviderLocaleProvider");
  });
});

describe("browserLocale", () => {
  it.each([
    [["kn"], "kn"],
    [["EN-us", "kn"], "en"],
    [["ta-IN", "hi"], "en"],
    [[], "en"],
  ])("reads %j as %s", (list, expected) => {
    expect(browserLocale(list)).toBe(expected);
  });
});
