import { apiBaseUrl } from "@/lib/api";
import { ApiError, problemOf } from "@/lib/api-problem";
import { apiFetch } from "@/lib/faults/steps";
import { firstSignal, timeoutSignal } from "@/lib/timeout";

// A stalled request on a slow network must not hold the cross-tab refresh lock or the form.
const API_TIMEOUT_MS = 15_000;

export type CallOptions = {
  method?: string;
  body?: unknown;
  headers?: Record<string, string>;
  signal?: AbortSignal;
  /** Longer than `API_TIMEOUT_MS`, for a big answer. */
  timeoutMs?: number;
  /** The browser finishes the call, and takes a cookie it brings, though the page is left. */
  keepalive?: boolean;
};

/** A call to the API with the refresh cookie (DEC-009); an ApiError for every other answer. */
export async function call(path: string, options: CallOptions = {}): Promise<Response> {
  const headers: Record<string, string> = { ...options.headers };
  // Only with a body: logout reads an optional JSON body; an empty one with this header is 400.
  if (options.body !== undefined) headers["Content-Type"] = "application/json";
  const timeout = timeoutSignal(options.timeoutMs ?? API_TIMEOUT_MS);
  let response: Response;
  try {
    response = await apiFetch(`${apiBaseUrl()}${path}`, {
      method: options.method ?? "POST",
      credentials: "include",
      headers,
      body: options.body === undefined ? undefined : JSON.stringify(options.body),
      signal: options.signal === undefined ? timeout : firstSignal([options.signal, timeout]),
      keepalive: options.keepalive,
    });
  } catch {
    // Unreachable, or timed out: either way the user should check the connection and retry.
    throw new ApiError(0, "network", null);
  }
  if (!response.ok) throw await problemOf(response);
  return response;
}
