import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { Component, useLayoutEffect, type ReactNode } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import AdminFault from "@/app/(console)/admin/error";
import ConsoleFault from "@/app/(console)/error";
import ProviderFault from "@/app/(console)/provider/error";
import CustomerFault from "@/app/[locale]/error";
import GlobalFault from "@/app/global-error";
import { BRAND_NAME } from "@/lib/brand";
import { startReporting, stopReporting } from "@/lib/faults/report";
import { forgetSteps, stepsNow } from "@/lib/faults/steps";
import { signedIn } from "@/test/consents";
import { startAs } from "@/test/session-store";
import { FaultWatch } from "./FaultWatch";

// ST-088 design §4 (DEC-080; WCAG 2.4.2, 2.4.3): what a person sees in place of a page that failed,
// and what hears a fault no component catches.

const route = vi.hoisted(() => ({
  pathname: "/en",
  locale: "en",
  refresh: vi.fn(),
}));
vi.mock("next/navigation", () => ({
  usePathname: () => route.pathname,
  useParams: () => ({ locale: route.locale }),
  useRouter: () => ({ refresh: route.refresh }),
}));
const provider = vi.hoisted(() => ({ locale: "en" }));
vi.mock("@/components/provider/ProviderLocale", () => ({ useProviderLocale: () => provider }));
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

const fetchMock = vi.fn<typeof fetch>();
const reported = () =>
  fetchMock.mock.calls.map(([, init]) => JSON.parse(init?.body as string) as { kind: string });

function ours() {
  const error = new TypeError("offers is not a function");
  error.stack = `at a (${window.location.origin}/_next/static/chunks/1139-191ea19310c942e3.js:1:1)`;
  return error;
}

beforeEach(() => {
  vi.stubGlobal("fetch", fetchMock);
  fetchMock.mockReset().mockResolvedValue(new Response(null, { status: 202 }));
  route.refresh.mockReset();
  Object.assign(route, { pathname: "/en", locale: "en" });
});
afterEach(() => {
  stopReporting();
  forgetSteps();
  vi.unstubAllGlobals();
});

