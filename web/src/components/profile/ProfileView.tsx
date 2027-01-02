import { ForBusinessesLink } from "@/components/business/BusinessLinks";
import { Icon } from "@/components/Icon";
import { VerifiedNote } from "@/components/VerifiedMark";
import { t, type Locale } from "@/lib/i18n";
import { categoryName, isBusinessClosed, shopTitleOf, type PublicBranch } from "@/lib/profile-api";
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
 * SCR-MC-07 on the web (ST-042 design §3, ST-097c): the header, banners, open now, actions,
 * location, what it sells and hours. Rendered on the server from the guest answer; the client
 * components get only the fields they show (UX-WEB-04).
 */
export function ProfileView({ locale, branch, actions, offers }: ProfileViewProps) {
  const { title, branchLine } = shopTitleOf(branch, locale);
  const isUnmanaged = branch.managementStatus === "UNMANAGED";

  return (
    <article className="profile">
      <header>
        <h1>{title}</h1>
        {branchLine !== null && <p>{branchLine}</p>}
        <p className="muted">
          {branch.categories.map((category) => categoryName(category, locale)).join(" · ")}
        </p>
        {branch.isVerifiedProvider && (
          <>
            <p className="badge">
              <Icon name="check" />
              {t(locale, "trust.verifiedProvider")}
            </p>
            <VerifiedNote locale={locale} />
          </>
        )}
      </header>

      <StatusBanner locale={locale} status={branch.operationalStatus} />
      {isUnmanaged && <p className="notice">{t(locale, "profile.unmanagedNotice")}</p>}

      {/* On a phone, one after the other; on a wide window the shop's facts stand at the side. */}
      <div className="profile-layout">
        <div className="profile-card profile-contact">
          <OpenNowLine
            locale={locale}
            // Unmanaged listings show no live status (V2-LIF-03.1); the API already leaves it out
            // for them.
            branch={{
              hours: branch.hours,
              liveStatus: isUnmanaged ? undefined : branch.liveStatus,
            }}
            isBusinessClosed={isBusinessClosed(branch)}
          />
          {actions}
          <ProfileLocation locale={locale} branch={branch} />
        </div>
        <div className="profile-main">
          {branch.description && <p>{branch.description}</p>}
          {offers}
          {isUnmanaged && (
            <p>
              {/* PROV-01: how a claim goes, and where it starts. */}
              <ForBusinessesLink locale={locale}>{t(locale, "profile.claim")}</ForBusinessesLink>
            </p>
          )}
        </div>
        <div className="profile-card profile-hours">
          <ProfileHours locale={locale} hours={branch.hours} />
        </div>
      </div>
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
