// Provider dashboard (SCR-WP-*, ARC-07.3). Client-rendered and authenticated once OTP login (API-10.x) lands.
export default function ProviderHome() {
  return (
    <main>
      <h1>Provider dashboard</h1>
      <p className="muted">Sign in with OTP to create or claim your business (R0: PROV-01..07).</p>
      <ul>
        <li>Businesses and branches</li>
        <li>Hours, holidays and live status</li>
        <li>Catalog and freshness confirmations</li>
        <li>Reviews</li>
      </ul>
    </main>
  );
}
