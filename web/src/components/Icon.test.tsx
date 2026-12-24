import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { CategoryShortcuts } from "./CategoryShortcuts";
import { clusterIcon } from "./Icon";

describe("the icons (ST-097b)", () => {
  it("give each home cluster its own, and any other the shop", () => {
    expect(clusterIcon("BEAUTY_WELLNESS")).toBe("sparkle");
    expect(clusterIcon("PETS")).toBe("shop");
  });

  it("are never read out: a tile is named by its words alone", () => {
    const value = [{ code: "HOME_SERVICES", name: "Home services", isRestricted: false }];
    const { container } = render(
      <CategoryShortcuts locale="en" clusters={{ status: "found", value }} />,
    );

    expect(screen.getByRole("link", { name: "Home services" })).toBeVisible();
    expect(container.querySelectorAll('svg[aria-hidden="true"]')).toHaveLength(2);
  });
});
