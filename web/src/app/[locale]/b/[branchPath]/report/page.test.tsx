import { render, screen } from "@testing-library/react";
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { Lookup } from "@/lib/api";
import type { PublicBranch } from "@/lib/profile-api";
import { expectNotFound } from "@/test/expect-not-found";
import { branchId, serviceArea, storefront } from "@/test/profile";
import ReportShop, { generateMetadata } from "./page";

// ST-071 (design §1): the report of a shop, its choices by the kind of place.

const reads = vi.hoisted(() => ({
  getPublicBranch: vi.fn<(id: string, locale: string) => Promise<Lookup<PublicBranch>>>(),
}));
vi.mock("@/lib/profile-api", async (original) => ({
  ...(await original<typeof import("@/lib/profile-api")>()),
  ...reads,
}));

const canonical = `sharma-hardware-${branchId}`;
const props = (locale = "en", branchPath = canonical) => ({
  params: Promise.resolve({ locale, branchPath }),
});
const choices = () =>
  screen.getAllByRole("radio").map((radio) => radio.closest("label")?.textContent);
const found = (branch: PublicBranch) =>
  reads.getPublicBranch.mockResolvedValue({ status: "found", value: branch });

beforeEach(() => {
  reads.getPublicBranch.mockReset();
  found(storefront());
});

describe("reporting a shop", () => {
  it("names it, offers what can be wrong with it, and leads back", async () => {
    render(await ReportShop(props()));
    expect(screen.getByRole("heading", { level: 1 })).toHaveTextContent("What is wrong?");
    expect(screen.getByText("Sharma Hardware")).toBeVisible();
    expect(choices()).toEqual([
      "The phone number",
      "The address",
      "The opening hours",
      "It has closed for good",
      "This may be a fraud",
      "Something else",
    ]);
    expect(screen.getByRole("link", { name: "Cancel" })).toHaveAttribute(
      "href",
      `/en/b/${canonical}`,
    );
  });

  it("asks about the area of a business without an address, and of a PG in its words", async () => {
    found(serviceArea());
    const { unmount } = render(await ReportShop(props("en", `ravi-plumbing-${branchId}`)));
    expect(choices()).toContain("The area it serves");
    expect(choices()).not.toContain("The address");
    unmount();
    found(serviceArea({ isStay: true }));
    render(await ReportShop(props("en", `ravi-plumbing-${branchId}`)));
    expect(choices()).toContain("The area it is in");
  });

  it("is for people, not for search engines", async () => {
    expect(await generateMetadata(props())).toMatchObject({
      title: expect.stringContaining("Report wrong info") as string,
      robots: { index: false, follow: false },
    });
    await expectNotFound(generateMetadata(props("fr")));
  });

  it("goes once to the shop's own address", async () => {
    await expect(ReportShop(props("en", branchId))).rejects.toMatchObject({
      digest: expect.stringContaining(`/en/b/${canonical}/report`) as string,
    });
  });

  it("isn't there for a shop that isn't, and says when it couldn't be read", async () => {
    await expectNotFound(ReportShop(props("fr")));
    await expectNotFound(ReportShop(props("en", "no-id")));
    reads.getPublicBranch.mockResolvedValue({ status: "notFound" });
    await expectNotFound(ReportShop(props("en", `other-${branchId}`)));
    reads.getPublicBranch.mockResolvedValue({ status: "unavailable" });
    render(await ReportShop(props("en", `another-${branchId}`)));
    expect(screen.getByText(/We couldn't load this business/)).toBeVisible();
    expect(screen.queryByRole("radio")).toBeNull();
  });
});
