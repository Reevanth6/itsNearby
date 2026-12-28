import { describe, expect, it } from "vitest";
import { problemsNow, type FieldProblems } from "./field-problems";

type Values = { name: string; city: string };

const check = (values: Values): FieldProblems => {
  const problems: FieldProblems = {};
  if (values.name === "") problems.name = "Enter a name.";
  else if (values.name.length > 5) problems.name = "Use 5 characters or fewer.";
  if (values.city === "") problems.city = "Enter a city.";
  return problems;
};
const empty: Values = { name: "", city: "" };
const refused = { canRecheck: true, problems: check(empty), values: empty };

describe("a refused form's messages (BUG-050, NFR-11)", () => {
  it("keeps a message while its field is wrong, and drops it once it is right", () => {
    expect(problemsNow(refused, empty, check)).toEqual({
      name: "Enter a name.",
      city: "Enter a city.",
    });
    expect(problemsNow(refused, { name: "Asha", city: "" }, check)).toEqual({
      city: "Enter a city.",
    });
    expect(problemsNow(refused, { name: "Asha", city: "Bengaluru" }, check)).toEqual({});
  });

  it("says what is wrong now, not what was wrong at the press", () => {
    expect(problemsNow(refused, { name: "Asha Stores", city: "" }, check).name).toBe(
      "Use 5 characters or fewer.",
    );
  });

  it("says nothing of a field the press didn't refuse", () => {
    const nameOnly = { ...refused, problems: { name: "Enter a name." } };
    expect(problemsNow(nameOnly, empty, check)).toEqual({ name: "Enter a name." });
  });

  it("says nothing before a press", () => {
    expect(problemsNow(null, empty, check)).toEqual({});
  });

  it("keeps what only the API can tell until its own field is edited", () => {
    const sent = { name: "Asha", city: "Mysuru" };
    const problems = { name: "Take the number out.", city: "Choose a city we serve." };
    const byApi = { canRecheck: false, problems, values: sent };
    expect(problemsNow(byApi, sent, check)).toEqual(problems);
    expect(problemsNow(byApi, { ...sent, name: "Ash" }, check)).toEqual({ city: problems.city });
  });

  it("says the form's own problem of a field the API refused, once it is that", () => {
    const sent = { name: "Asha", city: "Mysuru" };
    const byApi = { canRecheck: false, problems: { name: "Take the number out." }, values: sent };
    expect(problemsNow(byApi, { ...sent, name: "" }, check)).toEqual({ name: "Enter a name." });
  });

  it("drops a message another field's edit put right", () => {
    const differ = (values: Values): FieldProblems =>
      values.name === values.city ? { city: "The two are the same." } : {};
    const same = { name: "Hosur", city: "Hosur" };
    const twice = { canRecheck: true, problems: differ(same), values: same };
    expect(problemsNow(twice, same, differ)).toEqual({ city: "The two are the same." });
    expect(problemsNow(twice, { ...same, name: "Asha" }, differ)).toEqual({});
  });

  it("asks the form where a field's value is, if its name doesn't say", () => {
    const sent = { rows: ["9 to 5", "10 to 6"] };
    const byApi = { canRecheck: false, problems: { "row 1": "Too long." }, values: sent };
    const read = (values: typeof sent, field: string) => values.rows[Number(field.slice(4))];
    const none = () => ({});
    expect(problemsNow(byApi, { rows: ["9 to 1", "10 to 6"] }, none, read)).toEqual(byApi.problems);
    expect(problemsNow(byApi, { rows: ["9 to 5", "10 to 5"] }, none, read)).toEqual({});
  });
});
