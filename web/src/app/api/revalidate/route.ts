import { revalidateTag } from "next/cache";
import { branchTag } from "@/lib/profile-api";
import { branchIdOf, configuredSecret, isAuthorised, readBoundedBody } from "@/lib/revalidate";

// ST-051 slice 4c (DEC-046; design §22.4, §25; security S-8, S-11, S-12): the worker refreshes a
// branch's cached profile after an edit. Outside the middleware's matcher; only POST is exported,
// so other methods get 405. Logs nothing about the header, the secret or the body, and a refused
// call logs nothing at all, so a forger can't fill the log.
export const dynamic = "force-dynamic";

const NO_STORE = { "Cache-Control": "no-store" };

function answer(status: number): Response {
  return new Response(null, { status, headers: NO_STORE });
}

export async function POST(request: Request): Promise<Response> {
  const secret = configuredSecret();
  if (secret === null || !isAuthorised(request.headers.get("authorization"), secret)) {
    return answer(401);
  }
  const body = await readBoundedBody(request);
  const branchId = body === null ? null : branchIdOf(body);
  if (branchId === null) return answer(400);
  revalidateTag(branchTag(branchId));
  return answer(204);
}
