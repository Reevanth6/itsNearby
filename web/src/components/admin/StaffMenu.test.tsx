import { existsSync } from "node:fs";
import { join } from "node:path";
import { cleanup, render, screen, within } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import AdminLayout from "@/app/(console)/admin/layout";
import AdminHome from "@/app/(console)/admin/page";
import { signedIn } from "@/test/consents";
import { startAs } from "@/test/session-store";
import { SlaState } from "./SlaState";
import { STAFF_PAGES } from "./staff-pages";

// ST-097 slice 6 (OPS-01): the staff console's menu, its home and an SLA's state.
const nav = vi.hoisted(() => ({ path: "/admin" }));
vi.mock("next/navigation", () => ({ usePathname: () => nav.path }));
vi.mock("@/lib/auth", async () => (await import("@/test/session-store")).auth);

beforeEach(() => startAs(signedIn("staff-1")));

function show(path: string) {
  nav.path = path;
  render(
    <AdminLayout>
      <main>page</main>
    </AdminLayout>,
  );
  return within(screen.getByRole("navigation", { name: "Staff pages" }));
}

describe("the staff menu", () => {
  it("leads only to pages that exist", () => {
    const pages = join(import.meta.dirname, "../../app/(console)");

    for (const { href } of STAFF_PAGES)
      expect(existsSync(join(pages, href, "page.tsx")), href).toBe(true);
  });

  it.each([
    ["/admin/verification", "Claims", "page"],
    // A case belongs to its queue, but isn't the queue's own page.
    ["/admin/verification/case-1", "Claims", "true"],
    ["/admin/users/user-1", "People", "true"],
  ])("at %s marks %s", (path, name, current) => {
    const menu = show(path);

    expect(menu.getByRole("link", { name })).toHaveAttribute("aria-current", current);
    expect(
      menu.getAllByRole("link").filter((link) => link.hasAttribute("aria-current")),
    ).toHaveLength(1);
  });

  it("marks none on the home, which offers every page in full words", () => {
    const menu = show("/admin");
    expect(menu.getAllByRole("link").some((link) => link.hasAttribute("aria-current"))).toBe(false);

    cleanup();
    render(<AdminHome />);
    for (const { href, title } of STAFF_PAGES)
      expect(screen.getByRole("link", { name: title })).toHaveAttribute("href", href);
  });
});

describe("an SLA's state", () => {
  it.each([
    ["ON_TRACK", "good"],
    ["MET", "good"],
    ["DUE_SOON", "careful"],
    ["BREACHED", "bad"],
    ["SOMETHING_NEW", "plain"],
  ])("%s is %s, beside its words", (state, tone) => {
    render(<SlaState state={state} label="words" />);

    expect(screen.getByText("words")).toHaveClass("state", tone);
  });
});
