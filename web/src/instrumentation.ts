import type { Instrumentation } from "next";
import { reportServerError, startSending } from "@/lib/faults/server";

/** Next.js calls this once, when its server starts. */
export function register(): void {
  startSending();
}

/** Next.js calls this for every error its server didn't handle (ST-088 design §4). */
export const onRequestError: Instrumentation.onRequestError = (error, request, context) => {
  reportServerError(error, request.path, context.routePath, context.routeType);
};
