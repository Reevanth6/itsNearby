import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import BranchNotFound from "./not-found";

// ST-042 (design §2, SCR-MC-07): "This listing is no longer available" with a way back, in the
// route's language.
const params = vi.hoisted(() => ({ value: { locale: "en" } as { locale: string } }));
vi.mock("next/navigation", () => ({ useParams: () => params.value }));

describe("branch not found", () => {
  it.each([
    ["kn", "ಈ ಪಟ್ಟಿ ಈಗ ಲಭ್ಯವಿಲ್ಲ", "ಹುಡುಕಾಟಕ್ಕೆ ಹಿಂತಿರುಗಿ", "/kn/search"],
    ["en", "This listing is no longer available", "Back to search", "/en/search"],
    ["fr", "This listing is no longer available", "Back to search", "/en/search"],
  ])("speaks the %s route's language", (locale, title, back, href) => {
    params.value = { locale };

    render(<BranchNotFound />);

    expect(screen.getByRole("heading", { level: 1, name: title })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: back })).toHaveAttribute("href", href);
  });
});
