import { act, cleanup, fireEvent, render, screen, within } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import BusinessLayout from "@/app/(console)/provider/b/[businessId]/layout";
import ProviderLayout from "@/app/(console)/provider/layout";
import type { Session } from "@/lib/auth";
import type { MyBusiness, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { useOfferNotice } from "./catalog/offer-notice";
import { aBusiness, aMyBusiness } from "./fixtures";

// ST-053 slice e2 (design §41.10, E2-UX6): the shell's menu asks before it leaves what the offer
// editor holds; Back is not guarded.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
  onStateRefusal: () => () => {},
}));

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

function signedIn(id = "user-1", preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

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
  auth.session = signedIn();
  navigation.push.mockReset();
  api.readBusiness.mockReset().mockResolvedValue({ status: "found", value: aBusiness() });
  api.readMyBusinesses.mockReset().mockResolvedValue({ status: "found", value: [aMyBusiness()] });
  api.saveLanguage.mockReset().mockResolvedValue(true);
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    this.removeAttribute("open");
  };
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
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
