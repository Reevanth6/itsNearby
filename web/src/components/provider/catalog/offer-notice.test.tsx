import { act, render } from "@testing-library/react";
import { useState } from "react";
import { describe, expect, it } from "vitest";
import {
  OfferNoticeProvider,
  useOfferNotice,
  useStartCategory,
  useStartFocus,
  type NoticeScope,
  type OfferNoticeStore,
  type SavedNotice,
  type StartFocus,
} from "./offer-notice";

// ST-053 slice e2 (design §41.10 "The notice and the way back", D-E2-7, S-91 to S-93): the shell's
// one entry, for one person, business and branch, read once and cleared by any read or a change
// of person.

const MEERA: NoticeScope = { userId: "user-1", businessId: "business-1", branchId: "branch-1" };
const notice = (scope: NoticeScope = MEERA): SavedNotice => ({
  scope,
  title: { text: "Usha ceiling fan", lang: undefined },
  outcome: "draft",
  category: { id: "category-1", name: "Fans" },
});

const seen: { store: OfferNoticeStore | null } = { store: null };
function Probe() {
  seen.store = useOfferNotice();
  return null;
}
const store = () => seen.store!;

const renderFor = (userId: string | null) =>
  render(
    <OfferNoticeProvider userId={userId}>
      <Probe />
    </OfferNoticeProvider>,
  );

describe("the shell's notice store", () => {
  it("gives the notice to its own scope once", () => {
    renderFor("user-1");
    store().putSaved(notice());
    expect(store().takeSaved(MEERA)).toEqual(notice());
    expect(store().takeSaved(MEERA)).toBeNull();
  });

  it.each([
    ["another branch", { ...MEERA, branchId: "branch-2" }],
    ["another business", { ...MEERA, businessId: "business-2" }],
    ["another person", { ...MEERA, userId: "user-2" }],
  ])("gives %s nothing, and that read clears it", (_, other) => {
    renderFor("user-1");
    store().putSaved(notice());
    expect(store().takeSaved(other)).toBeNull();
    expect(store().takeSaved(MEERA)).toBeNull();
  });

  it("keeps nothing put for another person", () => {
    renderFor("user-1");
    const theirs = { ...MEERA, userId: "user-2" };
    store().putSaved(notice(theirs));
    store().putStart(theirs, "category-1");
    expect(store().takeSaved(theirs)).toBeNull();
    expect(store().takeStart(theirs)).toBeNull();
  });

  it("gives the category to start in once", () => {
    renderFor("user-1");
    store().putStart(MEERA, "category-1");
    expect(store().takeStart({ ...MEERA, branchId: "branch-2" })).toBeNull();
    store().putStart(MEERA, "category-1");
    expect(store().peekStart({ ...MEERA, branchId: "branch-2" })).toBeNull();
    expect(store().peekStart(MEERA)).toBe("category-1");
    expect(store().peekStart(MEERA)).toBe("category-1");
    expect(store().takeStart(MEERA)).toBe("category-1");
    expect(store().takeStart(MEERA)).toBeNull();
    expect(store().peekStart(MEERA)).toBeNull();
  });

  it("clears everything when another person signs in, and keeps it across a re-render", () => {
    const view = renderFor("user-1");
    store().putSaved(notice());
    act(() => store().setUnsaved(true));
    view.rerender(
      <OfferNoticeProvider userId="user-1">
        <Probe />
      </OfferNoticeProvider>,
    );
    expect(store().isUnsaved).toBe(true);
    store().putStart(MEERA, "category-1");
    view.rerender(
      <OfferNoticeProvider userId="user-2">
        <Probe />
      </OfferNoticeProvider>,
    );
    expect(store().isUnsaved).toBe(false);
    expect(store().takeSaved({ ...MEERA, userId: "user-2" })).toBeNull();
    expect(store().takeStart({ ...MEERA, userId: "user-2" })).toBeNull();
  });

  it("keeps nothing outside a shell", () => {
    render(<Probe />);
    store().putSaved(notice());
    store().putStart(MEERA, "category-1");
    store().setUnsaved(true);
    expect(store().takeSaved(MEERA)).toBeNull();
    expect(store().takeStart(MEERA)).toBeNull();
    expect(store().peekStart(MEERA)).toBeNull();
    expect(store().isUnsaved).toBe(false);
  });
});

