import { describe, expect, it } from "vitest";
import { profileActionOf } from "./profile-action";

// ST-042 (design §4; security review S-3): the action a profile URL may run after sign-in.
describe("profile actions in the URL (S-3)", () => {
  it.each([
    ["call", "call"],
    ["directions", "directions"],
    [["directions", "call"], "directions"],
    ["tel:+911234567890", null],
    [undefined, null],
  ] as const)("reads %j as %j", (value, expected) => {
    expect(profileActionOf(value as string | string[] | undefined)).toBe(expected);
  });
});
