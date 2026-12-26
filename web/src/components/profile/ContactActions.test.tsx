import { act, fireEvent, render, screen, waitFor, within } from "@testing-library/react";
import { StrictMode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { Session } from "@/lib/auth";
import type { PublicBranch } from "@/lib/profile-api";
import { branchId, serviceArea, storefront } from "@/test/profile";
import { ContactActions, type ContactActionsProps } from "./ContactActions";

// ST-042 (design §4, ADR-12, ID-01.1, DEC-033, ENG-04; security review S-1, S-3, S-5; UX review
// §13).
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
vi.mock("@/lib/navigate", () => ({ openExternal }));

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
});

afterEach(() => {
  auth.listeners.clear();
});

describe("contact actions for guests (ADR-12, ID-01.1)", () => {
  it("shows nothing until the session is known", () => {
    renderActions();

    expect(screen.queryAllByRole("link")).toHaveLength(0);
    expect(screen.getByRole("group", { name: "Contact Sharma Hardware" })).toBeInTheDocument();
  });

  it("asks nobody to sign in for a number the business doesn't have (BUG-035)", () => {
    auth.session = guest;
    renderActions({ hasPhone: false });

    const actions = within(screen.getByRole("group", { name: "Contact Sharma Hardware" }));
    expect(actions.getAllByRole("link").map((link) => link.textContent)).toEqual([
      "Directions Sharma Hardware, sign in first",
    ]);
  });

  it("shows no bar when there is neither a number nor a place with a door (BUG-035)", () => {
    auth.session = guest;
    renderActions({ hasPhone: false, locationType: "SERVICE_AREA_ONLY" });

    expect(screen.queryByRole("group")).toBeNull();
    expect(screen.queryAllByRole("link")).toHaveLength(0);
  });

  it("offers sign-in that comes back with the action, and reads no contacts", () => {
    auth.session = guest;
    renderActions();

    expect(screen.getByRole("link", { name: "Sign in to call Sharma Hardware" })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent(`${profilePath}?action=call`)}`,
    );
    expect(
      screen.getByRole("link", { name: "Directions Sharma Hardware, sign in first" }),
    ).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent(`${profilePath}?action=directions`)}`,
    );
    expect(auth.getWithSession).not.toHaveBeenCalled();
    expect(screen.queryByText(/98765/)).not.toBeInTheDocument();
  });

  it("offers no Directions to a service area, even behind sign-in (UX review §13)", () => {
    auth.session = guest;
    renderActions({ locationType: "SERVICE_AREA_ONLY", locale: "kn" });

    expect(screen.getByRole("link", { name: /ಕರೆ ಮಾಡಲು ಸೈನ್ ಇನ್ ಮಾಡಿ/ })).toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /ದಾರಿ/ })).not.toBeInTheDocument();
  });

  it("shows nothing for a permanently closed business (SCR-MC-07)", () => {
    auth.session = guest;
    const { container } = renderActions({ isPermanentlyClosed: true });

    expect(container).toBeEmptyDOMElement();
  });
});

