import { describe, expect, it } from "vitest";
import { aCategory, aDraft, aServiceCategory } from "./editor-fixtures";
import { EMPTY_EDITOR, editorReducer, type EditorState } from "./editor-state";

// ST-053 slice e2 (D-E2-6, E2-UX2): a change of category clears what the new one doesn't take and
// says so once; going back brings the values back; the same category read again only renames.

const fans = aCategory();
const yoga = aServiceCategory();

function withFans(): EditorState {
  const chosen = editorReducer(EMPTY_EDITOR, { type: "category", category: fans });
  return editorReducer(chosen, { type: "change", change: aDraft({ mrp: "2,999" }) });
}

describe("editorReducer", () => {
  it("shapes the first draft to its category and clears nothing", () => {
    const state = editorReducer(EMPTY_EDITOR, { type: "category", category: fans });
    expect(state).toMatchObject({ category: fans, cleared: null });
    expect(state.remembered.size).toBe(0);
  });

  it("clears what the new category doesn't take, says so, and remembers the old draft", () => {
    const state = editorReducer(withFans(), { type: "category", category: yoga });
    expect(state.cleared).toEqual({
      categoryName: "Yoga classes",
      parts: ["mrp", "stock", "details"],
      detailsCount: 1,
    });
    expect(state.draft).toMatchObject({ mrp: "", stockStatus: "", name: "Usha ceiling fan" });
    expect(state.remembered.get(fans.id)?.mrp).toBe("2,999");
  });

  it("brings the values back when the old category is chosen again", () => {
    const away = editorReducer(withFans(), { type: "category", category: yoga });
    const back = editorReducer(away, { type: "category", category: fans });
    expect(back.draft).toMatchObject({ mrp: "2,999", stockStatus: "IN_STOCK" });
    expect(back.draft.attributes.get("fabric")).toBe("COTTON_SILK");
  });

  it("only renames when the same category is read again, keeping every value", () => {
    const before = withFans();
    const renamed = { ...fans, name: "ಫ್ಯಾನ್‌ಗಳು" };
    const after = editorReducer(before, { type: "category", category: renamed });
    expect(after.category).toBe(renamed);
    expect(after.draft).toBe(before.draft);
  });

  it("takes a change, and the cleared line goes with it", () => {
    const away = editorReducer(withFans(), { type: "category", category: yoga });
    const typed = editorReducer(away, { type: "change", change: { name: "Yoga" } });
    expect(typed.draft.name).toBe("Yoga");
    expect(typed.cleared).toBeNull();
  });
});
