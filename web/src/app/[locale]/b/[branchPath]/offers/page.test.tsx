import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { BRAND_NAME } from "@/lib/brand";
import type { PublicBranch } from "@/lib/profile-api";
import { publicOffersOf, type OffersPage } from "@/lib/public-offers";
import { expectNotFound } from "@/test/expect-not-found";
import { branchId, storefront } from "@/test/profile";
import { apiOffers } from "@/test/public-offers";
import BranchOffers, { generateMetadata } from "./page";

// ST-066 design §3: /{locale}/b/{branch}/offers.

const reads = vi.hoisted(() => ({
  getPublicBranch: vi.fn<(id: string, locale: string) => Promise<Lookup<PublicBranch>>>(),
  getBranchOffers: vi.fn<(id: string, locale: string) => Promise<Lookup<OffersPage>>>(),
}));
vi.mock("@/lib/profile-api", async (original) => ({
  ...(await original<typeof import("@/lib/profile-api")>()),
  getPublicBranch: reads.getPublicBranch,
}));
vi.mock("@/lib/branch-offers-api", () => ({ getBranchOffers: reads.getBranchOffers }));

const canonical = `sharma-hardware-${branchId}`;
const props = (locale = "en", branchPath = canonical) => ({
  params: Promise.resolve({ locale, branchPath }),
});
const offers = (count: number): Lookup<OffersPage> => ({
  status: "found",
  value: { offers: publicOffersOf(apiOffers(count)), nextCursor: null },
});

beforeEach(() => {
  reads.getPublicBranch.mockReset().mockResolvedValue({ status: "found", value: storefront() });
  reads.getBranchOffers.mockReset().mockResolvedValue(offers(2));
});

describe("everything a business sells", () => {
  it("lists it under its own heading, with the way back to the business", async () => {
    render(await BranchOffers(props()));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Products and services");
    expect(screen.getByRole("link", { name: "Sharma Hardware" })).toHaveAttribute(
      "href",
      `/en/b/${canonical}`,
    );
    expect(screen.getAllByRole("heading", { level: 2 })).toHaveLength(2);
    // AC-2 (CAT-01.1): this branch's, in the page's language.
    expect(reads.getBranchOffers).toHaveBeenCalledWith(branchId, "en");
  });

  it("says when there is nothing, and when the business has closed (DEC-073)", async () => {
    reads.getBranchOffers.mockResolvedValue(offers(0));
    const { unmount } = render(await BranchOffers(props()));
    expect(screen.getByText("No products or services listed yet.")).toBeVisible();
    unmount();
    reads.getBranchOffers.mockResolvedValue(offers(2));
    reads.getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({ operationalStatus: "PERMANENTLY_CLOSED" }),
    });
    render(await BranchOffers(props()));
    expect(screen.getByText("Permanently closed")).toBeVisible();
    expect(screen.queryByText("Fan 1")).toBeNull();
  });

  it("a closed business says only that, even when its list can't be read", async () => {
    reads.getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({ operationalStatus: "PERMANENTLY_CLOSED" }),
    });
    reads.getBranchOffers.mockResolvedValue({ status: "unavailable" });
    render(await BranchOffers(props()));
    expect(screen.getByText("Permanently closed")).toBeVisible();
    expect(screen.queryByText(/couldn't load/)).toBeNull();
    expect(screen.queryByRole("link", { name: "Try again" })).toBeNull();
  });

  it("W1-U7: says when the business is closed for now, or nobody manages it", async () => {
    reads.getPublicBranch.mockResolvedValue({
      status: "found",
      value: storefront({
        operationalStatus: "TEMPORARILY_CLOSED",
        managementStatus: "UNMANAGED",
      }),
    });
    render(await BranchOffers(props()));
    expect(screen.getByText("Temporarily closed")).toBeVisible();
    expect(screen.getByText(new RegExp(`isn't currently managed on ${BRAND_NAME}`))).toBeVisible();
    expect(screen.getAllByRole("heading", { level: 2 })).toHaveLength(2);
  });

  it.each(["other-name", ""])("redirects another slug once to its own path: %j", async (slug) => {
    const path = slug === "" ? branchId : `${slug}-${branchId}`;
    await expect(BranchOffers(props("kn", path))).rejects.toMatchObject({
      digest: expect.stringContaining(`;/kn/b/${canonical}/offers;308;`),
    });
  });

  it.each([
    ["a bad locale", props("fr")],
    ["a path without an id", props("en", "sharma")],
  ])("is not found for %s, and reads nothing", async (_name, wrong) => {
    await expectNotFound(BranchOffers(wrong));
    expect(reads.getPublicBranch).not.toHaveBeenCalled();
  });

  it.each(["getPublicBranch", "getBranchOffers"] as const)(
    "is not found, or unavailable, when %s says so",
    async (read) => {
      reads[read].mockResolvedValue({ status: "notFound" });
      await expectNotFound(BranchOffers(props()));
      reads[read].mockResolvedValue({ status: "unavailable" });
      render(await BranchOffers(props()));
      // W1-U6: still a page of its own, with a way on.
      expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("Products and services");
      expect(screen.getByText(/^We couldn't load the products and services/)).toBeVisible();
      expect(screen.getByRole("link", { name: "Try again" })).toHaveAttribute(
        "href",
        `/en/b/${canonical}/offers`,
      );
      const isBranchKnown = read === "getBranchOffers";
      expect(screen.queryAllByRole("link", { name: "Sharma Hardware" })).toHaveLength(
        isBranchKnown ? 1 : 0,
      );
      expect(await generateMetadata(props())).toMatchObject({
        title: isBranchKnown
          ? `Products and services at Sharma Hardware | ${BRAND_NAME}`
          : `Products and services | ${BRAND_NAME}`,
        robots: { index: false, follow: true },
      });
    },
  );

  it("is never indexed itself, and names the business in its title", async () => {
    expect(await generateMetadata(props("kn"))).toMatchObject({
      title: `ಶರ್ಮಾ ಹಾರ್ಡ್‌ವೇರ್: ಉತ್ಪನ್ನಗಳು ಮತ್ತು ಸೇವೆಗಳು | ${BRAND_NAME}`,
      robots: { index: false, follow: true },
      alternates: { canonical: `/kn/b/${canonical}/offers` },
    });
  });
});
