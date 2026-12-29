import { act, fireEvent, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { t } from "@/lib/i18n";
import type { NewReport, ReportAnswer, ReportReason } from "@/lib/report";
import { ReportForm } from "./ReportForm";

// SCR-MC-11 (ST-071 design §1, DEC-093): two taps, words where they are needed, and what happens
// next, told truthfully.

const api = vi.hoisted(() => ({
  sendReport: vi.fn<(report: NewReport) => Promise<ReportAnswer>>(),
}));
vi.mock("@/lib/report", async (original) => ({
  ...(await original<typeof import("@/lib/report")>()),
  ...api,
}));

const REASONS: ReportReason[] = [
  "WRONG_PHONE",
  "WRONG_HOURS",
  "PERMANENTLY_CLOSED",
  "SUSPICIOUS_BEHAVIOR",
  "OTHER",
];
const show = (canShopAnswer = true) =>
  render(
    <ReportForm
      locale="en"
      target={{ branchId: "branch-1" }}
      choices={REASONS.map((reason) => ({ reason, label: t("en", `report.${reason}`) }))}
      canShopAnswer={canShopAnswer}
      about="Ceiling fan, Ravi Electricals"
      back={{ href: "/en/b/ravi", name: "Ravi Electricals" }}
    />,
  );
const choose = (label: string) => fireEvent.click(screen.getByLabelText(label));
const write = (label: string | RegExp, value: string) =>
  fireEvent.change(screen.getByLabelText(label), { target: { value } });
const send = () => act(async () => fireEvent.click(screen.getByRole("button")));

beforeEach(() => {
  api.sendReport.mockReset().mockResolvedValue({ status: "taken", isShopAsked: true });
});

describe("the report", () => {
  it("is chosen and sent, with words only if there are any", async () => {
    show();
    expect(screen.getByText("Ceiling fan, Ravi Electricals")).toBeVisible();
    expect(screen.queryByRole("textbox")).toBeNull();
    choose("The phone number");
    expect(screen.getByText(/The shop is told what is wrong, and never who said it/)).toBeVisible();
    expect(screen.getByRole("textbox")).toHaveAccessibleDescription(/Only the shop’s number/);
    write("What should it be? (optional)", "  98450 12345 ");

    await send();

    expect(api.sendReport).toHaveBeenCalledExactlyOnceWith({
      branchId: "branch-1",
      reason: "WRONG_PHONE",
      details: "98450 12345",
    });
    expect(screen.getByRole("heading", { name: "Thank you" })).toHaveFocus();
    expect(screen.getByText("We asked the shop to check its phone number.")).toBeVisible();
    expect(screen.getByText(/answer in 3 days, our team looks at it/)).toBeVisible();
    expect(screen.getByRole("link", { name: "Back to Ravi Electricals" })).toHaveAttribute(
      "href",
      "/en/b/ravi",
    );
  });

  it("asks for words right under the choice, and keeps them when another is chosen", () => {
    show();
    choose("The opening hours");
    const boxAfter = (label: string) =>
      within(screen.getByLabelText(label).closest("div")!).queryByRole("textbox");
    fireEvent.change(boxAfter("The opening hours")!, { target: { value: "Shut on Sunday" } });
    choose("The phone number");
    expect(boxAfter("The opening hours")).toBeNull();
    expect(boxAfter("The phone number")).toHaveValue("Shut on Sunday");
  });

  it("needs a choice, and says so at the choices", async () => {
    show();
    await send();
    expect(api.sendReport).not.toHaveBeenCalled();
    // On each choice: a phone's screen reader doesn't read a group's description (BUG-050).
    for (const choice of screen.getAllByRole("radio"))
      expect(choice).toHaveAccessibleDescription("Choose what is wrong.");
    expect(screen.getByLabelText("The phone number")).toHaveFocus();
    choose("The opening hours");
    expect(screen.queryByRole("alert")).toBeNull();
    await send();
    expect(api.sendReport).toHaveBeenCalledWith({ branchId: "branch-1", reason: "WRONG_HOURS" });
  });

  it.each(["This may be a fraud", "Something else"])(
    "%s needs words, and only the team reads them",
    async (label) => {
      api.sendReport.mockResolvedValue({ status: "taken", isShopAsked: false });
      show();
      choose(label);
      expect(screen.getByText(/Only our team reads this. The shop isn’t told/)).toBeVisible();
      write("What happened?", " too few ");
      await send();
      expect(api.sendReport).not.toHaveBeenCalled();
      const words = screen.getByLabelText("What happened?");
      expect(words).toHaveFocus();
      expect(words).toBeInvalid();
      expect(words).toHaveAccessibleDescription(/in 10 to 500 characters/);

      write("What happened?", "They never came.");
      await send();
      expect(screen.getByText("Our team looks at it.")).toBeVisible();
      expect(screen.getByText(/The shop isn’t told/)).toBeVisible();
    },
  );

  it("never says that a shop is asked about a fraud, whatever the answer says", async () => {
    show();
    choose("This may be a fraud");
    write("What happened?", "They never came.");
    await send();
    expect(screen.getByText("Our team looks at it.")).toBeVisible();
  });

  it("doesn't say that the shop is told when nobody can answer for it", async () => {
    api.sendReport.mockResolvedValue({ status: "taken", isShopAsked: false });
    show(false);
    choose("It has closed for good");
    expect(screen.getByText(/The shop isn’t told/)).toBeVisible();
    expect(screen.getByLabelText("Anything that helps us? (optional)")).toBeVisible();
    await send();
    expect(screen.getByText("Our team looks at it.")).toBeVisible();
  });

  it.each<[ReportAnswer, RegExp]>([
    [{ status: "gone" }, /no longer listed/],
    [{ status: "limited" }, /try again tomorrow/],
    [{ status: "offline" }, /Check your connection/],
    [{ status: "failed" }, /Something went wrong/],
  ])("keeps what was written when it couldn't be sent: %j", async (answer, words) => {
    api.sendReport.mockResolvedValue(answer);
    show();
    choose("The phone number");
    write("What should it be? (optional)", "98450 12345");
    await send();
    expect(screen.getByRole("alert")).toHaveTextContent(words);
    expect(screen.getByRole("textbox")).toHaveValue("98450 12345");
  });

  it("is sent once, however often it is pressed", async () => {
    let finish: (answer: ReportAnswer) => void = () => undefined;
    api.sendReport.mockReturnValue(new Promise((resolve) => (finish = resolve)));
    show();
    choose("The phone number");
    await send();
    expect(screen.getByRole("button", { name: "Sending…" })).toHaveAttribute("aria-disabled");
    await send();
    await act(async () => finish({ status: "taken", isShopAsked: true }));
    expect(api.sendReport).toHaveBeenCalledOnce();
  });

  it("leaves for the page, and to the complaint form for what is about oneself", () => {
    show();
    expect(screen.getByRole("link", { name: "Cancel" })).toHaveAttribute("href", "/en/b/ravi");
    expect(screen.getByRole("link", { name: "Use the complaint form" })).toHaveAttribute(
      "href",
      "/en/grievance",
    );
  });
});
