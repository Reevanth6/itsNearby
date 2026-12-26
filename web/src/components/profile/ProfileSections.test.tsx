import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { serviceArea, storefront } from "@/test/profile";
import { ProfileHours } from "./ProfileHours";
import { ProfileLocation } from "./ProfileLocation";

// ST-042 (SCR-MC-07, 01 §4.6, LOC-05, UX review §13): the profile's hours and location sections.
describe("profile hours", () => {
  it("lists the week, a closed day as Closed", () => {
    const hours = {
      ...storefront().hours,
      regular: storefront().hours.regular.filter((row) => row.dayOfWeek !== 7),
    };
    render(<ProfileHours locale="en" hours={hours} />);

    expect(screen.getByText("Monday").nextSibling).toHaveTextContent("9:00 am – 6:00 pm");
    expect(screen.getByText("Sunday").nextSibling).toHaveTextContent("Closed");
  });

  it("says hours are not provided without weekly hours", () => {
    render(
      <ProfileHours
        locale="kn"
        hours={{ regular: [], special: [], openNow: null, nextChange: null }}
      />,
    );

    expect(screen.getByText("ಸಮಯ ನೀಡಿಲ್ಲ")).toBeInTheDocument();
  });

  it("lists holidays, special hours and emergency-only days with their notes", () => {
    const special = [
      {
        dateFrom: "2026-12-25",
        dateTo: "2026-12-25",
        kind: "CLOSED",
        opensAt: null,
        closesAt: null,
        note: "Christmas",
      },
      {
        dateFrom: "2026-12-31",
        dateTo: "2026-12-31",
        kind: "SPECIAL_HOURS",
        opensAt: "10:00",
        closesAt: "13:30",
        note: null,
      },
      {
        dateFrom: "2027-01-01",
        dateTo: "2027-01-02",
        kind: "EMERGENCY_ONLY",
        opensAt: null,
        closesAt: null,
        note: null,
      },
      {
        dateFrom: "2027-01-03",
        dateTo: "2027-01-03",
        kind: "SPECIAL_HOURS",
        opensAt: null,
        closesAt: null,
        note: null,
      },
    ];
    render(<ProfileHours locale="en" hours={{ ...storefront().hours, special }} />);

    const items = screen.getAllByRole("listitem").map((item) => item.textContent);
    expect(screen.getByRole("heading", { name: "Holidays and special hours" })).toBeInTheDocument();
    expect(items).toEqual([
      "25 Dec: Closed · Christmas",
      "31 Dec: 10:00 am – 1:30 pm",
      "1 Jan – 2 Jan: Emergencies only",
      "3 Jan: Closed",
    ]);
  });

  it("shows a whole day as open 24 hours", () => {
    const regular = [
      { scheduleKind: "OPENING", dayOfWeek: 1, opensAt: "00:00", closesAt: "24:00" },
    ];
    render(<ProfileHours locale="en" hours={{ ...storefront().hours, regular }} />);

    expect(screen.getByText("Open 24 hours")).toBeInTheDocument();
  });
});

describe("profile location (LOC-05)", () => {
  it("shows a storefront's public address", () => {
    render(<ProfileLocation locale="en" branch={storefront()} />);

    expect(screen.getByText("12, 4th Main, Jayanagar")).toBeInTheDocument();
  });

  it("shows a service area's localities and radius, never an address it was given", () => {
    const { container } = render(
      <ProfileLocation
        locale="en"
        branch={serviceArea({
          publicLocation: { lat: 1, lon: 2, addressText: "Private 1st Cross" },
        })}
      />,
    );

    expect(
      screen.getByText("Serves: Jayanagar, JP Nagar, BTM Layout, Banashankari"),
    ).toBeInTheDocument();
    expect(screen.getByText("Up to about 6 km away")).toBeInTheDocument();
    expect(container).not.toHaveTextContent("Private 1st Cross");
  });

  it("shows a hybrid's address and the areas it also serves", () => {
    render(
      <ProfileLocation
        locale="kn"
        branch={storefront({
          locationType: "HYBRID",
          serviceArea: { summary: "Jayanagar", localityNames: ["Jayanagar"] },
        })}
      />,
    );

    expect(screen.getByText("12, 4th Main, Jayanagar")).toBeInTheDocument();
    expect(screen.getByText("ಈ ಪ್ರದೇಶಗಳಿಗೂ ಸೇವೆ: Jayanagar")).toBeInTheDocument();
    expect(screen.queryByText(/ಕಿ.ಮೀ./)).not.toBeInTheDocument();
  });

  it("shows nothing without an address or an area, or with an area of no localities", () => {
    const { container } = render(
      <ProfileLocation
        locale="en"
        branch={storefront({ publicLocation: { lat: 1, lon: 2, addressText: null } })}
      />,
    );
    expect(container).toBeEmptyDOMElement();

    render(
      <ProfileLocation
        locale="en"
        branch={serviceArea({ serviceArea: { summary: "", localityNames: [] } })}
      />,
    );
    expect(screen.queryByText(/Serves/)).not.toBeInTheDocument();
  });
});

describe("where a PG is (ST-114, DEC-091 item 4)", () => {
  const area = { summary: "Koramangala", localityNames: ["Koramangala"] };

  it("that shows no address says its locality, and to call for the rest", () => {
    render(
      <ProfileLocation
        locale="en"
        branch={{ ...serviceArea({ isStay: true, serviceArea: area }) }}
      />,
    );
    expect(screen.getByText("In Koramangala. Call for the address.")).toBeVisible();
    expect(screen.queryByText(/Serves|km/)).toBeNull();
  });

  it("still says to call without a locality", () => {
    for (const serviceAreaOf of [{ summary: "", localityNames: [] }, undefined]) {
      const branch = serviceArea({ isStay: true, serviceArea: serviceAreaOf });
      const { unmount } = render(<ProfileLocation locale="en" branch={branch} />);
      expect(screen.getByText("Call for the address")).toBeVisible();
      unmount();
    }
  });

  it("without a number says its locality alone, or nothing (BUG-035)", () => {
    const noPhone = { isStay: true, hasPhone: false };
    const { container, rerender } = render(
      <ProfileLocation locale="en" branch={serviceArea({ ...noPhone, serviceArea: area })} />,
    );
    expect(container).toHaveTextContent(/^Koramangala$/);
    rerender(
      <ProfileLocation locale="en" branch={serviceArea({ ...noPhone, serviceArea: undefined })} />,
    );
    expect(container).toBeEmptyDOMElement();
  });

  it("that shows its address does, as any shop, and never asks to call for one", () => {
    const { container } = render(
      <ProfileLocation
        locale="en"
        branch={storefront({ isStay: true, publicLocation: undefined })}
      />,
    );
    expect(container).toBeEmptyDOMElement();
    render(<ProfileLocation locale="en" branch={storefront({ isStay: true })} />);
    expect(screen.getByText(storefront().publicLocation!.addressText!)).toBeVisible();
  });
});
