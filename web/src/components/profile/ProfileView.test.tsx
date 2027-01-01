import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { serviceArea, storefront } from "@/test/profile";
import { ProfileView } from "./ProfileView";

// ST-042 (design §3, SCR-MC-07, V2-LIF-03.1, PROV-01, UX-WEB-04): the profile's content and states.
const openNowProps = vi.hoisted(() => [] as unknown[]);
vi.mock("./OpenNowLine", () => ({
  OpenNowLine: (props: unknown) => {
    openNowProps.push(props);
    return <p>open-now line</p>;
  },
}));

describe("profile view", () => {
  it("shows the name, business, categories, verified badge, actions and sections", () => {
    render(
      <ProfileView
        locale="en"
        branch={storefront({ name: "Jayanagar" })}
        actions={<p>actions</p>}
      />,
    );

    // DEC-084: whose shop it is comes first, then the branch its owner named by the area.
    expect(screen.getByRole("heading", { level: 1, name: "Sharma Hardware" })).toBeInTheDocument();
    expect(screen.getByText("Jayanagar")).toBeInTheDocument();
    expect(screen.getByText("Hardware shop")).toBeInTheDocument();
    expect(screen.getByText("Verified business")).toBeInTheDocument();
    // BUG-101: what it means, beside it, and one tap to the whole of it.
    expect(screen.getByText(/^We checked who runs it, not its trade licences/)).toBeVisible();
    expect(screen.getByRole("link", { name: "What this means" })).toHaveAttribute(
      "href",
      "/en/legal/verified-business",
    );
    expect(screen.getByText("actions")).toBeInTheDocument();
    expect(screen.getByText("Pipes, taps and fittings.")).toBeInTheDocument();
    expect(screen.getByText("12, 4th Main, Jayanagar")).toBeInTheDocument();
    expect(screen.queryByRole("status")).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: /Claim it/ })).not.toBeInTheDocument();
  });

  it("leaves out the business name when it is the branch's, the badge when unverified", () => {
    render(
      <ProfileView
        locale="en"
        branch={storefront({ isVerifiedProvider: false, description: null })}
      />,
    );

    expect(screen.getAllByText("Sharma Hardware")).toHaveLength(1);
    expect(screen.queryByText("Verified business")).not.toBeInTheDocument();
    expect(screen.queryByRole("link", { name: "What this means" })).toBeNull();
  });

  it("passes the open-now line only the hours and live status (UX-WEB-04)", () => {
    openNowProps.length = 0;
    render(<ProfileView locale="en" branch={serviceArea()} />);

    expect(openNowProps).toHaveLength(1);
    expect(openNowProps[0]).toEqual({
      locale: "en",
      branch: { hours: serviceArea().hours, liveStatus: undefined },
      isBusinessClosed: false,
    });
  });

  it("shows a permanently closed business's banner", () => {
    render(
      <ProfileView locale="en" branch={storefront({ operationalStatus: "PERMANENTLY_CLOSED" })} />,
    );

    expect(screen.getByRole("status")).toHaveTextContent(
      "Permanently closedThis business has closed, so calls and directions are turned off.",
    );
  });

  it("marks a temporarily closed business in Kannada", () => {
    render(
      <ProfileView locale="kn" branch={storefront({ operationalStatus: "TEMPORARILY_CLOSED" })} />,
    );

    expect(screen.getByRole("status")).toHaveTextContent("ತಾತ್ಕಾಲಿಕವಾಗಿ ಮುಚ್ಚಲಾಗಿದೆ");
  });

  it("marks an unmanaged listing, hides live status, offers the claim (V2-LIF-03.1)", () => {
    openNowProps.length = 0;
    const live = {
      status: "AVAILABLE" as const,
      isCurrent: true,
      setAt: "2026-12-14T09:00:00Z",
      expiresAt: "2026-12-14T11:00:00Z",
    };
    render(
      <ProfileView
        locale="en"
        branch={storefront({ managementStatus: "UNMANAGED", liveStatus: live })}
      />,
    );

    expect(
      screen.getByText(
        `This business isn't currently managed on ${BRAND_NAME}. Details may be out of date.`,
      ),
    ).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Is this your business? Claim it" })).toHaveAttribute(
      "href",
      "/en/for-business",
    );
    expect(openNowProps[0]).toMatchObject({ branch: { liveStatus: undefined } });
  });

  it("passes a managed listing's live status on", () => {
    openNowProps.length = 0;
    const live = {
      status: "BUSY" as const,
      isCurrent: true,
      setAt: "2026-12-14T09:00:00Z",
      expiresAt: "2026-12-14T11:00:00Z",
    };
    render(<ProfileView locale="en" branch={storefront({ liveStatus: live })} />);

    expect(openNowProps[0]).toMatchObject({ branch: { liveStatus: live } });
  });
});
