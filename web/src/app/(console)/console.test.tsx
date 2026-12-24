import { render, screen } from "@testing-library/react";
import { isValidElement, type ReactElement } from "react";
import { describe, expect, it } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import AdminHome from "./admin/page";
import ConsoleLayout, { metadata } from "./layout";

// The provider home is tested with its page in components/provider/ProviderHome.test.tsx.
describe("provider and admin consoles (ARC-07.3)", () => {
  it("uses its own English root layout", () => {
    const html = ConsoleLayout({ children: <p>console</p> });

    expect(isValidElement(html)).toBe(true);
    expect((html as ReactElement<{ lang: string }>).props.lang).toBe("en");
    expect(metadata.title).toBe(`${BRAND_NAME} for businesses`);
  });

  it("admin home lists the verification queue", () => {
    render(<AdminHome />);

    expect(screen.getByRole("heading", { name: "Admin console" })).toBeVisible();
    expect(screen.getByText("Verification queue (claims)")).toBeVisible();
  });

  it("admin home links to the branches to check (ST-051 slice 5, UX §29)", () => {
    render(<AdminHome />);

    expect(
      screen.getByRole("link", { name: "Branches to check (shop locations and phone changes)" }),
    ).toHaveAttribute("href", "/admin/branches");
  });
});
