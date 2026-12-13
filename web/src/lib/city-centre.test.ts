import { afterEach, describe, expect, it, vi } from "vitest";
import { cityCentre, DEFAULT_CITY_CENTRE } from "./city-centre";

// ST-042 (design §5, LOC-01.3 provisional): the point a city-wide category page searches from.
afterEach(() => {
  vi.unstubAllEnvs();
});

describe("the city centre", () => {
  it("is LOC-01.3's point unless WEB_CITY_CENTRE sets another", () => {
    expect(cityCentre()).toEqual({ lat: 12.9716, lon: 77.5946 });

    vi.stubEnv("WEB_CITY_CENTRE", "12.98,77.6");
    expect(cityCentre()).toEqual({ lat: 12.98, lon: 77.6 });
  });

  it.each(["77.6,12.98", "12.98", "x,y", "0,0", "13.5,79"])(
    "falls back on %j, which isn't a point near Bengaluru",
    (value) => {
      vi.stubEnv("WEB_CITY_CENTRE", value);
      expect(cityCentre()).toEqual(DEFAULT_CITY_CENTRE);
    },
  );
});
