import Link from "next/link";
import { t, type Locale } from "@/lib/i18n";
import { categoryName, isBusinessClosed, namesOf, type PublicBranch } from "@/lib/profile-api";
import { OpenNowLine } from "./OpenNowLine";
import { ProfileHours } from "./ProfileHours";
import { ProfileLocation } from "./ProfileLocation";
import "./profile.css";

type ProfileViewProps = {
  locale: Locale;
  branch: PublicBranch;
  actions?: React.ReactNode;
  /** What the business sells (ST-066), under the hours. */
  offers?: React.ReactNode;
};

/**
 * SCR-MC-07 on the web (ST-042 design §3): the header, banners, actions, open now, hours and
 * location. Rendered on the server from the guest answer; the client components get only the fields
 * they show (UX-WEB-04).
 */
export function ProfileView({ locale, branch, actions, offers }: ProfileViewProps) {
  const { name, businessName } = namesOf(branch, locale);
  const isUnmanaged = branch.managementStatus === "UNMANAGED";

  return (
    <article className="profile">
      <header>
        <h1>{name}</h1>
        {businessName !== name && <p>{businessName}</p>}
        <p className="muted">
          {branch.categories.map((category) => categoryName(category, locale)).join(" · ")}
        </p>
        {branch.isVerifiedProvider && (
          <p className="badge">{t(locale, "trust.verifiedProvider")}</p>
        )}
      </header>

      <StatusBanner locale={locale} status={branch.operationalStatus} />
      {isUnmanaged && <p className="notice">{t(locale, "profile.unmanagedNotice")}</p>}

      {actions}

      <OpenNowLine
        locale={locale}
        // Unmanaged listings show no live status (V2-LIF-03.1); the API already leaves it out for
        // them.
        branch={{ hours: branch.hours, liveStatus: isUnmanaged ? undefined : branch.liveStatus }}
        isBusinessClosed={isBusinessClosed(branch)}
      />
      {branch.description && <p>{branch.description}</p>}
      <ProfileLocation locale={locale} branch={branch} />
      <ProfileHours locale={locale} hours={branch.hours} />
      {offers}

      {isUnmanaged && (
        <p>
          {/* PROV-01: the claim starts in the provider area. */}
          <Link href="/provider">{t(locale, "profile.claim")}</Link>
        </p>
      )}
    </article>
  );
}

/** What a closed business says first; nothing while it is open. */
export function StatusBanner({
  locale,
  status,
}: {
  locale: Locale;
  status: PublicBranch["operationalStatus"];
}) {
  if (status === "PERMANENTLY_CLOSED") {
    return (
      <div className="banner" role="status">
        <p>
          <strong>{t(locale, "profile.permanentlyClosed")}</strong>
        </p>
        <p>{t(locale, "profile.permanentlyClosedBody")}</p>
      </div>
    );
  }
  if (status === "TEMPORARILY_CLOSED") {
    return (
      <div className="banner" role="status">
        <p>
          <strong>{t(locale, "profile.temporarilyClosed")}</strong>
        </p>
      </div>
    );
  }
  return null;
}
