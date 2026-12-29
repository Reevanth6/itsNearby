/**
 * A business's website as an address to open (ST-121 design §8), or null for anything that isn't an
 * https page: whatever an answer holds, a press never runs a script or opens another app.
 */
export function websiteHrefOf(website: string | null | undefined): string | null {
  if (!website) return null;
  try {
    const url = new URL(website);
    return url.protocol === "https:" ? url.href : null;
  } catch {
    return null;
  }
}
