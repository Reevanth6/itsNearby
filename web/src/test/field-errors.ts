/** What the page says of its fields now (BUG-050): every message, in the page's order. */
export const fieldErrors = (): (string | null)[] =>
  Array.from(document.querySelectorAll(".field-error"), (message) => message.textContent);
