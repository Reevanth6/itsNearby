import { fireEvent, screen, waitFor, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Fix } from "@/lib/geolocation";
import type { SavedPlace } from "@/lib/location";
import { fieldErrors } from "@/test/field-errors";
import {
  chip,
  home,
  hsrLayout,
  koramangala,
  openPicker,
  remember,
  remembered,
  richmondTown,
  typeArea,
} from "@/test/location";

// The picker's saved places (SavedPlaces.tsx), through the chip as visitors reach them.

const api = vi.hoisted(() => ({
  MAX_LOCALITY_QUERY_LENGTH: 60,
  getApproximateArea: vi.fn(),
  searchLocalities: vi.fn(),
  reverseGeocode: vi.fn(),
}));
vi.mock("@/lib/location-api", () => api);

const geolocation = vi.hoisted(() => ({ currentFix: vi.fn<() => Promise<Fix>>() }));
vi.mock("@/lib/geolocation", () => geolocation);

beforeEach(() => {
  localStorage.clear();
  sessionStorage.clear();
  api.getApproximateArea.mockResolvedValue(richmondTown);
  api.searchLocalities.mockResolvedValue([koramangala]);
  api.reverseGeocode.mockResolvedValue({
    localityId: koramangala.id,
    localityName: "Koramangala",
    isInServiceRegion: true,
  });
  geolocation.currentFix.mockResolvedValue({
    point: { lat: 12.935, lon: 77.624 },
    isApproximate: false,
  });
});

