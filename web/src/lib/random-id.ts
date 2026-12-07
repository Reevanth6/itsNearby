// crypto.randomUUID needs Safari 15.4 and a secure context (not plain http); Next.js supports older
// browsers, so this falls back to 32 random hex digits.
export function randomId(): string {
  if (typeof crypto.randomUUID === "function") return crypto.randomUUID();
  const bytes = crypto.getRandomValues(new Uint8Array(16));
  return Array.from(bytes, (byte) => byte.toString(16).padStart(2, "0")).join("");
}
