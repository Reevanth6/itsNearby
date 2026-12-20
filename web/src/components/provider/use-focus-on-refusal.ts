"use client";

import { useEffect, useRef, useState } from "react";

// A form the person sent with a mistake (ST-053 slice f; UX U51, WCAG 3.3.1): focus goes to its
// first field marked `aria-invalid`, so a screen reader reads that field with its error
// (`aria-describedby`). The focus moves after the render that marks the fields.

export function useFocusOnRefusal() {
  const form = useRef<HTMLFormElement>(null);
  const [refusalCount, setRefusalCount] = useState(0);
  useEffect(() => {
    if (refusalCount === 0 || form.current === null) return;
    form.current.querySelector<HTMLElement>('[aria-invalid="true"]')?.focus();
  }, [refusalCount]);
  return { form, refused: () => setRefusalCount((count) => count + 1) };
}
