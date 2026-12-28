import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { PhoneChanges, PhonesTable } from "./ContactDetails";
import { aContact } from "./fixtures";

// ST-051 slice 5 (UX §29): the phones customers see now, and the phones each change replaced.

describe("PhonesTable", () => {
  it("lists the phones customers see now", () => {
    render(<PhonesTable item={aContact({ phones: ["+919800000004", "+919800000005"] })} />);
    expect(screen.getByRole("table", { name: "The phones customers see now" })).toBeVisible();
    expect(screen.getByRole("cell", { name: "+919800000004" })).toBeVisible();
    expect(screen.getByRole("cell", { name: "+919800000005" })).toBeVisible();
  });

  it("says None when no phone is shown", () => {
    render(<PhonesTable item={aContact({ phones: [] })} />);
    expect(screen.getByRole("cell", { name: "None" })).toBeVisible();
  });
});

describe("PhoneChanges", () => {
  it("lists each change with the phones before it, and who made it by role only (S-17)", () => {
    render(
      <PhoneChanges
        item={aContact({
          recentChanges: [
            {
              occurredAt: "2026-12-17T04:00:00Z",
              previousPhones: ["+919800000003", "+919800000002"],
              actorRole: "BRANCH_MANAGER",
            },
            { occurredAt: "2026-12-12T04:00:00Z", previousPhones: [], actorRole: "OWNER" },
          ],
        })}
      />,
    );
    expect(screen.getByRole("table", { name: "The last 5 phone changes" })).toBeVisible();
    const rows = screen.getAllByRole("row").slice(1);
    expect(
      within(rows[0])
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual(["+919800000003, +919800000002", "A branch manager"]);
    expect(
      within(rows[1])
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual(["No longer kept", "The owner"]); // after 90 days (BUG-065)
  });

  it("says None when there is no change", () => {
    render(<PhoneChanges item={aContact({ recentChanges: [] })} />);
    expect(screen.getByText("None")).toBeVisible();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });
});
