import { notFound } from "next/navigation";

/**
 * Any address that no page has (ST-092 design §4.5), a mistyped one under /admin or /provider too:
 * rendered here, so that `not-found.tsx` is drawn with this response's nonce. Next.js's own page is
 * stored without one, and its scripts would be refused.
 */
export default function UnknownAddress(): never {
  notFound();
}
