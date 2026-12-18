import type { BranchPoint, LocationItem, ProposedPoint } from "@/lib/branch-review-api";
import { coordinatesOf, distanceOf, osmHrefOf, sourceOf, when } from "./format";
import {
  ACTOR_ROLE_LABELS,
  NONE,
  NOT_MEASURED,
  REASON_LABELS,
  SOURCE_LABELS,
  labelOf,
} from "./labels";

// A flagged location's two points side by side, and its recent changes (ST-051 slice 5, §29). No
// map (ADR-13): the points are text, with a link to OpenStreetMap's own site (S-20).

type Row = { label: string; valueOf: (point: BranchPoint) => string };

const ROWS: readonly Row[] = [
  { label: "Address", valueOf: (point) => point.addressText ?? NONE },
  { label: "Locality", valueOf: (point) => point.localityName ?? NONE },
  { label: "Pincode", valueOf: (point) => point.pincode ?? NONE },
  { label: "Coordinates", valueOf: coordinatesOf },
  { label: "Source", valueOf: sourceOf },
];

export function LocationTable({ item }: { item: LocationItem }) {
  return (
    <section aria-labelledby="locations-heading">
      <h2 id="locations-heading">Locations</h2>
      <table>
        <caption>The current and the proposed location</caption>
        <thead>
          <tr>
            <td />
            <th scope="col">Current location</th>
            <th scope="col">Proposed location</th>
          </tr>
        </thead>
        <tbody>
          {ROWS.map((row) => (
            <tr key={row.label}>
              <th scope="row">{row.label}</th>
              <td>{item.current === null ? NONE : row.valueOf(item.current)}</td>
              <td>{item.proposed === null ? NONE : row.valueOf(item.proposed)}</td>
            </tr>
          ))}
          <tr>
            <th scope="row">Map</th>
            <td>
              <OsmLink point={item.current} name="current" />
            </td>
            <td>
              <OsmLink point={item.proposed} name="proposed" />
            </td>
          </tr>
        </tbody>
      </table>
      {item.distanceMetres !== null && (
        <p>The proposed location is {distanceOf(item.distanceMetres)} from the current one.</p>
      )}
    </section>
  );
}

type OsmLinkProps = { point: BranchPoint | ProposedPoint | null; name: "current" | "proposed" };

/**
 * S-20: numbers only, a new tab with `noopener noreferrer`, nothing embedded. The visible text
 * names the point and the new tab, and is the link's whole name (WCAG 2.5.3).
 */
function OsmLink({ point, name }: OsmLinkProps) {
  if (point === null) return <>{NONE}</>;
  return (
    <a href={osmHrefOf(point)} target="_blank" rel="noopener noreferrer">
      Open the {name} location in OpenStreetMap (opens in a new tab)
    </a>
  );
}

export function LocationChanges({ item }: { item: LocationItem }) {
  return (
    <section aria-labelledby="location-changes-heading">
      <h2 id="location-changes-heading">Recent location changes</h2>
      {item.recentChanges.length === 0 ? (
        <p>{NONE}</p>
      ) : (
        <table>
          <caption>The last 5 location changes</caption>
          <thead>
            <tr>
              <th scope="col">When</th>
              <th scope="col">Source</th>
              <th scope="col">Moved</th>
              <th scope="col">Reason</th>
              <th scope="col">Made by</th>
            </tr>
          </thead>
          <tbody>
            {item.recentChanges.map((change, index) => (
              <tr key={index}>
                <th scope="row">{when(change.occurredAt)}</th>
                <td>{labelOf(SOURCE_LABELS, change.source)}</td>
                <td>
                  {change.movedMetres === null ? NOT_MEASURED : distanceOf(change.movedMetres)}
                </td>
                <td>{change.reason === null ? NONE : labelOf(REASON_LABELS, change.reason)}</td>
                <td>{labelOf(ACTOR_ROLE_LABELS, change.actorRole)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
