import { describe, expect, it } from "vitest";
import { shopTitleOf } from "./profile-names";

// Whose page it is (DEC-084). The cases are the API's own (`BranchNamesTests`), so that a shop's
// page and its search card say the same name.

const branch = (
  businessName: string,
  name: string,
  businessNameKn: string | null = null,
  nameKn: string | null = null,
) => ({
  businessName,
  name,
  businessNameKn,
  nameKn,
});

describe("shopTitleOf", () => {
  it("says the business, then the branch an owner named by its area", () => {
    expect(shopTitleOf(branch("Sri Balaji Electricals", "Jayanagar"), "en")).toEqual({
      title: "Sri Balaji Electricals",
      branchLine: "Jayanagar",
      full: "Sri Balaji Electricals – Jayanagar",
    });
  });

  it.each([
    ["Sharma Plumbing", "Sharma Plumbing", "Sharma Plumbing"],
    ["Sharma Plumbing", "Sharma Plumbing Koramangala", "Sharma Plumbing Koramangala"],
    ["Sri Lakshmi Electricals and Sons", "Lakshmi Electricals", "Sri Lakshmi Electricals and Sons"],
    ["Sharma Plumbing", "SHARMA  plumbing – HSR", "SHARMA  plumbing – HSR"],
    ["ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್ ಕೋರಮಂಗಲ"],
    ["ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್", "ಶರ್\u200cಮಾ ಪ್ಲಂಬಿಂಗ್", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್"],
    ["Ｓｈａｒｍａ Plumbing", "Sharma Plumbing HSR", "Sharma Plumbing HSR"],
    ["Sharma Plumbing", "–", "Sharma Plumbing"],
    ["!!", "Koramangala", "Koramangala"],
    ["!!", "–", "!!"],
  ])("%s and %s: one name says both, %s", (businessName, name, title) =>
    expect(shopTitleOf(branch(businessName, name), "en")).toEqual({
      title,
      branchLine: null,
      full: title,
    }),
  );

  it.each([
    ["Ram Stores", "Ramesh Stores"],
    ["Ram", "Ramesh Stores"],
    ["Plumbing Sharma", "Sharma Plumbing HSR"],
    ["ಶರ್ಮಾ", "ಶರ್ ಮಾ ಪ್ಲಂಬಿಂಗ್"],
  ])("%s and %s are two names", (businessName, name) =>
    expect(shopTitleOf(branch(businessName, name), "en").full).toBe(`${businessName} – ${name}`),
  );

  const [en, kn] = ["Sharma Plumbing", "ಶರ್ಮಾ ಪ್ಲಂಬಿಂಗ್"];
  it.each([
    [en, kn, "Koramangala", "ಕೋರಮಂಗಲ", `${kn} – ಕೋರಮಂಗಲ`],
    [en, kn, `${en} HSR`, `${kn} ಎಚ್ಎಸ್ಆರ್`, `${kn} ಎಚ್ಎಸ್ಆರ್`],
    [en, kn, `${en} Home Visits`, "ಮನೆ ಭೇಟಿ ಸೇವೆ", `${kn} – ಮನೆ ಭೇಟಿ ಸೇವೆ`],
    [en, kn, `${en} Home Visits`, null, `${en} Home Visits`],
    [en, kn, "Koramangala", null, `${kn} – Koramangala`],
    [en, null, `${en} Koramangala`, `${kn} ಕೋರಮಂಗಲ`, `${kn} ಕೋರಮಂಗಲ`],
    [en, null, "Koramangala", "ಕೋರಮಂಗಲ", `${en} – ಕೋರಮಂಗಲ`],
    [en, null, en, kn, kn],
    [en, kn, en, null, kn],
  ])(
    "in Kannada, judged in one script: %s, %s, %s, %s",
    (business, businessKn, name, nameKn, full) =>
      expect(shopTitleOf(branch(business, name, businessKn, nameKn), "kn").full).toBe(full),
  );
});
