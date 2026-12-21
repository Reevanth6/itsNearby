import { render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { ProviderLocaleProvider } from "../ProviderLocale";
import { signedIn } from "./branch-test-kit";
import { TextInput } from "./TextInput";

// ST-053 slice d: the branch form's field as a native date or time picker, with its bounds.

vi.mock("@/lib/auth", () => ({
  useSession: () => signedIn(),
  restoreSession: () => Promise.resolve(),
}));
vi.mock("@/lib/provider-api", () => ({ saveLanguage: () => Promise.resolve(true) }));

const field = (props: Partial<Parameters<typeof TextInput>[0]>) =>
  render(
    <ProviderLocaleProvider>
      <TextInput
        label="wp.special.from"
        value="2026-12-25"
        problem={undefined}
        isDisabled={false}
        onChange={() => {}}
        {...props}
      />
    </ProviderLocaleProvider>,
  );

describe("the text field", () => {
  it("is a text box unless told otherwise, with no bounds", () => {
    field({ value: "" });
    const input = screen.getByLabelText("From");
    expect(input).toHaveAttribute("type", "text");
    for (const name of ["min", "max", "maxlength"]) expect(input).not.toHaveAttribute(name);
  });

  it("is a time picker", () => {
    field({ label: "wp.hours.opens", type: "time", value: "09:00" });
    expect(screen.getByLabelText("Opens")).toHaveAttribute("type", "time");
  });

  it("is a date picker between its bounds", () => {
    field({ type: "date", min: "2026-12-21", max: "2027-12-21" });
    const date = screen.getByLabelText("From");
    expect(date).toHaveAttribute("type", "date");
    expect(date).toHaveAttribute("min", "2026-12-21");
    expect(date).toHaveAttribute("max", "2027-12-21");
  });

  it("holds no more than its length", () => {
    field({ label: "wp.special.note", value: "", maxLength: 200 });
    expect(screen.getByLabelText("Note for customers (optional)")).toHaveAttribute(
      "maxlength",
      "200",
    );
  });
});
