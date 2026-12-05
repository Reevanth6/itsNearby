// @vitest-environment node
import { describe, expect, it } from "vitest";
import { queryString } from "./query";

describe("queryString", () => {
  it("is empty when no parameter is set", () => {
    expect(queryString({})).toBe("");
    expect(queryString({ q: undefined })).toBe("");
  });

  it("keeps the set parameters in order, encoded", () => {
    expect(queryString({ cluster: "HOME_SERVICES", parentId: undefined, q: "ನಲ್ಲಿ & tap" })).toBe(
      "?cluster=HOME_SERVICES&q=%E0%B2%A8%E0%B2%B2%E0%B3%8D%E0%B2%B2%E0%B2%BF+%26+tap",
    );
  });
});
