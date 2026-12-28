import { readdirSync, readFileSync } from "node:fs";
import { join } from "node:path";
import { render, screen } from "@testing-library/react";
import Link from "next/link";
import { describe, expect, it } from "vitest";
import { AUTHENTICATOR_ENTRY, BRAND_NAME } from "@/lib/brand";
import { BrandLogo } from "./BrandLogo";

const SOURCE = join(import.meta.dirname, "..");

describe("the brand (DEC-081)", () => {
  it("names a link that holds only the logo", () => {
    render(
      <Link href="/en">
        <BrandLogo />
      </Link>,
    );

    expect(screen.getByRole("link", { name: BRAND_NAME })).toBeInTheDocument();
  });

  it("calls the authenticator's entry what the API calls it", () => {
    const identity = "backend/src/Modules/Identity/ItsNearby.Modules.Identity/Totp.cs";
    const totp = readFileSync(join(SOURCE, "../..", identity), "utf8");

    expect(totp).toContain(`Issuer = "${AUTHENTICATOR_ENTRY}"`);
  });

  it("is typed in one file, so a new name is one edit", () => {
    // Names of ours that nobody sees keep the old word (`globalThis.itsNearbyFaults`).
    const typed = /itsNearby(?!Faults)|StepNear|PeekNear/;
    const files = readdirSync(SOURCE, { recursive: true, encoding: "utf8" })
      .filter((file) => /\.tsx?$/.test(file))
      .filter((file) => typed.test(readFileSync(join(SOURCE, file), "utf8")))
      .map((file) => file.replaceAll("\\", "/"));

    expect(files.filter((file) => !file.endsWith("BrandLogo.test.tsx"))).toEqual(["lib/brand.ts"]);
  });
});
