import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { StaffWebsite } from "@/lib/business-website-api";
import type * as WebsiteApi from "@/lib/business-website-api";
import { fieldErrors } from "@/test/field-errors";
import { aStaffWebsite } from "./fixtures";
import { WebsiteCard } from "./WebsiteCard";

// ST-121 (design §8 item 4; DEC-107 items 5 and 6): the website on the staff's page of a business,
// and "Stop showing it".

const api = vi.hoisted(() => ({
  stopShowingWebsite: vi.fn<typeof WebsiteApi.stopShowingWebsite>(),
}));
vi.mock("@/lib/business-website-api", () => api);

const NOTE = "It opens another shop's page.";
const LINK = "https://meera.example.in/shop";
const onDone = vi.fn();
const onReload = vi.fn();

beforeEach(() => {
  onDone.mockReset();
  onReload.mockReset();
  api.stopShowingWebsite
    .mockReset()
    .mockResolvedValue({ status: "done", value: { businessId: "business-1", version: 8 } });
});

const card = (website: StaffWebsite, isArchived = false) => (
  <WebsiteCard
    businessId="business-1"
    website={website}
    isArchived={isArchived}
    returnTo="/admin/businesses/business-1"
    onDone={onDone}
    onReload={onReload}
  />
);

/** The card's rows, as "term: what it says". */
const rows = () =>
  screen
    .getAllByRole("term")
    .map((term) => `${term.textContent}: ${term.nextElementSibling?.textContent}`);

const reasonField = () => screen.getByRole("combobox", { name: "Reason" });
const noteField = () => screen.getByRole("textbox", { name: "Note for other staff (required)" });

function fill() {
  fireEvent.change(reasonField(), { target: { value: "OTHER_BUSINESS" } });
  fireEvent.change(noteField(), { target: { value: NOTE } });
}

async function press(name: string) {
  await act(async () => fireEvent.click(screen.getByRole("button", { name })));
}

async function open() {
  const rendered = render(card(aStaffWebsite()));
  await press("Stop showing it");
  return rendered;
}

describe("WebsiteCard", () => {
  it("shows what customers see, the address it opens, and a way there that tells nothing", () => {
    render(card(aStaffWebsite()));
    expect(screen.getByRole("region", { name: "Website" })).toBeVisible();
    expect(rows()).toEqual([
      `Customers see now: ${LINK}Open it in a new tab (meera.example.in)`,
      "Address it opens: meera.example.in",
    ]);
    const link = screen.getByRole("link", { name: "Open it in a new tab (meera.example.in)" });
    expect(link).toHaveAttribute("href", LINK);
    expect(link).toHaveAttribute("target", "_blank");
    expect(link).toHaveAttribute("rel", "noopener noreferrer");
  });

  it("offers no way to a link whose address can't be read, but can still take it away", () => {
    render(card(aStaffWebsite({ current: { url: "https://meera..in", host: null } })));
    expect(rows()).toEqual([
      "Customers see now: https://meera..in",
      "Address it opens: no address a browser can open",
    ]);
    expect(screen.queryByRole("link")).not.toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Stop showing it" })).toBeVisible();
  });

  it("shows the link before it and until when, and no button once none is shown", () => {
    const previous = { url: "https://old.example.in", endedAt: "2026-12-28T06:00:00Z" };
    render(card(aStaffWebsite({ current: null, previous })));
    expect(rows()).toEqual([
      "Customers see now: No website",
      expect.stringMatching(/^Before that: https:\/\/old\.example\.in, until 28 Dec 2026/),
    ]);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });

  it("leads to the check when a website waits, also before the first one is shown", () => {
    render(card(aStaffWebsite({ current: null, isWaiting: true })));
    expect(rows()).toEqual(["Customers see now: No website"]);
    expect(screen.getByRole("link", { name: "A website waits for a check" })).toHaveAttribute(
      "href",
      "/admin/business-websites/business-1",
    );
  });

  it("isn't there for a business that never had one", () => {
    const { container } = render(card(aStaffWebsite({ current: null })));
    expect(container).toBeEmptyDOMElement();
  });

  it("offers nothing to take away on an archived business", () => {
    render(card(aStaffWebsite(), true));
    expect(rows()[0]).toContain(LINK);
    expect(screen.queryByRole("button")).not.toBeInTheDocument();
  });
});

