import { beforeEach, describe, expect, it, vi } from "vitest";
import { apiOffers } from "@/test/public-offers";
import { getBranchOffers } from "./branch-offers-api";

const guestRead = vi.hoisted(() => vi.fn());
vi.mock("@/lib/server-api", () => ({ guestRead }));

// ST-066 design §3, §6: the list's first page through the guest cache, never a cursor's.
describe("a business's first page of offers", () => {
  beforeEach(() => guestRead.mockReset());

  it("is read as a guest, tagged by its branch so an edit refreshes it", async () => {
    guestRead.mockResolvedValue({
      status: "found",
      value: { items: apiOffers(1), nextCursor: "c" },
    });
    const answer = await getBranchOffers("b-1", "en");
    expect(answer).toMatchObject({ status: "found", value: { nextCursor: "c" } });
    expect(guestRead).toHaveBeenCalledWith({
      path: "/v1/branches/b-1/offers",
      params: { lang: "en", limit: "20", cursor: undefined },
      tags: ["branch:b-1"],
      isNotFoundAnAnswer: true,
    });
  });

  it.each(["notFound", "unavailable"])("passes %s on", async (status) => {
    guestRead.mockResolvedValue({ status });
    expect(await getBranchOffers("b-1", "en")).toEqual({ status });
  });

  it("is unavailable for an answer of another shape", async () => {
    guestRead.mockResolvedValue({ status: "found", value: { offers: [] } });
    expect(await getBranchOffers("b-1", "en")).toEqual({ status: "unavailable" });
  });
});
