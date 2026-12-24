import { render } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { usePageTitle } from "./ProviderParts";

// UX §26 U19: each provider page names itself in the tab, and gives the old title back.

function Titled({ title }: { title: string }) {
  usePageTitle(title);
  return null;
}

describe("usePageTitle", () => {
  it("sets the page's title, follows a change, and puts the old one back", () => {
    document.title = `${BRAND_NAME} for businesses`;
    const { rerender, unmount } = render(<Titled title={`Overview – Meera – ${BRAND_NAME}`} />);
    expect(document.title).toBe(`Overview – Meera – ${BRAND_NAME}`);
    rerender(<Titled title={`Business profile – Meera – ${BRAND_NAME}`} />);
    expect(document.title).toBe(`Business profile – Meera – ${BRAND_NAME}`);
    unmount();
    expect(document.title).toBe(`${BRAND_NAME} for businesses`);
  });
});
