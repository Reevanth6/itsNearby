import type { Metadata } from "next";
import Link from "next/link";
import { LegalDocument } from "@/components/legal/LegalDocument";
import { OfficerContact } from "@/components/legal/OfficerContact";
import { OperatorContact } from "@/components/legal/OperatorContact";
import { BRAND_NAME } from "@/lib/brand";
import { getLegalPolicies, policyOf } from "@/lib/legal";
import { requireEnglish } from "@/lib/legal-route";

type PageProps = { params: Promise<{ locale: string }> };

// Rendered per request through the shared 5-minute cache: a build without the API must not leave
// "unavailable" in place of the version (an unavailable answer is never cached).
export const dynamic = "force-dynamic";

export const metadata: Metadata = {
  title: `Privacy Notice · ${BRAND_NAME}`,
  alternates: { canonical: "/en/legal/privacy" },
};

/**
 * LEG-04 Privacy Notice under the DPDP Act: purposes, data, retention (05 §4, provisional per
 * LEG-05), rights, the grievance contact, and storage in India. A draft for the lawyer's review.
 */
export default async function PrivacyPage({ params }: PageProps) {
  const { locale } = await params;
  requireEnglish(locale, "/en/legal/privacy");
  const legal = await getLegalPolicies();
  const found = legal.status === "found" ? legal.value : undefined;

  return (
    <LegalDocument
      path="/legal/privacy"
      title="Privacy Notice"
      policy={found && policyOf(found, "PRIVACY")}
    >
      <h2>What we collect, and why</h2>
      <ul>
        <li>
          <strong>Your mobile number</strong>, to sign you in with a one-time code and to protect
          your account.
        </li>
        <li>
          <strong>Your consents</strong> (Terms, Privacy Notice, that you are 18 or older), with
          their versions and dates, to show what you agreed to.
        </li>
        <li>
          <strong>The area you search in</strong>, to show places near you. We use your location
          only while you search, only after you ask us to, and never track it in the background.
        </li>
        <li>
          <strong>Your taps on Call, Directions and WhatsApp</strong>: the time, the button, the
          business and, from a list of results, its place there. We use them to count the contacts a
          business gets and to find false taps. We keep them with a random number that changes, not
          with your account or mobile number, and the business never learns who tapped.
        </li>
        <li>
          <strong>A business&apos;s details, and a claim&apos;s evidence and messages</strong>, from
          people who list or claim a business, to check who owns it.
        </li>
        <li>
          <strong>A complaint and its contact details</strong>, to answer it.
        </li>
        <li>
          <strong>What you report as wrong about a shop</strong>, to have it put right. We
          don&apos;t keep who you are with it, and the shop never sees your words.
        </li>
        <li>
          <strong>Technical data</strong> (a random device id, the IP address in protected form), to
          stop abuse such as fake sign-ins.
        </li>
      </ul>
      <h2>How long we keep it</h2>
      <ul>
        <li>Your account: until you close it; we finish deleting it within 30 days.</li>
        <li>
          A claim&apos;s evidence and messages, and our notes on it: 1 year after the claim is
          rejected, withdrawn or closed without a reply, 3 years after it is approved or the
          verification is withdrawn, also when you close your account. If you withdraw a claim
          before you submit it, or don&apos;t submit it within 90 days, both are deleted. That a
          claim was made, its dates and its result stay.
        </li>
        <li>
          A shop&apos;s earlier phone numbers, after it changes them: 90 days, to undo a change that
          the owner didn&apos;t make. Longer only while our staff check it.
        </li>
        <li>
          A complaint&apos;s text and contact details: 1 year after the decision. The ticket number,
          dates and outcome stay.
        </li>
        <li>
          What you report about a shop: your words 90 days after it is settled, and 180 days at the
          most; your device&apos;s id and IP address, in protected form, 90 days.
        </li>
        <li>Records of what staff did (audit): 3 years.</li>
        <li>Your taps on Call, Directions and WhatsApp: about 4 months at the most.</li>
        <li>Samples of searches, to improve results: 30 days, with no link to you.</li>
      </ul>
      <p>These periods are provisional and may change after the legal review.</p>
      <h2>Who sees it</h2>
      <p>
        Your number is never shown to other users. Our staff see personal data only when their task
        needs it, and every such view is recorded. Our hosting provider processes data only on our
        instructions. We do not sell your data.
      </p>
      <h2>Where it is stored</h2>
      <p>
        We keep your account and our records in India. To send you a sign-in code, we give your
        mobile number and the code to our messaging provider and to WhatsApp (Meta), which may
        process them outside India.
      </p>
      <h2>Your rights</h2>
      <ul>
        <li>see the data we hold about you, and correct it;</li>
        <li>
          withdraw your consent: close your account under <Link href="/en/account">Your data</Link>.
          That page says first what is deleted and what stays;
        </li>
        <li>name someone to act for you if you cannot;</li>
        <li>complain to our Grievance Officer, and then to the Data Protection Board of India.</li>
      </ul>
      <h2>Contact</h2>
      <OperatorContact operator={found?.operator} />
      <OfficerContact officer={found?.grievanceOfficer} />
    </LegalDocument>
  );
}
