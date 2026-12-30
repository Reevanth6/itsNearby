import type { ReactNode } from "react";
import { tp, type ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";

// A name someone typed, inside a line of ours (ST-053 slice f, UX review U57): it sits in its own
// <bdi>, so its script's direction doesn't spill into ours, and is marked Kannada when it is.

const KANNADA_SCRIPT = /[\u0C80-\u0CFF]/u;
const NAME_SLOT = "\u0000";

/**
 * The line `key` (one with a `{business}` slot) with `name` in the slot, isolated. One <span>: in a
 * flex link, loose words and a name are two columns (BUG-061).
 */
export function namedLine(
  locale: Locale,
  key: ProviderCopyKey,
  name: string,
  rest: Record<string, string | number> = {},
): ReactNode {
  const line = tp(locale, key, { ...rest, business: NAME_SLOT });
  const slot = line.indexOf(NAME_SLOT);
  return (
    <span>
      {line.slice(0, slot)}
      <bdi lang={KANNADA_SCRIPT.test(name) ? "kn" : undefined}>{name}</bdi>
      {line.slice(slot + NAME_SLOT.length)}
    </span>
  );
}
