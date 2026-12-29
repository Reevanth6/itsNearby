import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, it } from "vitest";
import { closeDialogs, openDialogs } from "@/test/consents";
import { Sheet } from "./Sheet";

// WCAG 2.4.3: where the focus goes when a sheet closes.
beforeEach(openDialogs);
afterEach(() => {
  cleanup();
  closeDialogs();
});

const page = (has: { opener?: boolean; sheet?: boolean }, instead?: () => HTMLElement | null) => (
  <>
    {has.opener === true && <button>Sign in</button>}
    <button>Account</button>
    <button>Other</button>
    {has.sheet === true && (
      <Sheet title="Sign in" closeLabel="Close" onClose={() => {}} insteadOfOpener={instead}>
        <p>A step</p>
      </Sheet>
    )}
  </>
);
const button = (name: string) => screen.getByRole("button", { name });
const account = () => button("Account");

it.each([
  ["to what opened it", true, account, () => button("Sign in")],
  ["to what the caller names, when that is gone", false, account, account],
  ["to nothing, when the caller names nothing", false, undefined, () => document.body],
])("the focus goes back %s", (_where, isThere, instead, expected) => {
  const { rerender } = render(page({ opener: true }));
  button("Sign in").focus();
  rerender(page({ opener: true, sheet: true }, instead));

  rerender(page({ opener: isThere, sheet: true }, instead));
  rerender(page({ opener: isThere }));

  expect(expected()).toHaveFocus();
});

it("keeps the focus in the sheet when a render names another, and gives it to the last named", () => {
  const { rerender } = render(page({ opener: true }));
  button("Sign in").focus();
  rerender(page({ opener: true, sheet: true }, () => account()));
  button("Close").focus();

  rerender(page({ opener: true, sheet: true }, () => account()));

  expect(button("Close")).toHaveFocus();

  rerender(page({ sheet: true }, () => button("Other")));
  rerender(page({}));

  expect(button("Other")).toHaveFocus();
});
