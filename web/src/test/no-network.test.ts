import { expect, it } from "vitest";

it("BUG-029: a unit test that forgets to replace fetch reaches no server", async () => {
  await expect(fetch("http://localhost:5080/health/live")).rejects.toThrow(/without replacing it/);
});
