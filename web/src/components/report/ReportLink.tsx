import Link from "next/link";
import { Icon } from "@/components/Icon";
import { t, type Locale } from "@/lib/i18n";
import "./report.css";

/**
 * "Report wrong info", at the end of a shop's or an item's page (ST-071, DEC-093). A page of its
 * own and not a sheet, so it works before any script has loaded; no crawler follows it.
 */
export function ReportLink({ locale, pagePath }: { locale: Locale; pagePath: string }) {
  return (
    <p>
      <Link
        className="report-link"
        href={`/${locale}${pagePath}/report`}
        rel="nofollow"
        prefetch={false}
      >
        <Icon name="flag" />
        {t(locale, "report.link")}
      </Link>
    </p>
  );
}
