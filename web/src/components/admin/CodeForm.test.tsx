import { act, fireEvent, render, screen } from "@testing-library/react";
import { expect, it, vi } from "vitest";
import { CodeForm } from "./CodeForm";

// ST-091: the code field is never left stuck, even when what the code does fails unexpectedly.

it("says to try again and turns the button back on when the submit handler throws", async () => {
  const onSubmit = vi.fn(() => Promise.reject(new Error("boom")));
  render(<CodeForm label="Code" submitLabel="Go" autoComplete="off" onSubmit={onSubmit} />);
  fireEvent.change(screen.getByLabelText("Code"), { target: { value: "123456" } });
  fireEvent.click(screen.getByRole("button", { name: "Go" }));
  await act(async () => {});

  expect(onSubmit).toHaveBeenCalledWith("123456");
  expect(screen.getByRole("alert")).toHaveTextContent("Something went wrong. Try again.");
  fireEvent.change(screen.getByLabelText("Code"), { target: { value: "123456" } });
  expect(screen.getByRole("button", { name: "Go" })).toBeEnabled();
});
