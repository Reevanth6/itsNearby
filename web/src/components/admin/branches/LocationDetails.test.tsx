import { render, screen, within } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { aLocation } from "./fixtures";
import { LocationChanges, LocationTable } from "./LocationDetails";

// ST-051 slice 5 (UX §29, ADR-13, security S-20): two points as text, side by side, each with a
// link to OpenStreetMap's own site, and the recent changes.

function rowOf(name: string): HTMLElement {
  return screen.getByRole("rowheader", { name }).closest("tr") as HTMLElement;
}

describe("LocationTable", () => {
  it("compares the current and the proposed location", () => {
    render(<LocationTable item={aLocation()} />);
    expect(
      screen.getByRole("table", { name: "The current and the proposed location" }),
    ).toBeVisible();
    expect(screen.getByRole("columnheader", { name: "Current location" })).toBeVisible();
    expect(
      within(rowOf("Address"))
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual(["12 4th Block", "5 MG Road"]);
    expect(within(rowOf("Locality")).getByText("Ashok Nagar")).toBeVisible();
    expect(within(rowOf("Pincode")).getByText("560011")).toBeVisible();
    expect(within(rowOf("Coordinates")).getByText("12.97161, 77.59456")).toBeVisible();
    expect(within(rowOf("Source")).getByText("Owner's phone GPS (±12 m)")).toBeVisible();
    expect(screen.getByText("The proposed location is 5.2 km from the current one.")).toBeVisible();
  });

  // S-20: numbers only, a new tab, noopener noreferrer, and the visible text is the name.
  it("links each point to OpenStreetMap in a new tab, without a referrer", () => {
    render(<LocationTable item={aLocation()} />);
    const current = screen.getByRole("link", {
      name: "Open the current location in OpenStreetMap (opens in a new tab)",
    });
    expect(current).toHaveAttribute(
      "href",
      "https://www.openstreetmap.org/?mlat=12.92500&mlon=77.59380#map=18/12.92500/77.59380",
    );
    expect(current).toHaveAttribute("target", "_blank");
    expect(current).toHaveAttribute("rel", "noopener noreferrer");
    const proposed = screen.getByRole("link", {
      name: "Open the proposed location in OpenStreetMap (opens in a new tab)",
    });
    expect(proposed).toHaveAttribute(
      "href",
      "https://www.openstreetmap.org/?mlat=12.97161&mlon=77.59456#map=18/12.97161/77.59456",
    );
    expect(proposed).toHaveAttribute("rel", "noopener noreferrer");
    expect(proposed.getAttribute("href")).not.toContain("MG");
  });

  it("shows None for a point that isn't there, with no link and no distance", () => {
    render(
      <LocationTable
        item={aLocation({
          current: null,
          distanceMetres: null,
          proposed: {
            ...aLocation().proposed!,
            addressText: null,
            localityName: null,
            pincode: null,
          },
        })}
      />,
    );
    expect(
      within(rowOf("Address"))
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual(["None", "None"]);
    expect(within(rowOf("Locality")).getAllByText("None")).toHaveLength(2);
    expect(within(rowOf("Pincode")).getAllByText("None")).toHaveLength(2);
    expect(within(rowOf("Map")).getAllByRole("link")).toHaveLength(1);
    expect(within(rowOf("Map")).getByText("None")).toBeVisible();
    expect(screen.queryByText(/from the current one/)).not.toBeInTheDocument();
  });
});

describe("LocationTable without a proposed point", () => {
  it("shows None and no link in the proposed column", () => {
    render(<LocationTable item={aLocation({ proposed: null, distanceMetres: null })} />);
    expect(within(rowOf("Coordinates")).getAllByRole("cell")[1]).toHaveTextContent("None");
    expect(within(rowOf("Source")).getAllByRole("cell")[1]).toHaveTextContent("None");
    expect(
      screen.queryByRole("link", { name: /proposed location in OpenStreetMap/ }),
    ).not.toBeInTheDocument();
    expect(screen.getByRole("link", { name: /current location in OpenStreetMap/ })).toBeVisible();
  });
});

describe("LocationChanges", () => {
  it("lists the last changes with who made them, by role only (S-17)", () => {
    render(
      <LocationChanges
        item={aLocation({
          recentChanges: [
            aLocation().recentChanges[0],
            {
              occurredAt: "2026-12-10T06:30:00Z",
              source: "GEOCODED_ADDRESS",
              movedMetres: null,
              reason: null,
              actorRole: "OWNER",
            },
            {
              occurredAt: "2026-12-01T06:30:00Z",
              source: "OWNER_GPS",
              movedMetres: 40,
              reason: "CHANGE_LIMIT",
              actorRole: "NONE",
            },
          ],
        })}
      />,
    );
    expect(screen.getByRole("table", { name: "The last 5 location changes" })).toBeVisible();
    const rows = screen.getAllByRole("row").slice(1);
    expect(
      within(rows[0])
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual([
      "Owner's phone GPS",
      "5.2 km",
      "Moved far from the current location",
      "A branch manager",
    ]);
    expect(
      within(rows[1])
        .getAllByRole("cell")
        .map((cell) => cell.textContent),
    ).toEqual(["Looked up from the address", "Not measured", "None", "The owner"]);
    expect(within(rows[2]).getByText("No role now")).toBeVisible();
    expect(within(rows[2]).getByText("4th location change in 30 days")).toBeVisible();
  });

  it("says None when there is no change", () => {
    render(<LocationChanges item={aLocation({ recentChanges: [] })} />);
    expect(screen.getByRole("heading", { name: "Recent location changes" })).toBeVisible();
    expect(screen.getByText("None")).toBeVisible();
    expect(screen.queryByRole("table")).not.toBeInTheDocument();
  });
});