describe("useStartCategory (an editor opening from Add another)", () => {
  const opened: { start: string | null } = { start: null };
  function Opening() {
    opened.start = useStartCategory(MEERA);
    return null;
  }
  /** Another page that puts its own start in the same render, after the editor read its own. */
  function PutsAfter({ categoryId }: { categoryId: string }) {
    const store = useOfferNotice();
    useState(() => store.putStart(MEERA, categoryId));
    return null;
  }
  const tree = (isOpen: boolean, after?: string) => (
    <OfferNoticeProvider userId="user-1">
      <Probe />
      {isOpen && <Opening />}
      {isOpen && after !== undefined && <PutsAfter categoryId={after} />}
    </OfferNoticeProvider>
  );
  /** The shell first, with `left` put as the list's "Add another" would, then the editor opens. */
  const open = (left: string | null, after?: string, scope = MEERA) => {
    const view = render(tree(false));
    if (left !== null) store().putStart(scope, left);
    view.rerender(tree(true, after));
  };

  it("starts in the category left, and takes it", () => {
    open("category-2");
    expect(opened.start).toBe("category-2");
    expect(store().peekStart(MEERA)).toBeNull();
  });

  it("starts in none when none was left for it, and leaves another branch's", () => {
    const other = { ...MEERA, branchId: "branch-2" };
    open("category-2", undefined, other);
    expect(opened.start).toBeNull();
    expect(store().peekStart(other)).toBe("category-2");
  });

  it("leaves a start put after it read its own, for the page that put it", () => {
    open("category-2", "category-1");
    expect(opened.start).toBe("category-2");
    expect(store().peekStart(MEERA)).toBe("category-1");
  });
});

// ST-053 slice e3b (S-104): where the list's "Change price" and "Renew" open one offer's editor.
describe("the start focus slot", () => {
  it("gives the focus to its own offer once; a read for another offer clears it", () => {
    renderFor("user-1");
    store().putFocus(MEERA, "offer-1", "price");
    expect(store().peekFocus(MEERA, "offer-2")).toBeNull();
    expect(store().peekFocus({ ...MEERA, branchId: "branch-2" }, "offer-1")).toBeNull();
    expect(store().peekFocus(MEERA, "offer-1")).toBe("price");
    expect(store().takeFocus(MEERA, "offer-1")).toBe("price");
    expect(store().takeFocus(MEERA, "offer-1")).toBeNull();
    store().putFocus(MEERA, "offer-1", "renew");
    expect(store().takeFocus(MEERA, "offer-2")).toBeNull();
    expect(store().peekFocus(MEERA, "offer-1")).toBeNull();
  });

  it("keeps nothing put for another person, or after another signs in", () => {
    const view = renderFor("user-1");
    const theirs = { ...MEERA, userId: "user-2" };
    store().putFocus(theirs, "offer-1", "price");
    expect(store().peekFocus(theirs, "offer-1")).toBeNull();
    store().putFocus(MEERA, "offer-1", "price");
    view.rerender(
      <OfferNoticeProvider userId="user-2">
        <Probe />
      </OfferNoticeProvider>,
    );
    store().putFocus(theirs, "offer-1", "renew");
    expect(store().peekFocus(MEERA, "offer-1")).toBeNull();
    expect(store().takeFocus(theirs, "offer-1")).toBe("renew");
  });

  it("keeps nothing outside a shell", () => {
    render(<Probe />);
    store().putFocus(MEERA, "offer-1", "price");
    expect(store().peekFocus(MEERA, "offer-1")).toBeNull();
    expect(store().takeFocus(MEERA, "offer-1")).toBeNull();
  });
});

describe("useStartFocus (an editor opening from Change price or Renew)", () => {
  const opened: { start: StartFocus | null } = { start: null };
  function Opening() {
    opened.start = useStartFocus(MEERA, "offer-1");
    return null;
  }
  function PutsAfter({ focus }: { focus: StartFocus }) {
    const store = useOfferNotice();
    useState(() => store.putFocus(MEERA, "offer-1", focus));
    return null;
  }
  const tree = (isOpen: boolean, after?: StartFocus) => (
    <OfferNoticeProvider userId="user-1">
      <Probe />
      {isOpen && <Opening />}
      {isOpen && after !== undefined && <PutsAfter focus={after} />}
    </OfferNoticeProvider>
  );
  const open = (left: StartFocus | null, after?: StartFocus, offerId = "offer-1") => {
    const view = render(tree(false));
    if (left !== null) store().putFocus(MEERA, offerId, left);
    view.rerender(tree(true, after));
  };

  it("starts where the list said, and takes it", () => {
    open("price");
    expect(opened.start).toBe("price");
    expect(store().peekFocus(MEERA, "offer-1")).toBeNull();
  });

  it("leaves another offer's entry for it", () => {
    open("renew", undefined, "offer-2");
    expect(opened.start).toBeNull();
    expect(store().peekFocus(MEERA, "offer-2")).toBe("renew");
  });

  it("leaves an entry put after it read its own", () => {
    open("price", "renew");
    expect(opened.start).toBe("price");
    expect(store().peekFocus(MEERA, "offer-1")).toBe("renew");
  });
});

// S-117 (S-104): "Change price" then Add starts in no category, and the focus is left for its
// offer.
describe("the two start slots apart", () => {
  it("a focus left for an offer starts Add in no category", () => {
    const opened: { start: string | null } = { start: "unset" };
    function Adding() {
      opened.start = useStartCategory(MEERA);
      return null;
    }
    const tree = (isOpen: boolean) => (
      <OfferNoticeProvider userId="user-1">
        <Probe />
        {isOpen && <Adding />}
      </OfferNoticeProvider>
    );
    const view = render(tree(false));
    store().putFocus(MEERA, "offer-1", "price");
    view.rerender(tree(true));
    expect(opened.start).toBeNull();
    expect(store().peekFocus(MEERA, "offer-1")).toBe("price");
  });
});
