import { beforeEach, describe, expect, it } from "vitest";
import { home, kept, koramangala, store } from "@/test/stored-location";
import {
  api,
  auth,
  done,
  hear,
  HINT,
  loadPage,
  LOGOUT,
  noted,
  REFRESH,
  refused,
  signIn,
  status,
} from "./sign-out-test-kit";

// LOC-01.8, DEC-101: on a shared computer the next person doesn't start from the last one's area.
// What goes, and how, has its own tests (`location-store`, `search-arrival`, `results-history`).

const chooseArea = () => store({ version: 1, lastUsed: koramangala, savedPlaces: [home] });
const isAreaKept = () => (kept() as { lastUsed: unknown }).lastUsed !== null;
const signOutsOfTab = () => sessionStorage.getItem("itsnearby.signOuts");

beforeEach(() => sessionStorage.clear());

describe("the area last chosen", () => {
  it("goes as the person signs out, before the API answers; the saved places stay", async () => {
    chooseArea();
    await signIn();
    expect(isAreaKept()).toBe(true);
    api([LOGOUT, done()]);

    const signingOut = auth.signOut();

    expect(kept()).toEqual({ version: 1, lastUsed: null, savedPlaces: [home] });
    expect(signOutsOfTab()).toBe("1");
    await signingOut;
  });

  it("is gone by the time the pages hear that they have a guest", async () => {
    chooseArea();
    await signIn();
    const seen: unknown[] = [];
    const stop = auth.subscribe(() => seen.push([status(), isAreaKept(), signOutsOfTab()]));
    api([LOGOUT, done()]);

    await auth.signOut();

    expect(seen[0]).toEqual(["guest", false, "1"]);
    stop();
  });

  it("goes with a sign-out in another tab, for this tab's own history too", async () => {
    chooseArea();
    await signIn();

    hear({ type: "signed-out" });

    expect(status()).toBe("guest");
    expect(isAreaKept()).toBe(false);
    expect(signOutsOfTab()).toBe("1");
  });

  it("goes when the session was ended from elsewhere, found as the page loads", async () => {
    chooseArea();
    localStorage.setItem(HINT, "1");
    api([REFRESH, refused(401)]);

    await auth.restoreSession();

    expect(status()).toBe("guest");
    expect(isAreaKept()).toBe(false);
  });

  it("stays when the API only couldn't be asked", async () => {
    chooseArea();
    localStorage.setItem(HINT, "1");
    api([REFRESH, refused(503)]);

    await auth.restoreSession();

    expect(isAreaKept()).toBe(true);
    expect(signOutsOfTab()).toBeNull();
  });

  it("stays for a guest, whose loads end nobody's session", async () => {
    chooseArea();

    await auth.restoreSession();

    expect(status()).toBe("guest");
    expect(isAreaKept()).toBe(true);
  });

  it("stays when a guest chose it while a sign-out still waits for the API", async () => {
    await signIn();
    api([LOGOUT, refused(503)]);
    await auth.signOut();
    expect(noted()).toBe("this");
    chooseArea();

    await loadPage();
    api([REFRESH, refused(503)]);
    await auth.restoreSession();

    expect(status()).toBe("guest");
    expect(isAreaKept()).toBe(true);
  });
});
