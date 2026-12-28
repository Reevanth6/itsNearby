import { cleanup, render, screen } from "@testing-library/react";
import { afterEach, beforeEach, expect, it, vi } from "vitest";
import { closeDialogs, openDialogs, refuse, signedIn } from "@/test/consents";
import { startAs } from "@/test/session-store";
import AdminLayout from "./layout";

vi.mock("next/navigation", () => ({ usePathname: () => "/admin" }));
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

beforeEach(() => {
  openDialogs();
  startAs(signedIn("staff-1"));
});
afterEach(() => {
  cleanup();
  closeDialogs();
});

it("asks staff for the consents over their page (BUG-038)", async () => {
  render(
    <AdminLayout>
      <main>page</main>
    </AdminLayout>,
  );

  await refuse("staff-1", true);

  expect(screen.getByRole("dialog", { name: "Accept our terms to continue" })).toBeVisible();
  expect(screen.getByText("page")).toBeInTheDocument();
});
