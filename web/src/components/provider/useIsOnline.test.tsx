import { renderToString } from "react-dom/server";
import { describe, expect, it, vi } from "vitest";
import { useIsOnline } from "./useIsOnline";

// ST-053 slice b (design §12 "Offline"): the browser says whether it is online; the server can't.

function Probe() {
  return <p>{useIsOnline() ? "online" : "offline"}</p>;
}

describe("useIsOnline", () => {
  it("says online in the server render, whatever the browser will say", () => {
    vi.spyOn(navigator, "onLine", "get").mockReturnValue(false);
    expect(renderToString(<Probe />)).toContain("online");
    expect(renderToString(<Probe />)).not.toContain("offline");
  });
});
