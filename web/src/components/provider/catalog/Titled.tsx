import { tpAs, type BusinessKind } from "@/lib/business-kind";
import type { ProviderCopyKey } from "@/lib/copy-provider";
import type { Locale } from "@/lib/i18n";

// Copy that names an offer (ST-053 slice e1; security S-76, S-87; UX review 4): the title in its
// own <bdi>, never joined into the sentence, so its letters can't reorder the words around it.

const TITLE_PLACE = "{title}";

/** An offer's title as a sentence takes it, and its language when it isn't the page's. */
export type OfferName = { text: string; lang: "kn" | "en" | undefined };

/** What the status region says: a key, its numbers, and the offer it names and its kind, if any. */
export type Said = {
  key: ProviderCopyKey;
  values?: Record<string, number>;
  name?: OfferName;
  kind?: BusinessKind;
};

/** One <span>: in a flex button, loose words and a name are two boxes with no space (BUG-056). */
export function Titled({ text, name }: { text: string; name: OfferName }) {
  const at = text.indexOf(TITLE_PLACE);
  return (
    <span>
      {text.slice(0, at)}
      <bdi lang={name.lang}>{name.text}</bdi>
      {text.slice(at + TITLE_PLACE.length)}
    </span>
  );
}

export function SaidWords({ said, locale }: { said: Said; locale: Locale }) {
  const text = tpAs(locale, said.kind ?? "general", said.key, said.values);
  return said.name === undefined ? <>{text}</> : <Titled text={text} name={said.name} />;
}
