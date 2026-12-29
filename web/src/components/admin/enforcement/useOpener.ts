import { useEffect, useRef, useState } from "react";

/**
 * A button that a form takes the place of. Cancel puts the keyboard back on the button (WCAG
 * 2.4.3). A change that is done doesn't: the page's own line about it takes the keyboard.
 */
export function useOpener() {
  const [isOpen, setIsOpen] = useState(false);
  const opener = useRef<HTMLButtonElement>(null);
  const isCancelled = useRef(false);

  useEffect(() => {
    if (!isOpen && isCancelled.current) opener.current?.focus();
    isCancelled.current = false;
  }, [isOpen]);

  return {
    isOpen,
    opener,
    open: () => setIsOpen(true),
    close: () => setIsOpen(false),
    cancel: () => {
      isCancelled.current = true;
      setIsOpen(false);
    },
  };
}
