import { render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import { SiteFooter } from "./SiteFooter";

const nav = vi.hoisted(() => ({ path: "/en" }));
vi.mock("next/navigation", () => ({ usePathname: () => nav.path }));

// BUG-052 (LEG-01, LEG-04): the way from every customer page to the legal pages and the form.

const linksOf = (label: string) =>
  within(within(screen.getByRole("contentinfo")).getByRole("navigation", { name: label }))
    .getAllByRole("link")
    .map((link) => [link.textContent, link.getAttribute("href")]);

/** The links that open in a tab of their own. */
const inNewTab = () =>
  screen
    .getAllByRole("link")
    .filter((link) => link.getAttribute("target") === "_blank")
    .map((link) => link.textContent);

beforeEach(() => {
  nav.path = "/en";
});

describe("SiteFooter", () => {
  it("links the legal pages, the form, who runs it and how results are ordered", () => {
    render(<SiteFooter locale="en" />);

    expect(linksOf("Legal")).toEqual([
      ["Terms of Use", "/en/legal/terms"],
      ["Privacy Notice", "/en/legal/privacy"],
      ["Grievance Officer", "/en/legal/grievance-officer"],
      ["Raise or check a grievance", "/en/grievance"],
      // BUG-098, BUG-099.
      ["About and contact", "/en/legal/about"],
      ["How results are ordered", "/en/legal/how-results-are-ordered"],
    ]);
    expect(screen.queryByText("These pages are in English.")).toBeNull();
    expect(inNewTab()).toEqual([]);
  });

  it.each(["/en/signin", "/en/b/ravi/report", "/en/b/ravi/o/tap-1/report"])(
    "opens them beside %s, so what was typed there stays",
    (path) => {
      nav.path = path;
      render(<SiteFooter locale="en" />);

      expect(inNewTab()).toHaveLength(6);
      for (const link of screen.getAllByRole("link"))
        expect(link).toHaveAttribute("rel", "noopener noreferrer");
    },
  );

  it("doesn't open the complaint page beside itself", () => {
    nav.path = "/en/grievance";
    render(<SiteFooter locale="en" />);

    expect(inNewTab()).toEqual([
      "Terms of Use",
      "Privacy Notice",
      "Grievance Officer",
      "About and contact",
      "How results are ordered",
    ]);
  });

  it("BUG-098: ends with the line that names the company", () => {
    render(<SiteFooter locale="en">Run by Example Services</SiteFooter>);

    expect(screen.getByRole("contentinfo").lastElementChild).toHaveTextContent(
      "Run by Example Services",
    );
  });

  it("says them in Kannada, and that the pages behind them are in English (DEC-047)", () => {
    render(<SiteFooter locale="kn" />);

    expect(screen.getByText("ಈ ಪುಟಗಳು ಇಂಗ್ಲಿಷ್‌ನಲ್ಲಿವೆ.")).toBeVisible();
    expect(linksOf("ಕಾನೂನು ಮಾಹಿತಿ").map(([text]) => text)).toEqual([
      "ಬಳಕೆಯ ನಿಯಮಗಳು",
      "ಗೌಪ್ಯತಾ ಸೂಚನೆ",
      "ಕುಂದುಕೊರತೆ ಅಧಿಕಾರಿ",
      "ದೂರು ಸಲ್ಲಿಸಿ ಅಥವಾ ದೂರಿನ ಸ್ಥಿತಿ ನೋಡಿ",
      "ನಮ್ಮ ಬಗ್ಗೆ ಮತ್ತು ಸಂಪರ್ಕ",
      "ಫಲಿತಾಂಶಗಳ ಕ್ರಮ ಹೇಗೆ",
    ]);
    for (const link of screen.getAllByRole("link")) {
      expect(link).toHaveAttribute("href", expect.stringMatching(/^\/en\//));
      expect(link).toHaveAttribute("hreflang", "en");
    }
  });
});
