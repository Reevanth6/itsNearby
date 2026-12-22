import { Fragment } from "react";
import type { PricePart } from "@/lib/offer-price";

// A price line as `offerPriceText` builds it (ST-053 slice e1; security S-76, S-84): the provider's
// own text, the unit, in its own <bdi>, so right-to-left letters in it can't reorder the amount.

export function PriceLine({ parts }: { parts: readonly PricePart[] }) {
  return (
    <>
      {parts.map((part, index) =>
        part.isProviderText ? (
          <bdi key={index}>{part.text}</bdi>
        ) : (
          <Fragment key={index}>{part.text}</Fragment>
        ),
      )}
    </>
  );
}

/** Provider texts side by side, each isolated, between separators that stay outside them (S-84). */
export function IsolatedList({
  texts,
  separator,
}: {
  texts: readonly string[];
  separator: string;
}) {
  return (
    <>
      {texts.map((text, index) => (
        <Fragment key={index}>
          {index > 0 && separator}
          <bdi>{text}</bdi>
        </Fragment>
      ))}
    </>
  );
}
