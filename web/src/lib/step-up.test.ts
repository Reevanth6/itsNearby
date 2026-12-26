import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";

// API-10.1 with STEP_UP and API-10.6 (ST-091): staff confirm it's them with a WhatsApp code before
// an admin action, and people before their file or the end of their account (ST-115); the token goes
// with that action.
type Auth = typeof import("./auth");
type StepUp = typeof import("./step-up");

const MINUTE = 60_000;

let auth: Auth;
let stepUp: StepUp;
let fetchMock: ReturnType<typeof vi.fn<typeof fetch>>;

function json(body: unknown, status = 200): Response {
  return new Response(JSON.stringify(body), {
    status,
    headers: { "Content-Type": "application/json" },
  });
}

async function signIn(): Promise<void> {
  fetchMock.mockResolvedValueOnce(
    json({
      accessToken: "access-1",
      accessExpiresAt: new Date(Date.now() + 15 * MINUTE).toISOString(),
      refreshToken: null,
      refreshExpiresAt: new Date(Date.now() + 30 * 24 * 60 * MINUTE).toISOString(),
      user: {
        id: "0193b000-0000-7000-8000-0000000000aa",
        phoneMasked: "+91******0001",
        displayName: null,
        preferredLocale: "en",
        roles: ["MODERATOR"],
        hasProviderAccess: false,
      },
      isNewUser: false,
    }),
  );
  await auth.verifyCode("challenge-1", "123456");
}

function requestAt(index: number): { url: string; init: RequestInit } {
  const [url, init] = fetchMock.mock.calls[index];
  return { url: String(url), init: init! };
}

beforeEach(async () => {
  vi.stubGlobal("BroadcastChannel", undefined);
  fetchMock = vi.fn<typeof fetch>();
  vi.stubGlobal("fetch", fetchMock);
  vi.resetModules();
  auth = await import("./auth");
  stepUp = await import("./step-up");
});

afterEach(() => {
  vi.unstubAllGlobals();
});

describe("step-up (API-10.6)", () => {
  it("asks for a STEP_UP code to the typed number, signed in", async () => {
    await signIn();
    const created = { challengeId: "step-1", maskedPhone: "+91******0001", resendAvailableAt: "" };
    fetchMock.mockResolvedValueOnce(json(created, 202));

    expect(await stepUp.startStepUp("ADMIN_ACTION", "en", "9999900001")).toEqual(created);
    const { url, init } = requestAt(1);
    expect(url).toMatch(/\/v1\/auth\/otp\/challenges$/);
    expect(JSON.parse(init.body as string)).toEqual({
      phone: "+919999900001",
      purpose: "STEP_UP",
      stepUpPurpose: "ADMIN_ACTION",
      locale: "en",
    });
    expect(init.headers).toMatchObject({ Authorization: "Bearer access-1" });
    expect((init.headers as Record<string, string>)["X-Device-Id"]).toMatch(/^[0-9a-f-]{36}$/);
  });

  it("leaves the number out, so the code goes to the account's own phone (ST-115)", async () => {
    await signIn();
    fetchMock.mockResolvedValueOnce(json({ challengeId: "step-1" }, 202));

    await stepUp.startStepUp("DATA_EXPORT", "en");

    expect(JSON.parse(requestAt(1).init.body as string)).toEqual({
      purpose: "STEP_UP",
      stepUpPurpose: "DATA_EXPORT",
      locale: "en",
    });
  });

  it("turns the WhatsApp code into a token for the purpose asked", async () => {
    await signIn();
    fetchMock.mockResolvedValueOnce(json({ stepUpToken: "step-token", expiresAt: "" }));

    expect(await stepUp.grantStepUp("step-1", "654321", "ADMIN_ACTION")).toBe("step-token");
    const { url, init } = requestAt(1);
    expect(url).toMatch(/\/v1\/auth\/step-up$/);
    expect(JSON.parse(init.body as string)).toEqual({
      challengeId: "step-1",
      code: "654321",
      purpose: "ADMIN_ACTION",
    });
  });

  it("sends extra headers with a signed-in change", async () => {
    await signIn();
    fetchMock.mockResolvedValueOnce(json({}));

    await auth.sendWithSession("/v1/admin/x", "POST", { a: 1 }, { "X-Step-Up-Token": "t" });

    expect(requestAt(1).init.headers).toEqual({
      "X-Step-Up-Token": "t",
      Authorization: "Bearer access-1",
      "Content-Type": "application/json",
    });
  });
});