describe("saved places (LOC-02, guests)", () => {
  async function openWithKoramangalaChosen() {
    await openPicker();
    typeArea("kora");
    fireEvent.click(await screen.findByRole("button", { name: "Koramangala" }));
    fireEvent.click(chip());
  }

  function save(label: "Home" | "Work" | "Other", name?: string) {
    fireEvent.click(screen.getByRole("radio", { name: label }));
    if (name !== undefined)
      fireEvent.change(screen.getByRole("textbox", { name: "Name" }), { target: { value: name } });
    fireEvent.click(screen.getByRole("button", { name: "Save place" }));
  }

  function others(count: number): SavedPlace[] {
    return Array.from({ length: count }, (_, n) => ({
      ...home,
      id: `place-${n}`,
      label: "OTHER" as const,
      customName: `Place ${n}`,
    }));
  }

  function savedList() {
    return within(screen.getByRole("region", { name: "Saved places" }));
  }

  it("saves the chosen locality as Home and lists it with its area", async () => {
    await openWithKoramangalaChosen();
    expect(screen.getByRole("group", { name: "Save Koramangala as" })).toBeVisible();

    save("Home");

    expect(screen.getByText("Saved “Home”.")).toHaveClass("muted");
    expect(savedList().getByRole("button", { name: "Home · Koramangala" })).toBeVisible();
    expect(remembered().savedPlaces).toEqual([
      expect.objectContaining({
        label: "HOME",
        customName: null,
        point: { lat: 12.935, lon: 77.624 },
        localityId: koramangala.id,
        localityName: "Koramangala",
      }),
    ]);
  });

  it("saves an Other place under the name typed, which it needs", async () => {
    await openWithKoramangalaChosen();

    save("Other", "  ");
    const nameBox = screen.getByRole("textbox", { name: "Name" });
    expect(fieldErrors()).toEqual(["Enter a name for this place."]);
    expect(nameBox).toBeInvalid();
    expect(nameBox).toHaveAccessibleDescription("Enter a name for this place.");
    expect(nameBox).toHaveFocus();
    fireEvent.change(nameBox, { target: { value: "G" } });
    expect(fieldErrors()).toEqual([]);

    save("Other", " Gym ");
    expect(fieldErrors()).toEqual([]);
    expect(screen.getByText("Saved “Gym”.")).toBeVisible();
    expect(screen.getByRole("textbox", { name: "Name" })).toHaveValue("");
    expect(screen.getByRole("textbox", { name: "Name" })).toHaveAttribute("aria-invalid", "false");
    expect(screen.getByRole("textbox", { name: "Name" })).toHaveAttribute("maxLength", "40");
    expect(savedList().getByRole("button", { name: "Gym · Koramangala" })).toBeVisible();
  });

  it("refuses a name another place has", async () => {
    remember(null, [{ ...home, id: "gym", label: "OTHER", customName: "Gym" }]);
    await openWithKoramangalaChosen();

    save("Other", "gym");

    expect(fieldErrors()).toEqual(["You already have a place called “gym”."]);
    expect(screen.getByRole("textbox", { name: "Name" })).toHaveFocus();
    fireEvent.change(screen.getByRole("textbox", { name: "Name" }), { target: { value: "gym 2" } });
    expect(fieldErrors()).toEqual([]);
  });

  it("keeps at most 10 places", async () => {
    remember(null, others(10));
    await openWithKoramangalaChosen();

    save("Work");

    expect(
      screen.getByText("You can save up to 10 places. Remove one to add another."),
    ).toHaveClass("error");
  });

  it("checks the limit against what storage holds now, not the list shown (CS-47)", async () => {
    remember(null, others(9));
    await openWithKoramangalaChosen();
    // Another tab saves a tenth place; this tab hasn't heard yet.
    remember(remembered().lastUsed, others(10));

    save("Other", "Gym");

    expect(
      screen.getByText("You can save up to 10 places. Remove one to add another."),
    ).toBeVisible();
    expect(screen.getByRole("textbox", { name: "Name" })).toHaveAttribute("aria-invalid", "false");
    expect(remembered().savedPlaces).toHaveLength(10);
    // The tenth place, read with the refusal, is listed with it.
    expect(savedList().getByRole("button", { name: /^Place 9/ })).toBeVisible();
  });

  it("saves a fix with no area", async () => {
    await openPicker();
    fireEvent.click(screen.getByRole("button", { name: "Use current location" }));
    await waitFor(() => expect(chip()).toHaveAccessibleName(/Current location/));
    fireEvent.click(chip());

    expect(screen.getByRole("group", { name: "Save Current location as" })).toBeVisible();
    save("Work");

    expect(savedList().getByRole("button", { name: "Work" })).toBeVisible();
  });

  it("uses a saved place without changing the others (AC-LOC-02)", async () => {
    const work: SavedPlace = {
      ...home,
      id: "place-work",
      label: "WORK",
      customName: null,
      localityName: "Whitefield",
    };
    remember(hsrLayout, [home, work]);
    await openPicker();

    fireEvent.click(savedList().getByRole("button", { name: "Work · Whitefield" }));

    expect(chip()).toHaveAccessibleName("Work, search location");
    expect(remembered().savedPlaces).toEqual([home, work]);
    expect(remembered().lastUsed).toMatchObject({
      source: "SAVED",
      place: { label: "WORK", customName: null },
      point: work.point,
    });
  });

  it("uses an Other place by its name", async () => {
    remember(hsrLayout, [
      { ...home, id: "gym", label: "OTHER", customName: "Gym", localityName: null },
    ]);
    await openPicker();

    fireEvent.click(savedList().getByRole("button", { name: "Gym" }));

    expect(chip()).toHaveAccessibleName("Gym, search location");
  });

  it("offers nothing to save for a saved place: it is saved already", async () => {
    remember({ ...hsrLayout, source: "SAVED", place: { label: "HOME", customName: null } }, [home]);

    await openPicker();

    expect(screen.queryByRole("button", { name: "Save place" })).not.toBeInTheDocument();
    expect(savedList().getByRole("button", { name: "Home · HSR Layout" })).toBeVisible();
  });

  it("removes a place", async () => {
    remember(hsrLayout, [home]);
    await openPicker();

    fireEvent.click(screen.getByRole("button", { name: "Remove Home" }));

    expect(screen.queryByRole("button", { name: /Home/ })).not.toBeInTheDocument();
    expect(remembered().savedPlaces).toEqual([]);
  });

  it("is in Kannada on the Kannada site", async () => {
    remember(hsrLayout, [home]);
    await openPicker("kn");

    expect(screen.getByRole("region", { name: "ಉಳಿಸಿದ ಸ್ಥಳಗಳು" })).toBeVisible();
    expect(screen.getByRole("group", { name: "HSR Layout ಅನ್ನು ಹೀಗೆ ಉಳಿಸಿ" })).toBeVisible();
    expect(screen.getByRole("button", { name: "ಮನೆ ತೆಗೆದುಹಾಕಿ" })).toBeVisible();
  });
});
