import { render, screen } from "@testing-library/react";
import { describe, expect, it } from "vitest";
import { FieldError } from "./FieldError";
import { FormField } from "./FormField";

describe("a form's field (BUG-049, BUG-050; WCAG 1.3.1, 3.3.1)", () => {
  it("ties the name, the hint and the problem to the box, in that order", () => {
    render(
      <FormField id="town" label="Town" hint="As on the letter." problem="Enter the town.">
        {(control) => <input {...control} />}
      </FormField>,
    );
    const box = screen.getByRole("textbox", { name: "Town" });
    expect(box).toBeInvalid();
    expect(box).toHaveAccessibleDescription("As on the letter. Enter the town.");
    expect(screen.getByText("Enter the town.")).toHaveClass("field-error");
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("is a plain box with nothing to add and nothing wrong", () => {
    render(
      <FormField id="town" label="Town" problem={null}>
        {(control) => <input {...control} />}
      </FormField>,
    );
    const box = screen.getByRole("textbox", { name: "Town" });
    expect(box).toBeValid();
    expect(box).not.toHaveAttribute("aria-describedby");
  });

  it("reads a problem out at once where the form asks for it", () => {
    render(
      <FormField id="town" label="Town" problem="Enter the town." isAlert>
        {(control) => <input {...control} />}
      </FormField>,
    );
    expect(screen.getByRole("alert")).toHaveTextContent("Enter the town.");
  });

  it("shows no message when there is none", () => {
    const { container } = render(<FieldError id="none">{undefined}</FieldError>);
    expect(container).toBeEmptyDOMElement();
  });
});
