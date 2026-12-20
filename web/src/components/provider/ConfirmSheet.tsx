"use client";

import { useEffect, useId, useRef, type ReactNode } from "react";

// A confirmation before an action customers will feel (ST-053 design §12 M3, §17.3): a native
// modal <dialog>, named by its title and described by its body. The safe action is focused first;
// Esc and the safe action close it; focus goes back to what opened it. Never window.confirm.

type Props = {
  isOpen: boolean;
  title: ReactNode;
  /** The consequence, read out with the title. */
  description: string;
  /** What the action needs before it can go (a reason); shown under the description. */
  children?: ReactNode;
  keepLabel: string;
  confirmLabel: string;
  canConfirm: boolean;
  isSending: boolean;
  onKeep: () => void;
  onConfirm: () => void;
};

export function ConfirmSheet(props: Props) {
  const { isOpen } = props;
  const dialog = useRef<HTMLDialogElement>(null);
  const keep = useRef<HTMLButtonElement>(null);
  const id = useId();

  useEffect(() => {
    if (!isOpen) return;
    // The <dialog> is always rendered, and React sets its ref before any effect runs.
    const element = dialog.current as HTMLDialogElement;
    const opener = document.activeElement instanceof HTMLElement ? document.activeElement : null;
    element.showModal();
    keep.current?.focus();
    return () => {
      if (element.open) element.close();
      opener?.focus();
    };
  }, [isOpen]);

  return (
    <dialog
      ref={dialog}
      className="confirm-sheet"
      aria-labelledby={`${id}-title`}
      aria-describedby={`${id}-body`}
      onCancel={(event) => {
        // Esc: the page decides, so the sheet closes the same way as with its safe button.
        event.preventDefault();
        props.onKeep();
      }}
    >
      {isOpen && (
        <>
          <h2 id={`${id}-title`}>{props.title}</h2>
          <p id={`${id}-body`}>{props.description}</p>
          {props.children}
          <div className="confirm-sheet-actions">
            <button ref={keep} type="button" onClick={props.onKeep}>
              {props.keepLabel}
            </button>
            <button
              type="button"
              disabled={!props.canConfirm || props.isSending}
              aria-busy={props.isSending}
              onClick={props.onConfirm}
            >
              {props.confirmLabel}
            </button>
          </div>
        </>
      )}
    </dialog>
  );
}
