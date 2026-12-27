import { act, cleanup, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, expect, vi } from "vitest";

// What the tests of a sign-out share (API-10.5, DEC-097): this tab's session as a page loads it,
// the API's answers in the order they are asked for, and the browser's other tabs.

type Auth = typeof import("./auth");
type Notes = typeof import("./sign-out-note");
export type Answer = Response | "unreachable";

export const NOTE = "itsnearby.signOut";
export const HINT = "itsnearby.signedIn";
export const REFRESH = "/v1/auth/token/refresh";
export const LOGOUT = "/v1/auth/logout";
export const VERIFY = "/v1/auth/otp/verify";

export const channel = {
  posted: [] as unknown[],
  listener: null as ((event: MessageEvent) => void) | null,
};
class FakeChannel {
  addEventListener(_type: "message", listener: (event: MessageEvent) => void): void {
    channel.listener = listener;
  }

  postMessage(data: unknown): void {
    channel.posted.push(data);
  }
}

export const session = (accessToken: string) => ({
  accessToken,
  accessExpiresAt: new Date(Date.now() + 15 * 60_000).toISOString(),
  user: { id: "u1", phoneMasked: "+91******0001", displayName: null, preferredLocale: "en" },
});
export const signedIn = (accessToken: string) => Response.json(session(accessToken));
export const done = () => new Response(null, { status: 204 });
export const refused = (status: number) =>
  Response.json({ status, code: "x", detail: "…" }, { status });

export let auth: Auth;
export let notes: Notes;
let answers: { path: string; answer: Answer | Promise<Answer> }[];
/** Each call as "<path> <token> <body>", in the order sent. */
export let calls: string[];

/** The API's next answers, in the order they are asked for; anything else asked fails the test. */
export function api(...next: [path: string, answer: Answer | Promise<Answer>][]): void {
  answers.push(...next.map(([path, answer]) => ({ path, answer })));
}

/** A page load: the module as new, the browser's storage as it was. */
export async function loadPage(): Promise<void> {
  vi.resetModules();
  auth = await import("./auth");
  notes = await import("./sign-out-note");
}

export async function signIn(token = "old"): Promise<void> {
  api([VERIFY, signedIn(token)]);
  await auth.verifyCode("challenge-1", "123456");
  calls.length = 0;
  channel.posted.length = 0;
}

beforeEach(async () => {
  localStorage.clear();
  answers = [];
  calls = [];
  channel.posted = [];
  vi.stubGlobal("BroadcastChannel", FakeChannel);
  vi.stubGlobal("fetch", async (url: string, init: RequestInit) => {
    const path = new URL(url).pathname;
    const headers = init.headers as Record<string, string>;
    const token = headers.Authorization?.replace("Bearer ", "") ?? "cookie";
    calls.push([path, token, path === LOGOUT ? (init.body ?? "") : ""].join(" ").trim());
    expect(answers[0]).toMatchObject({ path });
    const answer = await answers.shift()!.answer;
    if (answer === "unreachable") throw new TypeError("Failed to fetch");
    return answer;
  });
  await loadPage();
});

afterEach(() => {
  cleanup();
  expect(answers).toEqual([]);
  vi.unstubAllGlobals();
  vi.restoreAllMocks();
  Reflect.deleteProperty(navigator, "locks");
});

/** What the person is told; read as the page reads it. */
export const told = () => renderHook(() => notes.useSignOutNote()).result.current;
export const noted = () => localStorage.getItem(NOTE);
export const status = () => auth.getSession().status;

/** What another tab of this browser says. */
export function hear(data: unknown): void {
  act(() => channel.listener!({ data } as MessageEvent));
}

/** An answer that comes when the test says so. */
export function later(): { answer: Promise<Answer>; give: (answer: Answer) => void } {
  let give!: (answer: Answer) => void;
  return { answer: new Promise((resolve) => (give = resolve)), give: (answer) => give(answer) };
}

export const settled = () => new Promise((resolve) => setTimeout(resolve, 0));

/** The browser's lock, held by another tab until released. */
export function holdLock(): { release: () => void } {
  let release!: () => void;
  const held = new Promise<void>((resolve) => (release = resolve));
  const locks = { request: (_name: string, work: () => Promise<unknown>) => held.then(work) };
  Object.defineProperty(navigator, "locks", { value: locks, configurable: true });
  return { release: () => release() };
}
