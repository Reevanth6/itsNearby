import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiOfferDetail, offerId } from "@/test/offer-detail";
import { getOfferCategory, getPublicOffer } from "./offer-page-api";

const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));

// ST-066 design §4, §6: the page's guest reads.
beforeEach(() => guestRead.mockReset());

describe("the offer", () => {
  it("is tagged by the path's branch and by itself (A-3)", async () => {
    guestRead.mockResolvedValue({ status: "found", value: apiOfferDetail() });
    expect(await getPublicOffer(offerId, "b-1", "kn")).toMatchObject({
      status: "found",
      value: { title: "Ceiling fan" },
    });
    expect(guestRead).toHaveBeenCalledWith({
      path: `/v1/offers/${offerId}`,
      params: { lang: "kn" },
      tags: ["branch:b-1", `offer:${offerId}`],
      isNotFoundAnAnswer: true,
    });
  });

  it("is unavailable in another shape, and passes the rest on", async () => {
    guestRead.mockResolvedValueOnce({ status: "found", value: {} });
    expect(await getPublicOffer(offerId, "b", "en")).toEqual({ status: "unavailable" });
    guestRead.mockResolvedValueOnce({ status: "notFound" });
    expect(await getPublicOffer(offerId, "b", "en")).toEqual({ status: "notFound" });
  });
});

it("the category is read through the same cache, and checked", async () => {
  guestRead.mockResolvedValue({ status: "found", value: { id: "c" } });
  expect(await getOfferCategory("c/1", "en")).toEqual({ status: "unavailable" });
  expect(guestRead).toHaveBeenCalledWith({
    path: "/v1/categories/c%2F1",
    params: { lang: "en" },
    tags: ["taxonomy"],
    isNotFoundAnAnswer: true,
  });
});
