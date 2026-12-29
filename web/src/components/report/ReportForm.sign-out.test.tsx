import { fireEvent, render, screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { FRAUD } from "@/lib/report";
import { signedIn } from "@/test/consents";
import { become, GUEST, startAs } from "@/test/session-store";
import { ReportForm } from "./ReportForm";

// BUG-052, security review S-1: a report half written isn't left for the next person.
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

it("keeps the words at a sign-in, and begins anew once that person has signed out", () => {
  startAs(GUEST);
  render(
    <ReportForm
      locale="en"
      target={{ branchId: "branch-1" }}
      choices={[{ reason: FRAUD, label: "This may be a fraud" }]}
      canShopAnswer
      about="Sharma Hardware"
      back={{ href: "/en", name: "Sharma Hardware" }}
    />,
  );
  fireEvent.click(screen.getByRole("radio"));
  fireEvent.change(screen.getByRole("textbox"), { target: { value: "They took my deposit." } });

  become(signedIn("asha"));
  expect(screen.getByRole("textbox")).toHaveValue("They took my deposit.");

  become(GUEST);
  expect(screen.getByRole("radio")).not.toBeChecked();
  expect(screen.queryByRole("textbox")).toBeNull();
});
