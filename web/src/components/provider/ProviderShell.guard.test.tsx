import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BusinessLayout from "@/app/(console)/provider/b/[businessId]/layout";
import ProviderLayout from "@/app/(console)/provider/layout";
import type { MyBusiness, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { noteSignOut, showSignOutNote } from "@/lib/sign-out-note";
import { closeDialogs, openDialogs, signedIn } from "@/test/consents";
import { auth, GUEST, startAs } from "@/test/session-store";
import { useOfferNotice } from "./catalog/offer-notice";
import { aBusiness, aMyBusiness } from "./fixtures";

// ST-053 slice e2 (design §41.10, E2-UX6): the shell asks before it leaves what the offer editor
// holds, by its menu, the switcher, the logo or a sign-out; Back is not guarded.

vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

const navigation = vi.hoisted(() => ({
  pathname: "/provider/b/business-1",
  businessId: "business-1",
  push: vi.fn<(path: string) => void>(),
}));
vi.mock("next/navigation", () => ({
  usePathname: () => navigation.pathname,
  useParams: () => ({ businessId: navigation.businessId }),
  useRouter: () => ({ push: navigation.push }),
}));

const api = vi.hoisted(() => ({
  readBusiness: vi.fn<(id: string) => Promise<ProviderOutcome<ProviderBusiness>>>(),
  readMyBusinesses: vi.fn<() => Promise<ProviderOutcome<MyBusiness[]>>>(),
  saveLanguage: vi.fn<(locale: string) => Promise<boolean>>(),
}));
vi.mock("@/lib/provider-api", () => api);
// The kind of its categories isn't what these tests are about: unread, the words stay general.
vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()),
  getCategory: () => Promise.resolve({ status: "unavailable" }),
}));

/** A page that holds what was typed, as the offer editor does. */
function Holding() {
  const { setUnsaved } = useOfferNotice();
  return (
    <button type="button" onClick={() => setUnsaved(true)}>
      type something
    </button>
  );
}

async function renderShell() {
  return act(async () =>
    render(
      <ProviderLayout>
        <BusinessLayout>
          <Holding />
        </BusinessLayout>
      </ProviderLayout>,
    ),
  );
}

const menu = () => within(screen.getByRole("navigation", { name: /menu/i }));
const clickLink = (name: string) =>
  act(async () => fireEvent.click(menu().getByRole("link", { name })));
const press = (name: string) =>
  act(async () => fireEvent.click(screen.getByRole("button", { name })));

beforeEach(() => {
  startAs(signedIn("user-1"));
  navigation.push.mockReset();
  api.readBusiness.mockReset().mockResolvedValue({ status: "found", value: aBusiness() });
  api.readMyBusinesses.mockReset().mockResolvedValue({ status: "found", value: [aMyBusiness()] });
  api.saveLanguage.mockReset().mockResolvedValue(true);
  openDialogs();
});

afterEach(() => {
  cleanup();
  closeDialogs();
  localStorage.clear();
  showSignOutNote(null);
});

describe("the business menu while the editor holds what was typed (E2-UX6)", () => {
  it("lets a link go when nothing is held", async () => {
    await renderShell();
    await clickLink("Business profile");
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("asks first, stays on Keep editing, and goes on Leave", async () => {
    await renderShell();
    await press("type something");
    await clickLink("Business profile");
    expect(screen.getByRole("dialog", { name: "Leave without saving?" })).toBeVisible();
    expect(navigation.push).not.toHaveBeenCalled();
    await press("Keep editing");
    expect(screen.queryByRole("dialog")).toBeNull();
    await clickLink("Branches");
    await press("Leave");
    expect(navigation.push).toHaveBeenCalledWith("/provider/b/business-1/branches");
    expect(screen.queryByRole("dialog")).toBeNull();
    await clickLink("Business profile");
    expect(screen.queryByRole("dialog")).toBeNull();
  });
});

describe("the logo and the account while the editor holds what was typed (BUG-063)", () => {
  const signInLink = () => screen.queryByRole("link", { name: "Sign in to manage your business" });

  it("asks before the logo leads home", async () => {
    await renderShell();
    await press("type something");
    await act(async () =>
      fireEvent.click(within(screen.getByRole("banner")).getAllByRole("link")[0]),
    );
    expect(navigation.push).not.toHaveBeenCalled();
    await press("Leave");
    expect(navigation.push).toHaveBeenCalledExactlyOnceWith("/provider");
  });

  it("signs out at once when nothing is held, with the keyboard on Sign in", async () => {
    await renderShell();
    await press("Account");
    await press("Sign out");
    expect(auth.signOut).toHaveBeenCalledExactlyOnceWith();
    expect(signInLink()).toHaveFocus();
    expect(screen.queryByText("Meera Tailors")).toBeNull();
  });

  it("tells in the header of a sign-out our server hasn't confirmed (DEC-097)", async () => {
    startAs(GUEST);
    noteSignOut("this");
    showSignOutNote();

    await renderShell();

    const notice = within(screen.getByRole("banner")).getByRole("alert");
    expect(notice).toHaveTextContent("our server hasn't confirmed it yet");
  });

  it("asks before a sign-out: Keep editing keeps the page, Leave ends the session", async () => {
    await renderShell();
    await press("type something");
    await press("Account");
    await press("Sign out");
    // Who walks away at this question must not think it was done (security review S-5).
    expect(
      screen.getByRole("dialog", { name: "Leave without saving?" }),
    ).toHaveAccessibleDescription(
      "You're still signed in. If you leave now, you'll be signed out, and what you typed here " +
        "will be lost.",
    );
    await press("Keep editing");
    expect(auth.signOut).not.toHaveBeenCalled();
    expect(screen.getByRole("button", { name: "Account" })).toHaveFocus();

    await press("Account");
    await press("Sign out");
    await press("Leave");
    expect(auth.signOut).toHaveBeenCalledOnce();
    expect(signInLink()).toHaveFocus();
  });

  it("asks of the devices first, so Cancel there leaves what was typed guarded", async () => {
    await renderShell();
    await press("type something");
    await press("Account");
    await press("Sign out of all devices");
    await press("Cancel");
    await clickLink("Branches");
    expect(screen.getByRole("dialog", { name: "Leave without saving?" })).toBeVisible();
    await press("Keep editing");

    await press("Account");
    await press("Sign out of all devices");
    await press("Sign out everywhere");
    expect(auth.signOut).not.toHaveBeenCalled();
    await press("Leave");
    expect(auth.signOut).toHaveBeenCalledExactlyOnceWith({ allDevices: true });
  });
});

describe("the business switcher while the editor holds what was typed (B10)", () => {
  const twoBusinesses = () =>
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness(), aMyBusiness({ id: "business-2", name: "Ravi Stores" })],
    });
  const open = async (business: string) => {
    await act(async () =>
      fireEvent.change(screen.getByLabelText("Choose a business"), {
        target: { value: business },
      }),
    );
    await press("Open");
  };

  it("opens the other business when nothing is held", async () => {
    twoBusinesses();
    await renderShell();
    await open("business-2");
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(navigation.push).toHaveBeenCalledWith("/provider/b/business-2");
  });

  it("asks first, and opens it on Leave", async () => {
    twoBusinesses();
    await renderShell();
    await press("type something");
    await open("business-2");
    expect(screen.getByRole("dialog", { name: "Leave without saving?" })).toBeVisible();
    expect(navigation.push).not.toHaveBeenCalled();
    await press("Leave");
    expect(navigation.push).toHaveBeenCalledWith("/provider/b/business-2");
  });
});