describe("a customer page that failed", () => {
  it.each([
    ["en", "Something went wrong", "Try again", "Go to the home page", "/en"],
    ["kn", "ಏನೋ ತಪ್ಪಾಗಿದೆ", "ಮತ್ತೆ ಪ್ರಯತ್ನಿಸಿ", "ಮುಖಪುಟಕ್ಕೆ ಹೋಗಿ", "/kn"],
    ["fr", "Something went wrong", "Try again", "Go to the home page", "/en"],
  ])("says so in %s, with two ways on", (locale, title, retry, home, path) => {
    route.locale = locale;
    const reset = vi.fn();
    render(<CustomerFault error={ours()} reset={reset} />);
    expect(screen.getByRole("heading", { level: 1, name: title })).toHaveFocus();
    expect(document.title).toBe(`${title} | ${BRAND_NAME}`);
    expect(screen.getByRole("link", { name: home })).toHaveAttribute("href", path);
    expect(screen.queryByText(/hadn't saved/)).toBeNull();
    fireEvent.click(screen.getByRole("button", { name: retry }));
    expect(route.refresh).toHaveBeenCalledOnce();
    expect(reset).toHaveBeenCalledOnce();
  });

  it("reports what failed, once", () => {
    const error = ours();
    const view = render(<CustomerFault error={error} reset={vi.fn()} />);
    view.rerender(<CustomerFault error={error} reset={vi.fn()} />);
    expect(reported()).toEqual([
      expect.objectContaining({ kind: "render", problem: "not-a-function", symbol: "offers" }),
    ]);
  });
});

describe("a page that fails while a person is on it", () => {
  class Boundary extends Component<{ children: ReactNode }, { error: Error | null }> {
    state = { error: null };
    static getDerivedStateFromError = (error: Error) => ({ error });
    render() {
      return this.state.error === null ? (
        this.props.children
      ) : (
        <CustomerFault error={this.state.error} reset={() => this.setState({ error: null })} />
      );
    }
  }
  let failure: Error | null = null;
  function Page({ children }: { children?: ReactNode }) {
    if (failure !== null) throw failure;
    return (
      <main>
        <input aria-label="Search" defaultValue="" />
        {children}
      </main>
    );
  }
  const show = (children?: ReactNode) => (
    <Boundary>
      <Page>{children}</Page>
    </Boundary>
  );
  beforeEach(() => {
    failure = null;
    vi.spyOn(console, "error").mockImplementation(() => undefined);
  });

  it("leaves out a word typed in a field that is gone by now (review M-1)", () => {
    const view = render(show());
    fireEvent.change(screen.getByLabelText("Search"), { target: { value: "Ramesh" } });
    failure = new TypeError("Cannot read properties of undefined (reading 'Ramesh')");
    view.rerender(show());
    expect(screen.getByRole("heading")).toHaveTextContent("Something went wrong");
    expect(reported()).toEqual([expect.objectContaining({ problem: "read-of-undefined" })]);
    expect(JSON.stringify(reported())).not.toContain("Ramesh");
  });

  const fail = (view: ReturnType<typeof render>, children?: ReactNode) => {
    failure = ours();
    view.rerender(show(children));
    failure = null;
  };
  const tryAgain = () => fireEvent.click(screen.getByRole("button", { name: "Try again" }));

  it.each([
    ["its heading", <h1 key="title">Results</h1>, "H1"],
    ["the page, when it has none", null, "MAIN"],
  ])("Try again moves the focus to %s (review L-4)", (_, children, tag) => {
    const view = render(show(children));
    fail(view, children);
    tryAgain();
    expect(document.activeElement?.tagName).toBe(tag);
  });

  it("leaves the focus where the page itself put it", () => {
    function Focused() {
      useLayoutEffect(() => document.getElementById("own")?.focus(), []);
      return <button id="own">Own</button>;
    }
    const view = render(show(<Focused />));
    fail(view, <Focused />);
    tryAgain();
    expect(screen.getByRole("button", { name: "Own" })).toHaveFocus();
  });

  it("does nothing more when the person leaves the screen another way", () => {
    const view = render(show(<h1>Results</h1>));
    fail(view, <h1>Results</h1>);
    view.rerender(
      <main>
        <h1>Elsewhere</h1>
      </main>,
    );
    expect(screen.getByRole("heading")).not.toHaveFocus();
  });

  it("is safe when nothing at all came back", () => {
    const view = render(<CustomerFault error={ours()} reset={() => view.rerender(<p>Empty</p>)} />);
    tryAgain();
    expect(document.body).toHaveFocus();
  });
});

describe("a console page that failed", () => {
  it.each([
    ["en", "Changes you hadn't saved may be lost."],
    ["kn", "ನೀವು ಉಳಿಸದ ಬದಲಾವಣೆಗಳು ಕಳೆದುಹೋಗಿರಬಹುದು."],
  ])("a provider's says so in the language of these pages: %s", (locale, unsaved) => {
    provider.locale = locale;
    startAs(signedIn("owner-1"));
    render(<ProviderFault error={ours()} reset={vi.fn()} />);
    expect(screen.getByText(unsaved)).toBeVisible();
    const main = within(screen.getByRole("main"));
    expect(main.getByRole("link")).toHaveAttribute("href", "/provider");
    // "home" may lead straight back here: the person can still sign out (BUG-063).
    const header = within(screen.getByRole("banner"));
    const account = locale === "kn" ? "ಖಾತೆ" : "Account";
    expect(header.getByRole("button", { name: account })).toBeVisible();
  });

  it("a staff page's goes back to the staff's home, beside the menu its layout keeps", () => {
    render(<AdminFault error={ours()} reset={vi.fn()} />);
    expect(screen.getByRole("link")).toHaveAttribute("href", "/admin");
    expect(screen.getByText("Changes you hadn't saved may be lost.")).toBeVisible();
  });

  it.each([
    ["/provider/b/1", "/provider"],
    ["/admin/users", "/admin"],
  ])("the frame around %s goes back to %s and warns of unsaved changes", (pathname, home) => {
    route.pathname = pathname;
    render(<ConsoleFault error={ours()} reset={vi.fn()} />);
    expect(screen.getByRole("link")).toHaveAttribute("href", home);
    expect(screen.getByText("Changes you hadn't saved may be lost.")).toBeVisible();
  });
});

describe("a layout that failed", () => {
  it.each([
    ["/en/search", "en", "Something went wrong", "/en", false],
    ["/kn", "kn", "ಏನೋ ತಪ್ಪಾಗಿದೆ", "/kn", false],
    ["/provider/b/1", "en", "Something went wrong", "/provider", true],
    ["/admin", "en", "Something went wrong", "/admin", true],
  ])("draws the whole page and reports it: %s", (pathname, language, title, home, isConsole) => {
    route.pathname = pathname;
    const view = render(<GlobalFault error={ours()} reset={vi.fn()} />, {
      container: document.documentElement.parentNode as unknown as HTMLElement,
      baseElement: document as unknown as HTMLElement,
    });
    expect(document.documentElement).toHaveAttribute("lang", language);
    expect(document.body).toHaveTextContent(title);
    expect(document.querySelector("a")).toHaveAttribute("href", home);
    expect(/hadn't saved/.test(document.body.textContent)).toBe(isConsole);
    expect(reported()).toHaveLength(1);
    view.unmount();
    document.replaceChildren(document.createElement("html"));
    document.documentElement.append(document.createElement("head"), document.createElement("body"));
  });
});

describe("FaultWatch", () => {
  const rejection = (reason: unknown) =>
    Object.assign(new Event("unhandledrejection"), { reason }) as PromiseRejectionEvent;

  it("hears errors and rejections nobody caught, until the page goes", () => {
    const view = render(<FaultWatch />);
    act(() => void window.dispatchEvent(new ErrorEvent("error", { error: ours() })));
    act(() => void window.dispatchEvent(rejection(ours())));
    expect(reported().map((report) => report.kind)).toEqual(["script", "promise"]);
    view.unmount();
    startReporting(); // so only a listener left behind could still send
    const stillHeard = vi.fn(); // the test runner fails on an error that no listener hears
    window.addEventListener("error", stillHeard);
    window.dispatchEvent(new ErrorEvent("error", { error: ours() }));
    window.dispatchEvent(rejection(ours()));
    window.removeEventListener("error", stillHeard);
    expect(stillHeard).toHaveBeenCalledOnce();
    expect(reported()).toHaveLength(2);
  });

  it("listens before any other effect, when React tells of a differing page (review M-3)", () => {
    function Differs() {
      useLayoutEffect(() => void window.dispatchEvent(new ErrorEvent("error", { error: ours() })));
      return null;
    }
    render(
      <>
        <FaultWatch />
        <Differs />
      </>,
    );
    expect(reported()).toHaveLength(1);
  });

  it("tells the same fault again on the next page, such as another shop's", () => {
    const hear = () =>
      act(() => void window.dispatchEvent(new ErrorEvent("error", { error: ours() })));
    route.pathname = "/en/b/meera-tailors";
    const view = render(<FaultWatch />);
    hear();
    hear();
    expect(reported()).toHaveLength(1);
    route.pathname = "/en/b/ravi-stores";
    view.rerender(<FaultWatch />);
    hear();
    expect(reported()).toHaveLength(2);
  });

  it("remembers each page that is opened", () => {
    const view = render(<FaultWatch />);
    route.pathname = "/en/search";
    view.rerender(<FaultWatch />);
    expect(stepsNow().map((step) => step.what)).toEqual(["/[locale]", "/[locale]/search"]);
  });
});
