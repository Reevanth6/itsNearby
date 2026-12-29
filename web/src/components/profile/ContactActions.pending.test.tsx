import { act, render, screen, waitFor } from "@testing-library/react";
import { StrictMode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import { rememberChosenAction } from "@/lib/chosen-action";
import type { PublicBranch } from "@/lib/profile-api";
import { branchId, storefront } from "@/test/profile";
import { ContactActions, type ContactActionsProps } from "./ContactActions";

// ST-042 (design §4, §8): the action chosen before sign-in, run on return. Security scan
// 2026-12-26: only for a tap made in this tab. The other contact-action tests are in
// ContactActions.test.tsx.
const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as Session,
  listeners: new Set<() => void>(),
  getWithSession: vi.fn<(path: string) => Promise<Response>>(),
}));
vi.mock("@/lib/auth", async () => {
  const { useSyncExternalStore } = await import("react");
  return {
    getWithSession: auth.getWithSession,
    useSession: () =>
      useSyncExternalStore(
        (listener) => {
          auth.listeners.add(listener);
          return () => auth.listeners.delete(listener);
        },
        () => auth.session,
      ),
  };
});
const sendContactClick = vi.hoisted(() => vi.fn());
vi.mock("@/lib/contact-click", () => ({ sendContactClick }));
const openExternal = vi.hoisted(() => vi.fn());
const openWithoutReferrer = vi.hoisted(() => vi.fn());
vi.mock("@/lib/navigate", () => ({ openExternal, openWithoutReferrer }));

const profilePath = `/en/b/sharma-hardware-${branchId}`;
const user = { id: "u-1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" };

function setSession(session: Session) {
  act(() => {
    auth.session = session;
    auth.listeners.forEach((listener) => listener());
  });
}

const signedIn: Session = { status: "signed-in", user };
const guest: Session = { status: "guest", user: null };

function signedInAnswer(overrides: Partial<PublicBranch> = {}): Response {
  return new Response(
    JSON.stringify(
      storefront({
        contactAccess: "AVAILABLE",
        contacts: [
          { kind: "PHONE", value: "+919876543210", isPrimary: true },
          { kind: "WHATSAPP", value: "+919876543211", isPrimary: false },
        ],
        ...overrides,
      }),
    ),
    { status: 200 },
  );
}

function renderActions(props: Partial<ContactActionsProps> = {}, strict = false) {
  const element = (
    <ContactActions
      locale="en"
      branchId={branchId}
      name="Sharma Hardware"
      returnPath={profilePath}
      locationType="STOREFRONT"
      isPermanentlyClosed={false}
      hasPhone
      pendingAction={null}
      {...props}
    />
  );
  return render(strict ? <StrictMode>{element}</StrictMode> : element);
}

beforeEach(() => {
  auth.session = { status: "unknown", user: null };
  auth.getWithSession.mockReset().mockImplementation(async () => signedInAnswer());
  window.history.replaceState(null, "", profilePath);
  sessionStorage.clear();
});

afterEach(() => {
  auth.listeners.clear();
});

