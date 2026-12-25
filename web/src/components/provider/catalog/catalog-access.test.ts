import { describe, expect, it } from "vitest";
import {
  canOpenBranch,
  cardActionsOf,
  catalogRightsOf,
  type CatalogRights,
  unmanagedNoticeOf,
} from "./catalog-access";
import { anOffer, aService, daysAgo } from "./catalog-fixtures";
import { aBusiness } from "../fixtures";

// Who may do what in a branch's catalog, as the API decides it (ST-053 slices e1 and e2; design
// §38.8 D-E6 and D-E8, §41.10; BUG-020, BUG-021).

const owner: CatalogRights = {
  canEdit: true,
  canWrite: true,
  canPublish: true,
  isManaged: true,
  isSuspended: false,
};

describe("catalogRightsOf and canOpenBranch (S-77; ST-060 S-2, S-14 as built)", () => {
  // BUG-020: OfferService and OfferLifecycle check catalog.offer.edit, and PublishChecks refuses
  // only a draft's creator, so a branch manager and a catalog editor publish too.
  it.each([
    ["an owner", ["OWNER"], { ...owner }, true],
    ["a branch manager", ["BRANCH_MANAGER"], { ...owner }, true],
    ["a catalog editor", ["CATALOG_EDITOR"], { ...owner }, false],
    ["a draft's creator", ["DRAFT_CREATOR"], { ...owner, canPublish: false }, true],
    [
      "a role it doesn't know",
      ["VIEWER"],
      { ...owner, canEdit: false, canWrite: false, canPublish: false },
      false,
    ],
  ])("reads %s's rights from API-40.4's roles", (_, roles, rights, opensBranch) => {
    const business = aBusiness({ roles, permissions: [] });

    expect(catalogRightsOf(business, "PUBLISHED")).toEqual(rights);
    expect(canOpenBranch(business)).toBe(opensBranch);
  });

  it.each([
    ["unverified", { verificationStatus: "PENDING" }],
    ["unmanaged", { managementStatus: "UNMANAGED" }],
  ])("says an %s business isn't managed, and an owner can't write there", (_, change) => {
    const rights = catalogRightsOf(aBusiness(change), "PUBLISHED");

    expect(rights.isManaged).toBe(false);
    expect(rights.canWrite).toBe(false);
  });

  // J04 (ST-081): the prices keep their freshness, so `isManaged` stays as it is.
  it.each([
    ["business", aBusiness({ operationalStatus: "SUSPENDED" }), "PUBLISHED"],
    ["branch", aBusiness(), "SUSPENDED"],
  ])("lets nobody change the offers of a suspended %s", (_what, business, branchStatus) => {
    expect(catalogRightsOf(business, branchStatus)).toEqual({
      canEdit: false,
      canWrite: false,
      canPublish: false,
      isManaged: true,
      isSuspended: true,
    });
  });

  // BUG-021: OfferAccess lets a draft's creator create, edit and confirm on a business that isn't
  // verified (its business never is), and PublishChecks refuses its publish.
  it("lets a draft's creator write, never publish, on its unverified business", () => {
    const draft = aBusiness({ roles: ["DRAFT_CREATOR"], verificationStatus: "PENDING" });

    expect(catalogRightsOf(draft, "DRAFT")).toEqual({
      canEdit: true,
      canWrite: true,
      canPublish: false,
      isManaged: false,
      isSuspended: false,
    });
    expect(unmanagedNoticeOf(draft)).toBe("wp.catalog.draftsOnly");
  });

  it("gives a managed business's role holders no notice, and a draft's creator its own", () => {
    expect(unmanagedNoticeOf(aBusiness())).toBeNull();
    expect(unmanagedNoticeOf(aBusiness({ roles: ["DRAFT_CREATOR"] }))).toBe(
      "wp.catalog.draftsOnly",
    );
    expect(unmanagedNoticeOf(aBusiness({ verificationStatus: "PENDING" }))).toBe(
      "wp.catalog.unmanaged",
    );
    expect(unmanagedNoticeOf(aBusiness({ managementStatus: "UNMANAGED" }))).toBe(
      "wp.catalog.notManaged",
    );
  });
});

