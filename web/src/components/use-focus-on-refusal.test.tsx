import { act, fireEvent, render, screen } from "@testing-library/react";
import { describe, expect, it, vi } from "vitest";
import { FieldError } from "./FieldError";
import { useFocusOnRefusal } from "./use-focus-on-refusal";

// BUG-050 (WCAG 3.3.1, 4.1.3): a refused form is heard, wherever the focus was.

/** A town that may be missing, and a kind of place that is; Enter and the button both send. */
function PlaceForm({ isTownWrong = true }: { isTownWrong?: boolean }) {
  const { form, refused } = useFocusOnRefusal();
  return (
    <form
      ref={form}
      onSubmit={(event) => {
        event.preventDefault();
        refused();
      }}
    >
      <input aria-label="Town" aria-invalid={isTownWrong} aria-describedby="hint town" />
      <p id="hint">Where the shop is.</p>
      <FieldError id="town">{isTownWrong ? "Enter the town." : undefined}</FieldError>
      <fieldset>
        <input
          type="radio"
          aria-label="Shop"
          aria-describedby="kind"
          {...{ "aria-invalid": true }}
        />
        <FieldError id="kind">Choose a kind.</FieldError>
      </fieldset>
      <button>Send</button>
    </form>
  );
}

const town = () => screen.getByLabelText("Town");
const send = () => fireEvent.submit(town().closest("form")!);

describe("useFocusOnRefusal", () => {
  it("moves the focus to the first wrong field, which is read with its message", () => {
    render(<PlaceForm />);
    expect(town()).not.toHaveFocus();
    send();
    expect(town()).toHaveFocus();
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("reads the message out when the focus is on the field already, until it is edited", () => {
    render(<PlaceForm />);
    act(() => town().focus());
    send();
    expect(screen.getByRole("alert")).toHaveTextContent(/^Enter the town\.$/);
    expect(screen.getByRole("alert")).toHaveClass("visually-hidden");
    send();
    expect(screen.getAllByRole("alert")).toHaveLength(1);

    fireEvent.input(town(), { target: { value: "M" } });
    expect(screen.queryByRole("alert")).toBeNull();
  });

  it("leaves nothing listening on the field, however often the press is refused (CS-41)", () => {
    const { unmount } = render(<PlaceForm />);
    act(() => town().focus());
    const listening = new Set<unknown>();
    const field = town();
    vi.spyOn(field, "addEventListener").mockImplementation((_, heard) => listening.add(heard));
    vi.spyOn(field, "removeEventListener").mockImplementation((_, heard) => {
      listening.delete(heard);
    });
    send();
    send();
    expect(listening.size).toBe(1);
    unmount();
    expect(listening.size).toBe(0);
  });

  it("reads a group's message out for its first choice", () => {
    render(<PlaceForm isTownWrong={false} />);
    act(() => screen.getByLabelText("Shop").focus());
    send();
    expect(screen.getByRole("alert")).toHaveTextContent(/^Choose a kind\.$/);
  });
});
