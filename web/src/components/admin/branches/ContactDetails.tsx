import type { ContactItem } from "@/lib/branch-review-api";
import { when } from "./format";
import { ACTOR_ROLE_LABELS, NONE, labelOf } from "./labels";

// A flagged phone change: the phones customers see now and the last changes, with the phones each
// one replaced (ST-051 slice 5, §29). The previous phones are shown for the hijack check only
// (S-19).

export function PhonesTable({ item }: { item: ContactItem }) {
  return (
    <section aria-labelledby="phones-heading">
      <h2 id="phones-heading">Phones</h2>
      <table>
        <caption>The phones customers see now</caption>
        <thead>
          <tr>
            <th scope="col">Phone</th>
          </tr>
        </thead>
        <tbody>
          {item.phones.length === 0 ? (
            <tr>
              <td>{NONE}</td>
            </tr>
          ) : (
            item.phones.map((phone) => (
              <tr key={phone}>
                <td>{phone}</td>
              </tr>
            ))
          )}
        </tbody>
      </table>
    </section>
  );
}

export function PhoneChanges({ item }: { item: ContactItem }) {
  return (
    <section aria-labelledby="phone-changes-heading">
      <h2 id="phone-changes-heading">Recent phone changes</h2>
      {item.recentChanges.length === 0 ? (
        <p>{NONE}</p>
      ) : (
        <table>
          <caption>The last 5 phone changes</caption>
          <thead>
            <tr>
              <th scope="col">When</th>
              <th scope="col">Phones before the change</th>
              <th scope="col">Made by</th>
            </tr>
          </thead>
          <tbody>
            {item.recentChanges.map((change, index) => (
              <tr key={index}>
                <th scope="row">{when(change.occurredAt)}</th>
                <td>
                  {/* A change is recorded only when there was a number: none means blanked. */}
                  {change.previousPhones.length === 0
                    ? "No longer kept"
                    : change.previousPhones.join(", ")}
                </td>
                <td>{labelOf(ACTOR_ROLE_LABELS, change.actorRole)}</td>
              </tr>
            ))}
          </tbody>
        </table>
      )}
    </section>
  );
}