describe("Stop showing it", () => {
  it("says what will happen before it asks for anything, and takes the keyboard", async () => {
    await open();
    expect(screen.getByRole("heading", { name: "Stop showing this website" })).toHaveFocus();
    expect(screen.getByText(/The shop itself stays\./)).toHaveTextContent(
      "Customers stop seeing this link straight away. The shop itself stays. The owner can ask " +
        "for a link again, and it waits for our team.",
    );
    expect(
      within(reasonField())
        .getAllByRole("option")
        .map((option) => option.textContent),
    ).toEqual([
      "Choose a reason",
      "It belongs to another business",
      "It opens a chat or a group",
      "It downloads an app or a file",
      "Unsafe, or meant for adults",
      "It doesn't open",
      "Other",
    ]);
  });

  it("goes back to its button on Cancel, with nothing sent or read again", async () => {
    await open();
    fill();
    await press("Cancel");
    expect(screen.getByRole("button", { name: "Stop showing it" })).toHaveFocus();
    expect(api.stopShowingWebsite).not.toHaveBeenCalled();
    expect(onReload).not.toHaveBeenCalled();
  });

  it("takes away the link that was read, with the reason and the note, and says so", async () => {
    await open();
    fill();
    await press("Stop showing it");
    expect(api.stopShowingWebsite).toHaveBeenCalledExactlyOnceWith(
      "business-1",
      { website: LINK, reasonCode: "OTHER_BUSINESS", note: NOTE },
      expect.stringMatching(/./),
    );
    expect(onDone).toHaveBeenCalledExactlyOnceWith(
      "Customers no longer see the website. The shop itself stays.",
    );
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
  });

  it.each([
    ["a reason", reasonField, "", "Choose a reason."],
    ["a note", noteField, " short ", "Say why, in at least 10 characters."],
  ])("asks for %s first, on its field", async (_what, field, typed, message) => {
    await open();
    fill();
    fireEvent.change(field(), { target: { value: typed } });
    await press("Stop showing it");
    expect(field()).toHaveFocus();
    expect(field()).toHaveAccessibleDescription(expect.stringContaining(message));
    expect(fieldErrors()).toEqual([message]);
    expect(api.stopShowingWebsite).not.toHaveBeenCalled();
  });

  it("sends the same change and key again when the answer was lost", async () => {
    // API-03: the link may be gone, so a new key could only be refused.
    api.stopShowingWebsite.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await open();
    fill();
    await press("Stop showing it");
    expect(screen.getByRole("alert")).toHaveTextContent("We don't know if it was saved");
    expect(reasonField()).toBeDisabled();
    await press("Try again");
    const [first, second] = api.stopShowingWebsite.mock.calls;
    expect(second).toEqual(first);
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("reads the page again on Cancel after a lost answer, as the link may be gone", async () => {
    api.stopShowingWebsite.mockResolvedValueOnce({ status: "refused", refusal: "unavailable" });
    await open();
    fill();
    await press("Stop showing it");
    await press("Cancel");
    expect(onReload).toHaveBeenCalledTimes(1);
  });

  it.each([
    ["changed" as const, /Customers see another website since you opened this page/],
    ["not-found" as const, /Customers see no website of this business now/],
  ])("offers a reload when it is refused as %s", async (refusal, text) => {
    api.stopShowingWebsite.mockResolvedValueOnce({ status: "refused", refusal });
    await open();
    fill();
    await press("Stop showing it");
    expect(screen.getByRole("alert")).toHaveTextContent(text);
    await press("Reload");
    expect(onReload).toHaveBeenCalledTimes(1);
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
  });

  it("explains a refusal, and sends what is changed after it as a new change", async () => {
    api.stopShowingWebsite.mockResolvedValueOnce({
      status: "refused",
      refusal: "conflict-of-interest",
    });
    await open();
    fill();
    await press("Stop showing it");
    expect(screen.getByRole("alert")).toHaveTextContent("another staff member must do this.");
    expect(noteField()).toHaveValue(NOTE);
    fireEvent.change(noteField(), { target: { value: `${NOTE} Again.` } });
    expect(screen.queryByRole("alert")).not.toBeInTheDocument();
    await press("Stop showing it");
    const [first, second] = api.stopShowingWebsite.mock.calls;
    expect(second[1].note).toBe(`${NOTE} Again.`);
    expect(second[2]).not.toBe(first[2]);
  });

  it("keeps the keyboard while it sends, and a second press sends nothing", async () => {
    let answer: (value: Awaited<ReturnType<typeof api.stopShowingWebsite>>) => void = () => {};
    api.stopShowingWebsite.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    await open();
    fill();
    await press("Stop showing it");
    const sending = screen.getByRole("button", { name: "Saving…" });
    expect(sending).toHaveAttribute("aria-disabled", "true");
    expect(sending).toBeEnabled();
    await press("Saving…");
    expect(api.stopShowingWebsite).toHaveBeenCalledTimes(1);
    await act(async () =>
      answer({ status: "done", value: { businessId: "business-1", version: 8 } }),
    );
    expect(onDone).toHaveBeenCalledTimes(1);
  });

  it("closes when the page reads another link: the reason was about the one before", async () => {
    const { rerender } = await open();
    fill();
    const current = { url: "https://new.example.in", host: "new.example.in" };
    await act(async () => rerender(card(aStaffWebsite({ current }))));
    expect(screen.queryByRole("combobox")).not.toBeInTheDocument();
    await press("Stop showing it");
    expect(noteField()).toHaveValue("");
  });
});
