import { describe, expect, it } from "vitest";
import { ApiError, problemOf } from "./api-problem";

// 03 §4.2: a failed response read as a problem; ST-053 slice b (AC-b7) reads its errors[].

function problem(status: number, body: unknown, headers: Record<string, string> = {}): Response {
  return new Response(typeof body === "string" ? body : JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/problem+json", ...headers },
  });
}

describe("problemOf", () => {
  it("reads the status, the code and Retry-After", async () => {
    const error = await problemOf(problem(429, { code: "rate_limited" }, { "Retry-After": "30" }));
    expect(error).toBeInstanceOf(ApiError);
    expect(error).toMatchObject({ status: 429, code: "rate_limited", retryAfterSeconds: 30 });
    expect(error.fieldErrors).toEqual([]);
  });

  it("keeps the well-formed items of errors[], for a form to show under each field", async () => {
    const body = {
      code: "validation_failed",
      errors: [
        { field: "website", code: "https_required", message: "website must be https." },
        { field: "description" },
        "not an item",
        null,
      ],
    };
    expect((await problemOf(problem(400, body))).fieldErrors).toEqual([
      { field: "website", code: "https_required" },
    ]);
  });

  it.each([
    ["missing", { code: "validation_failed" }],
    ["not a list", { code: "validation_failed", errors: "website" }],
  ])("has no field errors when errors[] is %s", async (_, body) => {
    expect((await problemOf(problem(400, body))).fieldErrors).toEqual([]);
  });

  it("keeps the code unknown for a body that isn't problem+json", async () => {
    const error = await problemOf(
      problem(502, "<html>Bad gateway</html>", { "Retry-After": "soon" }),
    );
    expect(error).toMatchObject({ status: 502, code: "unknown", retryAfterSeconds: null });
  });

  it("keeps the code unknown when the code isn't text", async () => {
    expect(await problemOf(problem(400, { code: 400 }))).toMatchObject({ code: "unknown" });
  });
});

describe("problemOf's candidates (ST-053 design §30 item 3)", () => {
  it("keeps a 409's candidates as sent, for the caller to check", async () => {
    const candidates = [{ businessId: "b-1", name: "Lakshmi Stores", claimable: true }];
    const body = { code: "duplicate_business_suspected", candidates };
    expect((await problemOf(problem(409, body))).candidates).toEqual(candidates);
  });

  it("has no candidates when the problem has none, or isn't problem+json", async () => {
    expect((await problemOf(problem(409, { code: "conflict" }))).candidates).toBeUndefined();
    expect((await problemOf(problem(502, "<html>"))).candidates).toBeUndefined();
  });
});
