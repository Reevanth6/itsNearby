import { act, fireEvent, render, renderHook, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BusinessLayout from "@/app/(console)/provider/b/[businessId]/layout";
import ProviderLayout from "@/app/(console)/provider/layout";
import type { Session } from "@/lib/auth";
import { BRAND_NAME } from "@/lib/brand";
import type { MyBusiness, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aBusiness, aMyBusiness } from "./fixtures";
import { useProviderLocale } from "./ProviderLocale";
import { useBusiness, useShellReads } from "./useProviderBusiness";

// ST-053 slice b (design §12 "Shell", §17.3, AC-b2, AC-b10, §18 F7, S-11): a business's frame.

const auth = vi.hoisted(() => ({
  session: { status: "unknown", user: null } as unknown,
  restoreSession: vi.fn(() => Promise.resolve()),
  refusals: new Set<(path: string) => void>(),
}));
vi.mock("@/lib/auth", () => ({
  useSession: () => auth.session,
  restoreSession: auth.restoreSession,
  onStateRefusal: (listener: (path: string) => void) => {
    auth.refusals.add(listener);
    return () => auth.refusals.delete(listener);
  },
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

/** A page inside the shell: what it is given, and a way to replace and reload it. */
function Page() {
  const { business, replace, reload } = useBusiness();
  painted.push(`${useProviderLocale().session.user?.id}:${business.description}`);
  return (
    <>
      <p data-testid="page">{business.description}</p>
      <button type="button" onClick={() => replace({ ...business, description: "Replaced" })}>
        replace
      </button>
      <button type="button" onClick={reload}>
        reload
      </button>
    </>
  );
}

/** A change at `path` is refused for the state of what it is about. */
const refused = (path = "/v1/provider/branches/branch-1") =>
  auth.refusals.forEach((tell) => tell(path));

const tree = () => (
  <ProviderLayout>
    <BusinessLayout>
      <Page />
    </BusinessLayout>
  </ProviderLayout>
);

/** Each render of the page: whose session it was in, and whose business it showed. */
let painted: string[] = [];

async function renderShell() {
  return act(async () => render(tree()));
}

beforeEach(() => {
  painted = [];
  auth.session = signedIn();
  navigation.pathname = "/provider/b/business-1";
  navigation.businessId = "business-1";
  navigation.push.mockReset();
  api.readBusiness.mockReset().mockResolvedValue({ status: "found", value: aBusiness() });
  api.readMyBusinesses.mockReset().mockResolvedValue({ status: "found", value: [aMyBusiness()] });
  api.saveLanguage.mockReset().mockResolvedValue(true);
});

describe("ProviderShell", () => {
  it("asks a guest to sign in and come back to this page, reading nothing", async () => {
    auth.session = { status: "guest", user: null };
    await renderShell();
    expect(screen.getByRole("button", { name: "ಕನ್ನಡ" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toHaveAttribute(
      "href",
      `/en/signin?returnTo=${encodeURIComponent("/provider/b/business-1")}`,
    );
    expect(api.readBusiness).not.toHaveBeenCalled();
  });

  it("says it is loading until the business is read", async () => {
    api.readBusiness.mockReturnValue(new Promise(() => {}));
    await renderShell();
    expect(
      screen.getByRole("main").querySelector('[aria-busy="true"] .provider-skeleton'),
    ).not.toBeNull();
    expect(screen.queryByRole("navigation")).toBeNull();
  });

  it("AC-b2: the business comes from the URL, with a skip link, name, role and menu", async () => {
    await renderShell();
    expect(api.readBusiness).toHaveBeenCalledWith("business-1");
    expect(screen.getByRole("link", { name: "Skip to content" })).toHaveAttribute(
      "href",
      "#provider-main",
    );
    expect(screen.getByText("Meera Tailors")).toBeInTheDocument();
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(screen.getByText("Your role: Owner")).toBeInTheDocument();
    const menu = screen.getByRole("navigation", { name: "Business menu" });
    expect(within(menu).getByRole("link", { name: "Overview" })).toHaveAttribute(
      "aria-current",
      "page",
    );
    expect(within(menu).getByRole("link", { name: "Business profile" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/profile",
    );
    expect(within(menu).getByRole("link", { name: "Business profile" })).not.toHaveAttribute(
      "aria-current",
    );
    // Slice c1: the business's branches.
    expect(within(menu).getByRole("link", { name: "Branches" })).toHaveAttribute(
      "href",
      "/provider/b/business-1/branches",
    );
    expect(screen.getByTestId("page")).toHaveTextContent("Blouses and alterations");
  });

  it.each([
    [["CATALOG_EDITOR", "BRANCH_MANAGER"], "Your role: Branch manager"],
    [["CATALOG_EDITOR"], "Your role: Catalog editor"],
    [["DRAFT_CREATOR"], "Your role: Owner"],
  ])("names the widest of the roles %j", async (roles, says) => {
    api.readBusiness.mockResolvedValue({ status: "found", value: aBusiness({ roles }) });
    await renderShell();
    expect(screen.getByText(says)).toBeInTheDocument();
  });

  it("names no role it doesn't know", async () => {
    api.readBusiness.mockResolvedValue({ status: "found", value: aBusiness({ roles: ["STAFF"] }) });
    await renderShell();
    expect(screen.queryByText(/Your role/)).toBeNull();
  });

  it("switches between the caller's businesses through the URL", async () => {
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness(), aMyBusiness({ id: "a/b", name: "Ravi Stores" })],
    });
    await renderShell();
    const switcher = screen.getByRole("combobox", { name: "Choose a business" });
    expect(switcher).toHaveValue("business-1");
    expect(
      within(switcher)
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual(["Meera Tailors", "Ravi Stores"]);
    // U11: choosing moves nothing; "Open" does, and opening the business shown goes nowhere.
    fireEvent.click(screen.getByRole("button", { name: "Open" }));
    fireEvent.change(switcher, { target: { value: "a/b" } });
    expect(navigation.push).not.toHaveBeenCalled();
    fireEvent.click(screen.getByRole("button", { name: "Open" }));
    expect(navigation.push).toHaveBeenCalledWith("/provider/b/a%2Fb");
    expect(navigation.push).toHaveBeenCalledOnce();
  });

  it("shows the business alone when the list can't be read", async () => {
    api.readMyBusinesses.mockResolvedValue({ status: "unavailable" });
    await renderShell();
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(screen.getByText("Meera Tailors")).toBeInTheDocument();
  });

  it("AC-b10: a Kannada page heads with the Kannada name, and offers English", async () => {
    auth.session = signedIn("user-1", "kn");
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }),
    });
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [
        aMyBusiness({ nameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }),
        aMyBusiness({ id: "business-2", name: "Ravi Stores" }),
      ],
    });
    await renderShell();
    expect(screen.getByRole("option", { name: "ಮೀರಾ ಟೈಲರ್ಸ್" })).toHaveAttribute("lang", "kn");
    expect(screen.getByRole("option", { name: "Ravi Stores" })).not.toHaveAttribute("lang");
    expect(screen.getByText("ನಿಮ್ಮ ಪಾತ್ರ: ಮಾಲೀಕರು")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "English" })).toHaveAttribute("lang", "en");
  });

  it("AC-b10: an English page keeps the English name when there is a Kannada one", async () => {
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }),
    });
    await renderShell();
    expect(screen.getByText("Meera Tailors")).toBeInTheDocument();
    expect(screen.queryByText("ಮೀರಾ ಟೈಲರ್ಸ್")).toBeNull();
  });

  it("keeps the English name on a Kannada page when there is no Kannada one", async () => {
    auth.session = signedIn("user-1", "kn");
    await renderShell();
    expect(screen.getByText("Meera Tailors")).not.toHaveAttribute("lang");
  });

  it("marks a lone business's Kannada name as Kannada", async () => {
    auth.session = signedIn("user-1", "kn");
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ displayNameKn: "ಮೀರಾ ಟೈಲರ್ಸ್" }),
    });
    await renderShell();
    expect(screen.getByText("ಮೀರಾ ಟೈಲರ್ಸ್")).toHaveAttribute("lang", "kn");
  });

  it("switches the language, and says when the account couldn't be told", async () => {
    api.saveLanguage.mockResolvedValue(false);
    await renderShell();
    const toKannada = screen.getByRole("button", { name: "ಕನ್ನಡ" });
    expect(toKannada).toHaveAttribute("lang", "kn");
    await act(async () => fireEvent.click(toKannada));
    expect(api.saveLanguage).toHaveBeenCalledWith("kn");
    expect(screen.getByRole("status")).toHaveTextContent(
      "ಈ ಸಾಧನದಲ್ಲಿ ಮಾತ್ರ ಭಾಷೆ ಬದಲಾಗಿದೆ – ನಿಮ್ಮ ಖಾತೆಗೆ ಉಳಿಸಲು ಆಗಲಿಲ್ಲ.",
    );
  });

  it("gives the page a way to replace the business and to read it again", async () => {
    await renderShell();
    fireEvent.click(screen.getByRole("button", { name: "replace" }));
    expect(screen.getByTestId("page")).toHaveTextContent("Replaced");

    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ description: "Read again" }),
    });
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "reload" })));
    expect(api.readBusiness).toHaveBeenCalledTimes(2);
    expect(screen.getByTestId("page")).toHaveTextContent("Read again");
  });

  it("gives one message for a business that isn't there or isn't the caller's", async () => {
    api.readBusiness.mockResolvedValue({ status: "not-found" });
    await renderShell();
    expect(screen.getByRole("alert")).toHaveTextContent(
      "We can't find this page, or you don't have access to it.",
    );
    expect(screen.getByRole("link", { name: "Back to your dashboard" })).toHaveAttribute(
      "href",
      "/provider",
    );
    expect(screen.queryByRole("navigation")).toBeNull();
    expect(screen.getByRole("button", { name: "ಕನ್ನಡ" })).toBeInTheDocument();
  });

  it("BUG-027: reads the business again when a page asks, and keeps the page meanwhile", async () => {
    let refresh = () => {};
    function Asking() {
      const state = useBusiness();
      refresh = state.refresh;
      return <p data-testid="state">{state.business.publicationStatus}</p>;
    }
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ publicationStatus: "DRAFT" }),
    });
    await act(async () =>
      render(
        <ProviderLayout>
          <BusinessLayout>
            <Asking />
          </BusinessLayout>
        </ProviderLayout>,
      ),
    );
    const shown = screen.getByTestId("state");
    expect(shown).toHaveTextContent("DRAFT");
    let answer: (outcome: ProviderOutcome<ProviderBusiness>) => void = () => {};
    api.readBusiness.mockReturnValue(new Promise((resolve) => (answer = resolve)));
    act(() => refresh());
    expect(shown).toBeInTheDocument();
    await act(async () =>
      answer({ status: "found", value: aBusiness({ publicationStatus: "PUBLISHED" }) }),
    );
    expect(shown).toHaveTextContent("PUBLISHED");
    // One that can't be read leaves what is shown.
    api.readBusiness.mockResolvedValue({ status: "unavailable" });
    await act(async () => refresh());
    expect(shown).toHaveTextContent("PUBLISHED");
  });

  it("reads nothing for nobody: a refresh once signed out, or never signed in", async () => {
    const useReads = ({ user }: { user: string | null }) => useShellReads("business-1", user);
    const { result, rerender } = renderHook(useReads, {
      initialProps: { user: null } as { user: string | null },
    });
    act(() => result.current.refresh());
    expect(api.readBusiness).not.toHaveBeenCalled();
    await act(async () => rerender({ user: "user-1" }));
    await act(async () => rerender({ user: null }));
    api.readBusiness.mockClear();
    act(() => result.current.refresh());
    expect(api.readBusiness).not.toHaveBeenCalled();
  });

  it("keeps the newest of two refreshes, and a save over a slower one", async () => {
    const { result } = renderHook(() => useShellReads("business-1", "user-1"));
    await act(async () => {});
    const answers: ((outcome: ProviderOutcome<ProviderBusiness>) => void)[] = [];
    api.readBusiness.mockImplementation(() => new Promise((resolve) => answers.push(resolve)));
    const versioned = (version: number) =>
      ({ status: "found", value: aBusiness({ version }) }) as const;
    act(() => result.current.refresh());
    act(() => result.current.refresh());
    await act(async () => answers[1]!(versioned(12)));
    await act(async () => answers[0]!(versioned(11)));
    expect(result.current.business).toEqual(versioned(12));
    act(() => result.current.refresh());
    act(() => result.current.replace(aBusiness({ version: 14 })));
    await act(async () => answers[2]!(versioned(13)));
    expect(result.current.business).toEqual(versioned(14));
  });

  it("asks to sign in again when the session is refused", async () => {
    api.readBusiness.mockResolvedValue({ status: "signed-out" });
    await renderShell();
    expect(screen.getByRole("link", { name: "Sign in to manage your business" })).toBeVisible();
  });

  it("offers a retry when the business couldn't be read", async () => {
    api.readBusiness.mockResolvedValueOnce({ status: "unavailable" });
    await renderShell();
    expect(screen.getByRole("alert")).toHaveTextContent("We couldn't load this. Try again.");
    await act(async () => fireEvent.click(screen.getByRole("button", { name: "Try again" })));
    expect(screen.getByTestId("page")).toBeInTheDocument();
  });

  it("§18 F7: drops the late answer for the business left behind", async () => {
    let first: (outcome: ProviderOutcome<ProviderBusiness>) => void = () => {};
    api.readBusiness
      .mockReturnValueOnce(new Promise((resolve) => (first = resolve)))
      .mockResolvedValueOnce({ status: "found", value: aBusiness({ id: "business-2" }) });
    let firstList: (outcome: ProviderOutcome<MyBusiness[]>) => void = () => {};
    api.readMyBusinesses.mockReturnValueOnce(new Promise((resolve) => (firstList = resolve)));
    const { rerender } = await renderShell();
    navigation.businessId = "business-2";
    await act(async () => rerender(tree()));
    await act(async () => first({ status: "found", value: aBusiness({ description: "Late" }) }));
    await act(async () =>
      firstList({ status: "found", value: [aMyBusiness(), aMyBusiness({ id: "late" })] }),
    );
    expect(screen.getByTestId("page")).toHaveTextContent("Blouses and alterations");
    expect(screen.queryByRole("combobox")).toBeNull();
    expect(api.readBusiness).toHaveBeenLastCalledWith("business-2");
  });

  it("S-28: the next person signed in never sees the last one's business", async () => {
    const { rerender } = await renderShell();
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ description: "The next person's" }),
    });
    auth.session = signedIn("user-2");
    await act(async () => rerender(tree()));
    expect(painted).not.toContain("user-2:Blouses and alterations");
    expect(painted).toContain("user-2:The next person's");
  });

  it("S-11: a sign-out drops what was read for the last person", async () => {
    api.readMyBusinesses.mockResolvedValue({
      status: "found",
      value: [aMyBusiness(), aMyBusiness({ id: "business-2", name: "Ravi Stores" })],
    });
    const { rerender } = await renderShell();
    expect(screen.getByRole("combobox")).toBeInTheDocument();

    auth.session = { status: "guest", user: null };
    await act(async () => rerender(tree()));
    expect(screen.queryByText("Meera Tailors")).toBeNull();

    // The next person's list is still on its way: the last person's list is not shown meanwhile.
    api.readMyBusinesses.mockReturnValue(new Promise(() => {}));
    auth.session = signedIn("user-2");
    await act(async () => rerender(tree()));
    expect(screen.getByText("Meera Tailors")).toBeInTheDocument();
    expect(screen.queryByRole("combobox")).toBeNull();
  });

  it("refuses useBusiness outside the shell", () => {
    vi.spyOn(console, "error").mockImplementation(() => {});
    expect(() => render(<Page />)).toThrow("useBusiness outside the provider shell");
  });
});