describe("the action chosen before sign-in (design §4, §8)", () => {
  it.each([
    ["call", "tel:+919876543210", "CALL"],
    [
      "directions",
      "https://www.google.com/maps/dir/?api=1&destination=12.9254,77.5936",
      "DIRECTIONS",
    ],
  ] as const)(
    "runs %s once, counted, and takes it out of the URL, under strict mode",
    async (action, target, kind) => {
      window.history.replaceState({ kept: true }, "", `${profilePath}?action=${action}&x=1`);
      rememberChosenAction(`${profilePath}?action=${action}`);
      auth.session = signedIn;
      renderActions({ pendingAction: action }, true);

      // The link can show before React flushes the effect that runs the action.
      await waitFor(() => expect(openExternal).toHaveBeenCalledTimes(1));
      await act(async () => {});

      expect(openExternal).toHaveBeenCalledTimes(1);
      expect(openExternal).toHaveBeenCalledWith(target);
      expect(sendContactClick).toHaveBeenCalledTimes(1);
      expect(sendContactClick).toHaveBeenCalledWith(branchId, kind);
      expect(window.location.pathname + window.location.search).toBe(`${profilePath}?x=1`);
      expect(window.history.state).toEqual({ kept: true });
    },
  );

  describe("the website (ST-121 design §8)", () => {
    const asked = `${profilePath}?action=website`;
    const website = "https://sharma.example.in/";

    async function returnWith(answer: Partial<PublicBranch>, props: Partial<ContactActionsProps>) {
      openWithoutReferrer.mockClear();
      sendContactClick.mockClear();
      window.history.replaceState(null, "", asked);
      rememberChosenAction(asked);
      auth.session = signedIn;
      auth.getWithSession.mockImplementation(async () => signedInAnswer(answer));
      renderActions({ pendingAction: "website", ...props }, true);
      await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
      await waitFor(() => expect(window.location.search).toBe(""));
      await act(async () => {});
    }

    it("opens once in this tab without a referrer, uncounted, under strict mode", async () => {
      await returnWith({ website }, { hasWebsite: true });

      expect(openWithoutReferrer).toHaveBeenCalledExactlyOnceWith(website);
      expect(sendContactClick).not.toHaveBeenCalled();
      expect(screen.getByRole("link", { name: "Website Sharma Hardware" })).toBeVisible();
    });

    it("says so when the website has gone since", async () => {
      await returnWith({}, { hasWebsite: true });

      expect(openWithoutReferrer).not.toHaveBeenCalled();
      expect(screen.getByText("This business has no website here any more")).toBeVisible();
    });

    it("opens nothing on an item's page, whose bar has no website", async () => {
      await returnWith({ website }, {});

      expect(openWithoutReferrer).not.toHaveBeenCalled();
    });
  });

  it("reads and runs nothing for a permanently closed branch (SCR-MC-07, DEC-034)", async () => {
    window.history.replaceState(null, "", `${profilePath}?action=call`);
    auth.session = signedIn;
    renderActions({ pendingAction: "call", isPermanentlyClosed: true });

    await act(async () => {});
    expect(auth.getWithSession).not.toHaveBeenCalled();
    expect(openExternal).not.toHaveBeenCalled();
    expect(sendContactClick).not.toHaveBeenCalled();
    expect(screen.queryByRole("group")).not.toBeInTheDocument();
  });

  it.each(["call", "directions", "website"] as const)(
    "runs no %s for an address alone: nobody in this tab tapped it (security scan 2026-12-26)",
    async (action) => {
      window.history.replaceState(null, "", `${profilePath}?action=${action}`);
      auth.session = signedIn;
      auth.getWithSession.mockResolvedValue(
        signedInAnswer({ website: "https://sharma.example.in/" }),
      );
      openWithoutReferrer.mockClear();
      renderActions({ pendingAction: action, hasWebsite: true });

      await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
      await waitFor(() => expect(window.location.search).toBe(""));
      await act(async () => {});
      expect(openExternal).not.toHaveBeenCalled();
      expect(openWithoutReferrer).not.toHaveBeenCalled();
      expect(sendContactClick).not.toHaveBeenCalled();
    },
  );

  it("runs nothing for a tap on another action or another profile", async () => {
    const otherProfile = profilePath.replace(branchId, "0193b000-0000-7000-8000-0000000000ff");
    auth.session = signedIn;
    for (const tapped of [`${profilePath}?action=directions`, `${otherProfile}?action=call`]) {
      window.history.replaceState(null, "", `${profilePath}?action=call`);
      rememberChosenAction(tapped);
      const { unmount } = renderActions({ pendingAction: "call" });
      await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
      await waitFor(() => expect(window.location.search).toBe(""));
      await act(async () => {});
      unmount();
    }
    expect(openExternal).not.toHaveBeenCalled();
    expect(sendContactClick).not.toHaveBeenCalled();
  });

  it("doesn't run the action again when the contacts are read again", async () => {
    window.history.replaceState(null, "", `${profilePath}?action=call`);
    rememberChosenAction(`${profilePath}?action=call`);
    auth.session = signedIn;
    renderActions({ pendingAction: "call" });
    await screen.findByRole("link", { name: /^Call Sharma Hardware/ });

    await waitFor(() => expect(openExternal).toHaveBeenCalledTimes(1));
    setSession({ status: "signed-in", user: { ...user, id: "u-2" } });
    await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
    await act(async () => {});

    expect(auth.getWithSession).toHaveBeenCalledTimes(2);
    expect(openExternal).toHaveBeenCalledTimes(1);
    expect(sendContactClick).toHaveBeenCalledTimes(1);
  });

  it("says there is no phone instead of calling nothing (UX review §13)", async () => {
    window.history.replaceState(null, "", `${profilePath}?action=call`);
    rememberChosenAction(`${profilePath}?action=call`);
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValue(signedInAnswer({ contacts: [] }));
    renderActions({ pendingAction: "call" });

    expect(
      await screen.findByText("This business hasn't shared a phone number"),
    ).toBeInTheDocument();
    await waitFor(() => expect(window.location.search).toBe(""));
    expect(openExternal).not.toHaveBeenCalled();
    expect(sendContactClick).not.toHaveBeenCalled();
  });

  it("waits for the contacts and doesn't run for a guest", async () => {
    auth.session = guest;
    renderActions({ pendingAction: "directions" });

    await act(async () => {});
    expect(openExternal).not.toHaveBeenCalled();
    expect(window.location.search).toBe("");
  });
});
