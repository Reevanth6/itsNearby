import { cleanup, fireEvent, render, screen } from "@testing-library/react";
import { useState } from "react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { ConfirmSheet } from "./ConfirmSheet";

// ST-053 slice b (design §12 M3, §17.3): a native modal <dialog> before an action customers feel.

const dialogs = vi.hoisted(() => ({ opened: 0, closed: 0 }));

beforeEach(() => {
  dialogs.opened = 0;
  dialogs.closed = 0;
  // jsdom has the element but not its modal behaviour: stand in for the browser's.
  HTMLDialogElement.prototype.showModal = function (this: HTMLDialogElement) {
    dialogs.opened += 1;
    this.setAttribute("open", "");
  };
  HTMLDialogElement.prototype.close = function (this: HTMLDialogElement) {
    dialogs.closed += 1;
    this.removeAttribute("open");
  };
});

afterEach(() => {
  cleanup();
  Reflect.deleteProperty(HTMLDialogElement.prototype, "showModal");
  Reflect.deleteProperty(HTMLDialogElement.prototype, "close");
});

function Harness(props: { canConfirm?: boolean; isSending?: boolean; onConfirm?: () => void }) {
  const [isOpen, setIsOpen] = useState(false);
  return (
    <>
      <button type="button" onClick={() => setIsOpen(true)}>
        open
      </button>
      <ConfirmSheet
        isOpen={isOpen}
        title="Close it?"
        description="Customers will see it closed."
        keepLabel="Keep it open"
        confirmLabel="Close"
        canConfirm={props.canConfirm ?? true}
        isSending={props.isSending ?? false}
        onKeep={() => setIsOpen(false)}
        onConfirm={props.onConfirm ?? (() => {})}
      >
        <p>Reason</p>
      </ConfirmSheet>
    </>
  );
}

function open() {
  const opener = screen.getByRole("button", { name: "open" });
  opener.focus();
  fireEvent.click(opener);
  return opener;
}

describe("ConfirmSheet", () => {
  it("is closed and empty until opened", () => {
    render(<Harness />);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(dialogs.opened).toBe(0);
  });

  it("opens as a modal named and described by its text, with the safe action focused", () => {
    render(<Harness />);
    open();
    const dialog = screen.getByRole("dialog", { name: "Close it?" });
    expect(dialog).toHaveAccessibleDescription("Customers will see it closed.");
    expect(dialogs.opened).toBe(1);
    expect(screen.getByText("Reason")).toBeInTheDocument();
    expect(screen.getByRole("button", { name: "Keep it open" })).toHaveFocus();
  });

  it("closes on the safe action, and gives focus back to what opened it", () => {
    render(<Harness />);
    const opener = open();
    fireEvent.click(screen.getByRole("button", { name: "Keep it open" }));
    expect(dialogs.closed).toBe(1);
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(opener).toHaveFocus();
  });

  it("closes the same way on Esc, which the page decides", () => {
    render(<Harness />);
    open();
    const cancel = new Event("cancel", { cancelable: true });
    fireEvent(screen.getByRole("dialog"), cancel);
    expect(cancel.defaultPrevented).toBe(true);
    expect(screen.queryByRole("dialog")).toBeNull();
  });

  it("doesn't close a dialog the browser closed already", () => {
    const { unmount } = render(<Harness />);
    open();
    screen.getByRole("dialog").removeAttribute("open");
    unmount();
    expect(dialogs.closed).toBe(0);
  });

  it("confirms only when it can, and never twice while sending", () => {
    const onConfirm = vi.fn();
    const { rerender } = render(<Harness canConfirm={false} onConfirm={onConfirm} />);
    open();
    expect(screen.getByRole("button", { name: "Close" })).toBeDisabled();

    rerender(<Harness canConfirm isSending onConfirm={onConfirm} />);
    expect(screen.getByRole("button", { name: "Close" })).toBeDisabled();
    expect(screen.getByRole("button", { name: "Close" })).toHaveAttribute("aria-busy", "true");

    rerender(<Harness canConfirm onConfirm={onConfirm} />);
    fireEvent.click(screen.getByRole("button", { name: "Close" }));
    expect(onConfirm).toHaveBeenCalledOnce();
  });

  it("moves focus back only to an HTML element", () => {
    render(
      <>
        <svg data-testid="drawing" tabIndex={0} />
        <Harness />
      </>,
    );
    const drawing = screen.getByTestId("drawing");
    drawing.focus();
    expect(drawing).toHaveFocus();
    fireEvent.click(screen.getByRole("button", { name: "open" }));
    fireEvent.click(screen.getByRole("button", { name: "Keep it open" }));
    expect(screen.queryByRole("dialog")).toBeNull();
    expect(drawing).not.toHaveFocus();
  });
});
