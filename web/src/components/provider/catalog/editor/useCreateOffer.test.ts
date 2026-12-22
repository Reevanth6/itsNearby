import { act, renderHook } from "@testing-library/react";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import type { OfferOutcome, Written } from "@/lib/offers-api";
import { useCreateOffer, type SaveAnswer } from "./useCreateOffer";

// ST-053 slice e2 (design §41.10 "Saving", D-E2-5, S-75, S-94): one key per body, kept until a
// definite answer; "Try again" sends the same key and body, never while one is under way.

vi.mock("../../use-call-guard", () => ({
  useCallGuard: () => () => ({ signal: new AbortController().signal, userId: "user-1" }),
}));
const offers = vi.hoisted(() => ({
  createOffer: vi.fn<(...args: unknown[]) => Promise<OfferOutcome<Written>>>(),
}));
vi.mock("@/lib/offers-api", async (original) => ({
  ...(await original<typeof import("@/lib/offers-api")>()),
  createOffer: offers.createOffer,
}));
const ids = vi.hoisted(() => ({ next: 0 }));
vi.mock("@/lib/random-id", () => ({ randomId: () => `key-${++ids.next}` }));

const written = { offer: { id: "offer-1" }, isReplayed: false } as unknown as Written;
const body = Object.freeze({ name: "Fan" });

beforeEach(() => {
  ids.next = 0;
  offers.createOffer.mockReset().mockResolvedValue({ status: "found", value: written });
});
afterEach(() => vi.useRealTimers());

async function run(call: () => Promise<SaveAnswer>): Promise<SaveAnswer> {
  let answer: SaveAnswer = { kind: "ignored" };
  await act(async () => {
    answer = await call();
  });
  return answer;
}

const keysSent = () => offers.createOffer.mock.calls.map((call) => call[1]);

describe("useCreateOffer", () => {
  it("saves with a new key each time, the frozen body as given", async () => {
    const { result } = renderHook(() => useCreateOffer());
    expect(await run(() => result.current.save(body))).toEqual({ kind: "saved", written });
    await run(() => result.current.save(body));
    expect(keysSent()).toEqual(["key-1", "key-2"]);
    expect(offers.createOffer.mock.calls[0]?.[0]).toBe(body);
    expect(result.current.state).toEqual({ isSending: false, held: null });
  });

  it.each([
    ["offline", { status: "offline" }],
    ["a 5xx", { status: "unavailable" }],
    ["a 503 lookup", { status: "lookup-down" }],
    ["a 429 with no wait", { status: "rate-limited", retryAfterSeconds: null }],
    ["the same key still running", { status: "refused", code: "idempotency_in_progress" }],
  ] as const)("holds the key on %s, and Try again sends it again", async (_, outcome) => {
    offers.createOffer.mockResolvedValueOnce(outcome as OfferOutcome<Written>);
    const { result } = renderHook(() => useCreateOffer());
    expect(await run(() => result.current.save(body))).toEqual({ kind: "unknown" });
    expect(result.current.state).toEqual({ isSending: false, held: { waitSeconds: null } });
    expect(await run(() => result.current.save({ other: true }))).toEqual({ kind: "ignored" });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "saved", written });
    expect(keysSent()).toEqual(["key-1", "key-1"]);
    expect(offers.createOffer.mock.calls[1]?.[0]).toBe(body);
  });

  it.each([
    ["a 400", { status: "invalid", fields: [{ field: "sku", code: "invalid" }] }],
    ["a 401", { status: "signed-out" }],
    ["a reused key", { status: "refused", code: "idempotency_key_reused" }],
    ["a blocked publish", { status: "blocked", fields: [] }],
    ["a 413", { status: "too-large" }],
  ] as const)("drops the key on %s", async (_, outcome) => {
    offers.createOffer.mockResolvedValueOnce(outcome as OfferOutcome<Written>);
    const { result } = renderHook(() => useCreateOffer());
    expect(await run(() => result.current.save(body))).toEqual({
      kind: "refused",
      refusal: outcome,
      isRetry: false,
    });
    expect(result.current.state.held).toBeNull();
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "ignored" });
    await run(() => result.current.save(body));
    expect(keysSent()).toEqual(["key-1", "key-2"]);
  });

  it("says a refusal answers a Try again", async () => {
    const conflict = { status: "invalid", fields: [{ field: "catalogItemId", code: "conflict" }] };
    offers.createOffer.mockResolvedValueOnce({ status: "offline" });
    offers.createOffer.mockResolvedValueOnce(conflict as OfferOutcome<Written>);
    const { result } = renderHook(() => useCreateOffer());
    await run(() => result.current.save(body));
    expect(await run(() => result.current.tryAgain())).toEqual({
      kind: "refused",
      refusal: conflict,
      isRetry: true,
    });
  });

  it("waits out a 429's Retry-After before Try again sends", async () => {
    vi.useFakeTimers();
    offers.createOffer.mockResolvedValueOnce({ status: "rate-limited", retryAfterSeconds: 30 });
    const { result } = renderHook(() => useCreateOffer());
    await run(() => result.current.save(body));
    expect(result.current.state.held).toEqual({ waitSeconds: 30 });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "ignored" });
    await act(async () => vi.advanceTimersByTime(29_999));
    expect(result.current.state.held).toEqual({ waitSeconds: 30 });
    await act(async () => vi.advanceTimersByTime(1));
    expect(result.current.state.held).toEqual({ waitSeconds: null });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "saved", written });
  });

  it("drops what it holds on Discard, and its wait with it", async () => {
    vi.useFakeTimers();
    offers.createOffer.mockResolvedValueOnce({ status: "rate-limited", retryAfterSeconds: 5 });
    const { result, unmount } = renderHook(() => useCreateOffer());
    await run(() => result.current.save(body));
    act(() => result.current.discard());
    expect(result.current.state).toEqual({ isSending: false, held: null });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "ignored" });
    await run(() => result.current.save(body));
    expect(keysSent()).toEqual(["key-1", "key-2"]);
    unmount();
    expect(vi.getTimerCount()).toBe(0);
  });

  it("sends nothing more, and discards nothing, while a send is under way", async () => {
    let answer: (value: OfferOutcome<Written>) => void = () => undefined;
    offers.createOffer.mockReturnValueOnce(new Promise((resolve) => (answer = resolve)));
    const { result } = renderHook(() => useCreateOffer());
    let first: Promise<SaveAnswer> = Promise.resolve({ kind: "ignored" });
    act(() => {
      first = result.current.save(body);
    });
    expect(result.current.state.isSending).toBe(true);
    expect(await run(() => result.current.save(body))).toEqual({ kind: "ignored" });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "ignored" });
    act(() => result.current.discard());
    await act(async () => answer({ status: "offline" }));
    expect(await first).toEqual({ kind: "unknown" });
    expect(offers.createOffer).toHaveBeenCalledTimes(1);
  });

  it("holds the attempt if the call throws, and lets the next one go", async () => {
    offers.createOffer.mockRejectedValueOnce(new Error("lost"));
    const { result } = renderHook(() => useCreateOffer());
    expect(await run(() => result.current.save(body))).toEqual({ kind: "unknown" });
    expect(await run(() => result.current.tryAgain())).toEqual({ kind: "saved", written });
  });
});
