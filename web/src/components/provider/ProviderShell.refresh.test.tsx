import { act, render, renderHook, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import BusinessLayout from "@/app/(console)/provider/b/[businessId]/layout";
import ProviderLayout from "@/app/(console)/provider/layout";
import type { Session } from "@/lib/auth";
import type { MyBusiness, ProviderBusiness, ProviderOutcome } from "@/lib/provider-api";
import { aBusiness, aMyBusiness } from "./fixtures";
import { useBusiness, useShellReads } from "./useProviderBusiness";

// BUG-027: publishing a branch can change the business itself, so the shell reads it again.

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
// The kind of its categories isn't what these tests are about: unread, the words stay general.
vi.mock("@/lib/api", async (importOriginal) => ({
  ...(await importOriginal<typeof import("@/lib/api")>()),
  getCategory: () => Promise.resolve({ status: "unavailable" }),
}));

function signedIn(id = "user-1", preferredLocale = "en"): Session {
  return {
    status: "signed-in",
    user: { id, phoneMasked: "+91******0001", displayName: null, preferredLocale },
  };
}

beforeEach(() => {
  auth.session = signedIn();
  api.readBusiness.mockReset().mockResolvedValue({ status: "found", value: aBusiness() });
  api.readMyBusinesses.mockReset().mockResolvedValue({ status: "found", value: [aMyBusiness()] });
});

describe("the shell's quiet read", () => {
  it("reads it again when a page asks, and keeps the page meanwhile", async () => {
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
});
