import { act, fireEvent, render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { aWebsite } from "@/components/admin/websites/fixtures";
import type { BranchOutcome } from "@/lib/branch-review-api";
import type { ReviewDecision, ReviewSaved } from "@/lib/business-review-api";
import type { WebsiteItem } from "@/lib/business-website-api";
import WebsiteCheckPage from "./page";

// ST-121 (design §8 item 3; DEC-107): one waiting website, where it leads, and the decision. The
// frame it shares with a name's page (late answers, the key, a guest) is tested there.

vi.mock("@/lib/auth", () => ({
  useSession: () => ({ status: "signed-in", user: { id: "user-1" } }),
  restoreSession: () => Promise.resolve(),
}));
vi.mock("next/navigation", () => ({ useParams: () => ({ businessId: "business-1" }) }));
const api = vi.hoisted(() => ({
  findWebsite: vi.fn<(businessId: string) => Promise<BranchOutcome<WebsiteItem>>>(),
  decideWebsite:
    vi.fn<
      (
        item: WebsiteItem,
        key: string,
        decision: ReviewDecision,
      ) => Promise<BranchOutcome<ReviewSaved>>
    >(),
}));
vi.mock("@/lib/business-website-api", () => api);

beforeEach(() => {
  api.findWebsite.mockReset().mockResolvedValue({ status: "done", value: aWebsite() });
  api.decideWebsite
    .mockReset()
    .mockResolvedValue({ status: "done", value: { businessId: "business-1", version: 5 } });
});

const renderPage = (item?: WebsiteItem) => {
  if (item !== undefined) api.findWebsite.mockResolvedValue({ status: "done", value: item });
  return act(async () => render(<WebsiteCheckPage />));
};

async function decide(choice: string, reasonCode: string, note = "") {
  fireEvent.click(screen.getByRole("radio", { name: choice }));
  fireEvent.change(screen.getByRole("combobox", { name: "Reason" }), {
    target: { value: reasonCode },
  });
  fireEvent.change(screen.getByRole("textbox", { name: /Note for the audit log/ }), {
    target: { value: note },
  });
  for (const name of ["Save decision", "Confirm"]) {
    await act(async () => fireEvent.click(screen.getByRole("button", { name })));
  }
}

describe("WebsiteCheckPage", () => {
  it("shows the link as typed, where it leads, and opens it without telling the site", async () => {
    await renderPage();

    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent(
      "Website to check: Meera Tailoring Works",
    );
    expect(screen.getByText("Customers see now").nextSibling).toHaveTextContent("No website");
    expect(screen.getByText("https://meera.example.in/shop")).toBeVisible();
    expect(screen.getByText("meera.example.in")).toBeVisible();
    const link = screen.getByRole("link", { name: "Open it in a new tab (meera.example.in)" });
    expect(link).toHaveAttribute("href", "https://meera.example.in/shop");
    expect(link).toHaveAttribute("target", "_blank");
    expect(link).toHaveAttribute("rel", "noopener noreferrer");
    expect(screen.getByText(/Before you approve, open the link/)).toBeVisible();
    expect(screen.queryByText("Business now")).not.toBeInTheDocument();
  });

  it("shows the link customers see now, and a look-alike letter for what it is", async () => {
    await renderPage(
      aWebsite({
        current: { url: "https://meera.example.in", host: "meera.example.in" },
        pending: { url: "https://mееra.example.in", host: "xn--mra-tlca.example.in" },
      }),
    );

    expect(screen.getByText("xn--mra-tlca.example.in")).toBeVisible();
    expect(screen.getAllByRole("link", { name: /Open it in a new tab/ })).toHaveLength(2);
  });

  it.each([
    ["a stored text that is no https address", "javascript:alert(1)", "alert"],
    ["a link whose host nobody could read", "https://meera.example.in", null],
  ])("opens nothing for %s", async (_, url, host) => {
    await renderPage(aWebsite({ pending: { url, host } }));

    expect(screen.getByText(host ?? "no address a browser can open")).toBeVisible();
    expect(screen.queryByRole("link", { name: /Open it/ })).not.toBeInTheDocument();
  });

  it.each([
    ["SUSPENDED", /^Suspended\./],
    ["PERMANENTLY_CLOSED", /^Closed for good\./],
    ["TEMPORARILY_CLOSED", /^Closed for now\./],
  ])("says when the business is %s (design §5)", async (operationalStatus, says) => {
    await renderPage(aWebsite({ operationalStatus }));

    expect(screen.getByText("Business now").nextSibling).toHaveTextContent(says);
  });

  it.each([
    ["Show this website to customers", "OWN_WEBSITE", "", "Customers now see this website."],
    [
      "Don't show it",
      "OTHER_BUSINESS",
      "Belongs to a shop in Mysuru.",
      "The link was dropped. Customers see what they saw before.",
    ],
  ])("%s: sends it once and says what it did", async (choice, reasonCode, note, says) => {
    await renderPage();
    await decide(choice, reasonCode, note);

    expect(api.decideWebsite).toHaveBeenCalledExactlyOnceWith(aWebsite(), expect.any(String), {
      decision: reasonCode === "OWN_WEBSITE" ? "APPROVE" : "REJECT",
      reasonCode,
      note,
    });
    expect(screen.getByRole("heading", { name: "Decision saved" })).toHaveFocus();
    expect(screen.getByText(says)).toBeVisible();
  });

  it("reads once, though drawn again: a second read would drop what is typed", async () => {
    const page = await renderPage();
    await act(async () => page.rerender(<WebsiteCheckPage />));

    expect(api.findWebsite).toHaveBeenCalledExactlyOnceWith("business-1");
  });

  it.each([
    ["changed", "The owner changed this link since you opened it."],
    ["conflict-of-interest", "asked for a link that waits"],
    ["not-found", "This business has no website waiting."],
    ["invalid", "can only be rejected"],
  ] as const)("explains the refusal %s in the words of a website", async (refusal, says) => {
    api.decideWebsite.mockResolvedValue({ status: "refused", refusal });
    await renderPage();
    await decide("Show this website to customers", "OWN_WEBSITE");

    expect(screen.getByRole("alert")).toHaveTextContent(says);
  });
});