// ST-081 slice 3 (design §7, DEC-076): said once, above every page of the business.
describe("a suspended business", () => {
  it("says so in the owner's words above the page, with the way to support", async () => {
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ operationalStatus: "SUSPENDED" }),
    });
    await renderShell();
    const notice = screen.getByRole("note");
    expect(notice).toHaveTextContent(
      `${BRAND_NAME} has suspended this business. Customers can't see it. Contact support.`,
    );
    expect(within(notice).getByRole("link", { name: "Contact support" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
    expect(notice.compareDocumentPosition(screen.getByTestId("page"))).toBe(
      Node.DOCUMENT_POSITION_FOLLOWING,
    );
  });

  it("finds out when a change is refused, keeping the page as it is", async () => {
    // Security review: staff suspended it while its owner had the page open.
    const { unmount } = await renderShell();
    const page = screen.getByTestId("page");
    await act(async () => refused("/v1/admin/users/user-1/lock"));
    expect(api.readBusiness).toHaveBeenCalledTimes(1);
    api.readBusiness.mockResolvedValueOnce({ status: "unavailable" });
    await act(async () => refused());
    expect(screen.queryByRole("note")).not.toBeInTheDocument();
    api.readBusiness.mockResolvedValue({
      status: "found",
      value: aBusiness({ operationalStatus: "SUSPENDED" }),
    });
    await act(async () => refused());
    expect(screen.getByRole("note")).toHaveTextContent(
      `${BRAND_NAME} has suspended this business.`,
    );
    expect(screen.getByTestId("page")).toBe(page);
    unmount();
    expect(auth.refusals.size).toBe(0);
  });

  it("drops what it finds out about a business that was left", async () => {
    let answer: (value: ProviderOutcome<ProviderBusiness>) => void = () => {};
    const { rerender } = await renderShell();
    api.readBusiness.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await act(async () => refused());
    navigation.businessId = "business-2";
    await act(async () => rerender(tree()));
    await act(async () =>
      answer({ status: "found", value: aBusiness({ operationalStatus: "SUSPENDED" }) }),
    );
    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });

  it("says nothing for a business that isn't suspended", async () => {
    await renderShell();
    expect(screen.queryByRole("note")).not.toBeInTheDocument();
  });
});
