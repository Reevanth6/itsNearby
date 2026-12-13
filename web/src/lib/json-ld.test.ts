import { describe, expect, it } from "vitest";
import { jsonLdText } from "./json-ld";

// ST-042 (security review S-4, architect review §11): provider text can't end the JSON-LD block.
describe("JSON-LD text", () => {
  it("can't be closed by a name holding </script>", () => {
    const text = jsonLdText({ name: "</script><script>alert(1)</script>" });

    expect(text).not.toMatch(/[<>]/);
    expect(text).not.toContain("</script");
  });

  it("escapes &, U+2028 and U+2029 and reads back as the same value", () => {
    const value = { name: "A & B <b>\u2028\u2029", rating: 4.5, tags: ["x"] };
    const text = jsonLdText(value);

    expect(text).not.toMatch(/[&\u2028\u2029]/);
    expect(JSON.parse(text)).toEqual(value);
  });
});
