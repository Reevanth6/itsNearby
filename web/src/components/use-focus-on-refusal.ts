"use client";

import { useEffect, useRef, useState } from "react";

// A form the person sent with a mistake (ST-053 slice f; UX U51, WCAG 3.3.1): focus goes to its
// first field marked `aria-invalid`, so a screen reader reads that field with its error
// (`aria-describedby`). The focus moves after the render that marks the fields.

export function useFocusOnRefusal() {
  const form = useRef<HTMLFormElement>(null);
  const [refusalCount, setRefusalCount] = useState(0);
  useEffect(() => {
    if (refusalCount === 0) return;
    const first = form.current?.querySelector<HTMLElement>('[aria-invalid="true"]:not(:disabled)');
    if (first && first === document.activeElement) return readOut(form.current!, first);
    first?.focus();
  }, [refusalCount]);
  return { form, refused: () => setRefusalCount((count) => count + 1) };
}

/**
 * Enter in the wrong field leaves the focus where it is, and a screen reader would say nothing
 * (BUG-050, WCAG 4.1.3): the field's message is read out until the field is edited. The line is
 * in the form, as an open sheet hides the rest of the page.
 */
function readOut(form: HTMLElement, field: Element): () => void {
  const line = document.createElement("p");
  line.className = "visually-hidden";
  line.setAttribute("role", "alert");
  const described = field.getAttribute("aria-describedby")?.split(" ");
  line.textContent = Array.from(form.querySelectorAll(".field-error"))
    .filter((message) => described?.includes(message.id))
    .map((message) => message.textContent)
    .join(" ");
  form.append(line);
  const remove = () => {
    line.remove();
    field.removeEventListener("input", remove);
  };
  field.addEventListener("input", remove);
  return remove;
}
