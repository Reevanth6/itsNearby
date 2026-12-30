// What perf/k6/lib/provider-owners.js says of perf/data/provider-owners.sql (ST-060 design §23.16 item 5), checked
// against that file and against the profiles that ask for the owners.
import assert from "node:assert/strict";
import { readFile } from "node:fs/promises";
import { describe, it } from "node:test";
import { maxVusOf } from "../k6/lib/profiles.js";
import {
  firstOwnerPhone,
  ownerCount,
  ownerOfferIdOf,
  ownersFor,
} from "../k6/lib/provider-owners.js";

const readRepoFile = (file) => readFile(new URL(`../${file}`, import.meta.url), "utf8");

describe("the shop owners", () => {
  it("are as many as the SQL writes, with its ids and phones", async () => {
    const statements = await readRepoFile("data/provider-owners.sql");
    const session = await readRepoFile("k6/lib/session.js");

    assert.match(statements, new RegExp(`generate_series\\(0, ${ownerCount - 1}\\)`));
    assert.equal(ownerOfferIdOf(0), "00000000-0000-7000-9002-000000000000");
    assert.equal(ownerOfferIdOf(99), "00000000-0000-7000-9002-000000000063");
    assert.match(
      statements,
      /'00000000-0000-7000-9002-' \|\| lpad\(to_hex\(owner_number\), 12, '0'\)/,
    );
    // The SQL's phones are the test range's from the first one on.
    const [, phonePrefix] = session.match(/TEST_PHONE_PREFIX = "([^"]+)"/);
    const [, ownerPhonePrefix] = statements.match(
      /'(\+\d+)' \|\| lpad\(owner_number::text, 2, '0'\)/,
    );
    assert.equal(
      `${phonePrefix}${String(firstOwnerPhone).padStart(5, "0")}`,
      `${ownerPhonePrefix}00`,
    );
  });

  it("are enough for every profile a run measures or warms up with", () => {
    // steady-40 stands for every steady rate: all of them have the same limit of virtual users.
    for (const profile of ["warmup", "plans", "smoke", "baseline", "steady-40"])
      assert.equal(ownersFor(maxVusOf(profile)), maxVusOf(profile), profile);
  });

  it("stop a profile that would need more, before anyone signs in", () =>
    assert.throws(() => ownersFor(101), /runs 101 virtual users and .* has 100 owners/));
});
