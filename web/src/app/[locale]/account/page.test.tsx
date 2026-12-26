import { cleanup, render, screen } from "@testing-library/react";
import { NextRequest } from "next/server";
import { afterEach, describe, expect, it, vi } from "vitest";
import { BRAND_NAME } from "@/lib/brand";
import { config, middleware } from "@/middleware";
import { expectNotFound } from "@/test/expect-not-found";
import AccountDeletedPage, { metadata as deletedMetadata } from "./deleted/page";
import AccountPage, { generateMetadata } from "./page";

// ST-115 design §2: "Your data" and where a deleted account ends; neither is indexed.

vi.mock("@/components/AccountNav", () => ({ AccountNav: () => <a href="#account">Account</a> }));
vi.mock("@/components/account/YourData", () => ({ YourData: () => <p>the boxes</p> }));

const params = (locale: string) => ({ params: Promise.resolve({ locale }) });
afterEach(cleanup);

describe("Your data", () => {
  it("has the site's header and the boxes", async () => {
    render(await AccountPage(params("en")));

    expect(screen.getByRole("heading", { level: 1, name: "Your data" })).toBeVisible();
    expect(screen.getByText("the boxes")).toBeVisible();
    expect(screen.getByRole("link", { name: "Account" })).toBeVisible();
  });

  it.each(["en", "xx"])("isn't indexed (%s)", async (locale) => {
    expect(await generateMetadata(params(locale))).toEqual({
      title: `Your data · ${BRAND_NAME}`,
      robots: { index: false, follow: false },
    });
  });
});

describe("after a deletion", () => {
  it("says so, asks nobody to sign in and leads home", async () => {
    render(await AccountDeletedPage(params("en")));

    expect(
      screen.getByRole("heading", { level: 1, name: "Your account is being deleted" }),
    ).toBeVisible();
    expect(screen.queryByRole("link", { name: "Account" })).toBeNull();
    expect(screen.getByRole("link", { name: "Go to the home page" })).toHaveAttribute(
      "href",
      "/en",
    );
    expect(deletedMetadata.robots).toEqual({ index: false, follow: false });
  });
});

it("is a 404 in a language we don't have", async () => {
  await expectNotFound(AccountPage(params("xx")));
  await expectNotFound(AccountDeletedPage(params("xx")));
});

it.each(["/account", "/account/deleted"])("%s without a language goes to one", (path) => {
  const response = middleware(new NextRequest(new URL(path, "https://stepnear.example")));

  expect(response.headers.get("location")).toBe(`https://stepnear.example/en${path}`);
  expect(config.matcher).toContain("/account/:path*");
});
