import { Fragment } from "react";
import type { PlaceText } from "@/lib/result-text";

type ShopLineProps = {
  name: string | null;
  localityName: string | null;
  place: PlaceText | null;
};

/**
 * "Sharma Electricals · Indiranagar · 600 m". "~2.4 km" is hidden from screen readers, which hear
 * its spoken twin instead (ST-051 UX §19), as ContactActions does with its hidden names.
 */
export function ShopLine({ name, localityName, place }: ShopLineProps) {
  const parts = [
    name !== null && (
      <strong key="name">
        <bdi>{name}</bdi>
      </strong>
    ),
    localityName !== null && <bdi key="locality">{localityName}</bdi>,
    place !== null && <Place key="place" place={place} />,
  ].filter((part) => part !== false);
  if (parts.length === 0) return null;
  return (
    <p className="result-shop">
      {parts.map((part, index) => (
        <Fragment key={part.key}>
          {index > 0 && " · "}
          {part}
        </Fragment>
      ))}
    </p>
  );
}

function Place({ place }: { place: PlaceText }) {
  if (place.spoken === place.shown) return <span>{place.shown}</span>;
  return (
    <span>
      <span aria-hidden="true">{place.shown}</span>
      <span className="visually-hidden">{place.spoken}</span>
    </span>
  );
}