describe("cardActionsOf (D-E6, D-E8, E-UX5)", () => {
  it("offers a published product's price, stock, pause and delete", () => {
    expect(cardActionsOf(anOffer(), owner, "open")).toEqual({
      confirmPrice: true,
      confirmDetails: false,
      saveStock: true,
      setAvailability: false,
      publish: "no",
      pause: true,
      remove: true,
    });
  });

  it("offers no price confirm for a FRESH price", () => {
    const fresh = anOffer({ price: { ...anOffer().price, freshness: "FRESH" } });

    expect(cardActionsOf(fresh, owner, "open").confirmPrice).toBe(false);
  });

  it("offers a stale service's details confirm, never a FRESH one's", () => {
    expect(cardActionsOf(aService(), owner, "open").confirmDetails).toBe(true);
    const fresh = aService({ serviceDetails: { confirmedAt: daysAgo(1), freshness: "FRESH" } });
    expect(cardActionsOf(fresh, owner, "open").confirmDetails).toBe(false);
    expect(cardActionsOf(aService(), owner, "open").saveStock).toBe(false);
  });

  it("offers nothing on a SUSPENDED offer, not even delete", () => {
    expect(cardActionsOf(anOffer({ status: "SUSPENDED" }), owner, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      setAvailability: false,
      publish: "no",
      pause: false,
      remove: false,
    });
  });

  it("offers an unmanaged business pause and delete only (D-E6)", () => {
    const unmanaged = { ...owner, canWrite: false, isManaged: false };

    expect(cardActionsOf(anOffer(), unmanaged, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      setAvailability: false,
      publish: "no",
      pause: true,
      remove: true,
    });
    expect(cardActionsOf(anOffer({ status: "DRAFT" }), unmanaged, "open").publish).toBe("no");
  });

  it.each(["DRAFT", "PAUSED"])(
    "publishes a %s offer for a catalog role in an open category; a draft's creator waits",
    (status) => {
      const offer = anOffer({ status });
      const creator = { ...owner, canPublish: false, isManaged: false };

      expect(cardActionsOf(offer, owner, "open").publish).toBe("yes");
      expect(cardActionsOf(offer, owner, "unknown").publish).toBe("yes");
      expect(cardActionsOf(offer, creator, "open").publish).toBe("after-verification");
      expect(cardActionsOf(offer, { ...creator, isManaged: true }, "open").publish).toBe(
        "after-verification",
      );
      expect(cardActionsOf(offer, owner, "closed").publish).toBe("no");
      expect(cardActionsOf(offer, { ...owner, canEdit: false }, "open").publish).toBe("no");
    },
  );

  it("offers a draft's creator the confirms and the stock save (BUG-021)", () => {
    const creator = { ...owner, canPublish: false, isManaged: false };

    expect(cardActionsOf(anOffer(), creator, "open")).toEqual({
      confirmPrice: true,
      confirmDetails: false,
      saveStock: true,
      setAvailability: false,
      publish: "no",
      pause: true,
      remove: true,
    });
    expect(cardActionsOf(aService(), creator, "open").confirmDetails).toBe(true);
  });

  it("never publishes an ended offer: it renews first", () => {
    expect(cardActionsOf(anOffer({ status: "EXPIRED" }), owner, "open").publish).toBe("no");
  });

  it("offers a role it doesn't know nothing to change", () => {
    const reader = { ...owner, canEdit: false, canWrite: false };

    expect(cardActionsOf(anOffer(), reader, "open")).toEqual({
      confirmPrice: false,
      confirmDetails: false,
      saveStock: false,
      setAvailability: false,
      publish: "no",
      pause: false,
      remove: false,
    });
  });
});