describe("contact actions for signed-in users (DEC-033)", () => {
  it("reads contacts in the browser: Call, the number, WhatsApp, Directions", async () => {
    auth.session = signedIn;
    renderActions();

    const call = await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
    expect(auth.getWithSession).toHaveBeenCalledWith(`/v1/branches/${branchId}`);
    expect(call).toHaveAttribute("href", "tel:+919876543210");
    expect(screen.getByText("+91 98765 43210")).toHaveAttribute("aria-hidden", "true");
    expect(call).toHaveAccessibleName("Call Sharma Hardware, Phone 9 8 7 6 5, 4 3 2 1 0");
    const whatsApp = screen.getByRole("link", { name: "WhatsApp Sharma Hardware" });
    expect(whatsApp).toHaveAttribute("href", "https://wa.me/919876543211");
    expect(whatsApp).toHaveAttribute("rel", "noopener noreferrer");
    const directions = screen.getByRole("link", { name: "Directions Sharma Hardware" });
    expect(directions).toHaveAttribute(
      "href",
      "https://www.google.com/maps/dir/?api=1&destination=12.9254,77.5936",
    );
    expect(directions).toHaveAttribute("rel", "noopener noreferrer");
  });

  it.each([
    [/^Call Sharma Hardware/, "CALL"],
    ["WhatsApp Sharma Hardware", "WHATSAPP"],
    ["Directions Sharma Hardware", "DIRECTIONS"],
  ])("counts a tap on %s (ENG-04)", async (name, kind) => {
    auth.session = signedIn;
    renderActions();

    const link = await screen.findByRole("link", { name });
    link.addEventListener("click", (event) => event.preventDefault());
    fireEvent.click(link);

    expect(sendContactClick).toHaveBeenLastCalledWith(branchId, kind);
  });

  it("hides what the branch hasn't shared", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValue(
      signedInAnswer({ contacts: [], directionsAvailable: false }),
    );
    renderActions();

    await act(async () => {});
    expect(screen.queryAllByRole("link")).toHaveLength(0);
    expect(
      screen.queryByText("This business hasn't shared a phone number"),
    ).not.toBeInTheDocument();
  });

  it("gives the guest variant to a user the API answers as a guest (DEC-006)", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValue(
      signedInAnswer({ contactAccess: "SIGN_IN_REQUIRED", contacts: [] }),
    );
    renderActions();

    expect(
      await screen.findByRole("link", { name: "Sign in to call Sharma Hardware" }),
    ).toBeInTheDocument();
  });

  it("offers nothing when the read fails", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockRejectedValue(new Error("offline"));
    renderActions();

    await act(async () => {});
    expect(screen.queryAllByRole("link")).toHaveLength(0);
    // ST-066 W2-U1: and says so, where it was silent.
    expect(screen.getByRole("status")).toHaveTextContent("We couldn't load the contact details.");
  });

  it("Try again keeps its focus while it asks, then gives it to Call (W2-U1)", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockRejectedValueOnce(new Error("offline"));
    renderActions();
    await act(async () => {});
    let answer: (response: Response) => void = () => undefined;
    auth.getWithSession.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const again = screen.getByRole("button", { name: "Try again" });
    again.focus();
    await act(async () => fireEvent.click(again));
    expect(again).toHaveFocus();
    await act(async () => answer(signedInAnswer()));
    expect(screen.queryByRole("status")).toBeNull();
    expect(screen.getByRole("link", { name: /^Call Sharma Hardware/ })).toHaveFocus();
  });

  it("takes no focus when the first read works", async () => {
    auth.session = signedIn;
    renderActions();
    await screen.findByRole("link", { name: /^Call Sharma Hardware/ });
    expect(document.body).toHaveFocus();
  });

  it("drops an answer for a user who has signed out meanwhile", async () => {
    let answer: (response: Response) => void = () => undefined;
    auth.getWithSession.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    auth.session = signedIn;
    renderActions();

    setSession(guest);
    await act(async () => answer(signedInAnswer()));

    expect(screen.queryByText("+91 98765 43210")).not.toBeInTheDocument();
    expect(
      screen.getByRole("link", { name: "Sign in to call Sharma Hardware" }),
    ).toBeInTheDocument();
  });

  it("keeps the newer answer when an older read finishes last", async () => {
    const answers: ((response: Response) => void)[] = [];
    auth.getWithSession.mockImplementation(() => new Promise((resolve) => answers.push(resolve)));
    auth.session = signedIn;
    renderActions();
    setSession(guest);
    setSession(signedIn);

    await act(async () =>
      answers[1](
        signedInAnswer({ contacts: [{ kind: "PHONE", value: "+919800000002", isPrimary: true }] }),
      ),
    );
    await act(async () => answers[0](signedInAnswer()));

    expect(screen.getByText("+91 98000 00002")).toBeInTheDocument();
    expect(screen.queryByText("+91 98765 43210")).not.toBeInTheDocument();
  });

  it("reads again for another user", async () => {
    auth.session = signedIn;
    renderActions();
    await screen.findByRole("link", { name: /^Call Sharma Hardware/ });

    setSession({ status: "signed-in", user: { ...user, id: "u-2" } });

    expect(screen.queryByRole("link", { name: /^Call Sharma Hardware/ })).not.toBeInTheDocument();
    expect(await screen.findByRole("link", { name: /^Call Sharma Hardware/ })).toBeInTheDocument();
    expect(auth.getWithSession).toHaveBeenCalledTimes(2);
  });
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

  it("doesn't run the action again when the contacts are read again", async () => {
    window.history.replaceState(null, "", `${profilePath}?action=call`);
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

describe("contact actions on a service area", () => {
  it("never offers Directions to a signed-in user either (LOC-05.1)", async () => {
    auth.session = signedIn;
    auth.getWithSession.mockResolvedValue(
      new Response(JSON.stringify({ ...serviceArea(), contactAccess: "AVAILABLE", contacts: [] }), {
        status: 200,
      }),
    );
    renderActions({ locationType: "SERVICE_AREA_ONLY" });

    await act(async () => {});
    expect(screen.queryByRole("link", { name: /Directions/ })).not.toBeInTheDocument();
  });
});
