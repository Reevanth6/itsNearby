import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import { offerDetailOf, type OfferDetail } from "@/lib/offer-detail";
import { offerPagePath } from "@/lib/offer-path";
import type { PublicBranch } from "@/lib/profile-api";
import { expectNotFound } from "@/test/expect-not-found";
import { apiOfferDetail } from "@/test/offer-detail";
import { storefront } from "@/test/profile";
import ReportOffer, { generateMetadata } from "./page";

// ST-071 (design §1): the report of one product or service.

const reads = vi.hoisted(() => ({
  getPublicOffer:
    vi.fn<(id: string, branchId: string, locale: string) => Promise<Lookup<OfferDetail>>>(),
  getPublicBranch: vi.fn<(id: string, locale: string) => Promise<Lookup<PublicBranch>>>(),
}));
vi.mock("@/lib/offer-page-api", () => ({ getPublicOffer: reads.getPublicOffer }));
vi.mock("@/lib/profile-api", async (original) => ({
  ...(await original<typeof import("@/lib/profile-api")>()),
  getPublicBranch: reads.getPublicBranch,
}));

const offer = offerDetailOf(apiOfferDetail())!;
const [, , branchPath, , offerPath] = offerPagePath(offer.branch, offer).split("/") as [
  string,
  string,
  string,
  string,
  string,
];
const props = (path: Partial<{ locale: string; branchPath: string; offerPath: string }> = {}) => ({
  params: Promise.resolve({ locale: "en", branchPath, offerPath, ...path }),
});

beforeEach(() => {
  reads.getPublicOffer.mockReset().mockResolvedValue({ status: "found", value: offer });
  reads.getPublicBranch.mockReset().mockResolvedValue({ status: "found", value: storefront() });
});

describe("reporting an item", () => {
  it("names it and its shop, offers what can be wrong with it, and leads back to it", async () => {
    render(await ReportOffer(props()));
    expect(screen.getByText(`${offer.title}, Sharma Hardware`)).toBeVisible();
    expect(
      screen.getAllByRole("radio").map((radio) => radio.closest("label")?.textContent),
    ).toEqual(["The price", "It isn’t sold here", "This may be a fraud", "Something else"]);
    expect(screen.getByRole("link", { name: "Cancel" })).toHaveAttribute(
      "href",
      `/en/b/${branchPath}/o/${offerPath}`,
    );
  });

  it("says it as one says it of a service", async () => {
    const service = {
      ...offer,
      serviceDetails: { confirmedAt: null, freshness: "FRESH" as const },
    };
    reads.getPublicOffer.mockResolvedValue({ status: "found", value: service });
    render(await ReportOffer(props()));
    expect(screen.getByLabelText("They don’t offer this")).toBeVisible();
  });

  it("goes once to the item's own address", async () => {
    await expect(ReportOffer(props({ offerPath: offer.id }))).rejects.toMatchObject({
      digest: expect.stringContaining(`/o/${offerPath}/report`) as string,
    });
  });

  it("isn't there for an item, a shop or a path that isn't", async () => {
    await expectNotFound(ReportOffer(props({ locale: "fr" })));
    await expectNotFound(ReportOffer(props({ branchPath: "no-id" })));
    await expectNotFound(ReportOffer(props({ offerPath: "no-id" })));
    reads.getPublicBranch.mockResolvedValue({ status: "notFound" });
    await expectNotFound(ReportOffer(props()));
    reads.getPublicOffer.mockResolvedValue({ status: "notFound" });
    await expectNotFound(ReportOffer(props()));
  });

  it("says when the item, or its shop, couldn't be read", async () => {
    reads.getPublicBranch.mockResolvedValue({ status: "unavailable" });
    const { unmount } = render(await ReportOffer(props()));
    expect(screen.getByText(/We couldn't load this page/)).toBeVisible();
    unmount();
    reads.getPublicOffer.mockResolvedValue({ status: "unavailable" });
    render(await ReportOffer(props()));
    expect(screen.getByText(/We couldn't load this page/)).toBeVisible();
  });

  it("is for people, not for search engines", async () => {
    expect(await generateMetadata(props())).toMatchObject({
      robots: { index: false, follow: false },
    });
    await expectNotFound(generateMetadata(props({ locale: "fr" })));
  });
});
