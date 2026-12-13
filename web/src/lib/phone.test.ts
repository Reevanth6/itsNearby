import { describe, expect, it } from "vitest";
import { displayPhone, isE164, spokenPhone, telHref, whatsAppHref } from "./phone";

// ST-042: phone numbers on the profile (UX review §13, ADR-12; security review S-3).
describe("phone numbers", () => {
  it("groups an Indian mobile number as people write it", () => {
    expect(displayPhone("+919876543210")).toBe("+91 98765 43210");
  });

  it("shows any other number as the API sent it", () => {
    expect(displayPhone("+14155550123")).toBe("+14155550123");
  });

  it("reads the digits one by one in their groups, without +91", () => {
    expect(spokenPhone("+919876543210")).toBe("9 8 7 6 5, 4 3 2 1 0");
    expect(spokenPhone("+14155550123")).toBe("1 4 1 5 5 5 5 0 1 2 3");
  });

  it("builds the dialer and WhatsApp links from an E.164 number", () => {
    expect(telHref("+919876543210")).toBe("tel:+919876543210");
    expect(whatsAppHref("+919876543210")).toBe("https://wa.me/919876543210");
  });

  it.each([
    "919876543210",
    "+91 98765 43210",
    "+0123456789",
    "+9198765432101234",
    "+91987654321x",
    "javascript:x",
  ])("builds no link from %j (S-3)", (value) => {
    expect(isE164(value)).toBe(false);
    expect(telHref(value)).toBeNull();
    expect(whatsAppHref(value)).toBeNull();
  });
});
