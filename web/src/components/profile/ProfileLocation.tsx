import { Icon } from "@/components/Icon";
import { format, t, type Locale } from "@/lib/i18n";
import type { PublicBranch } from "@/lib/profile-api";

type ProfileLocationProps = {
  locale: Locale;
  branch: Pick<
    PublicBranch,
    "locationType" | "publicLocation" | "serviceArea" | "isStay" | "hasPhone"
  >;
};

/**
 * Where the business is (SCR-MC-07; no map, ADR-13). A storefront shows its public address; a
 * service area only the localities it serves and an approximate radius, never a point or an address
 * (LOC-05, UX-WEB-04); a hybrid shows both, its area as "Also serves". A PG that shows only its
 * area says the locality it is in, if one is known, and to call for the address (ST-114, DEC-091
 * item 4), unless its owner left and there is no number to call (BUG-035).
 */
export function ProfileLocation({ locale, branch }: ProfileLocationProps) {
  const isAreaOnly = branch.locationType === "SERVICE_AREA_ONLY";
  const address = isAreaOnly ? null : branch.publicLocation?.addressText;
  const area = branch.serviceArea;
  const servesKey = branch.locationType === "HYBRID" ? "profile.alsoServes" : "profile.serves";
  if (branch.isStay === true && isAreaOnly) {
    const locality = area?.localityNames[0];
    if (branch.hasPhone === false) {
      if (locality === undefined) return null;
      return (
        <section className="profile-location">
          <p>{locality}</p>
        </section>
      );
    }
    return (
      <section className="profile-location">
        <p>
          {locality === undefined
            ? t(locale, "stay.callForAddress")
            : format(t(locale, "stay.area"), { locality })}
        </p>
      </section>
    );
  }
  if (!address && !area) return null;

  return (
    <section className="profile-location">
      {address && (
        <p className="address">
          <Icon name="place" />
          <span>{address}</span>
        </p>
      )}
      {area && area.localityNames.length > 0 && (
        <p>{format(t(locale, servesKey), { localities: area.localityNames.join(", ") })}</p>
      )}
      {area?.approxRadiusKm !== undefined && (
        <p className="muted">
          {format(t(locale, "profile.approxRadius"), { km: area.approxRadiusKm })}
        </p>
      )}
    </section>
  );
}
