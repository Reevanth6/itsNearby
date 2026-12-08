// A signed-in caller for the signed-in scenarios (ST-033), made once in setup(): an OTP sign-in read from the
// Development inbox (the perf stack runs the API in Development with the fake OTP sender), then the three consents
// the gate needs (DEC-006) at the versions the API asks for. A new phone each time keeps the per-phone OTP limits out
// of the way (perf/compose.perf.yml raises the per-IP one). These few requests count in the run's metrics: next to
// the thousands a profile sends, they don't move p95. The access token lasts 15 minutes, longer than the smoke
// (1 min) and baseline (12 min) profiles.
import http from "k6/http";

const json = { headers: { "Content-Type": "application/json" } };

function expectStatus(response, status, step) {
  if (response.status !== status) throw new Error(`${step} answered ${response.status}: ${response.body}`);
  return response;
}

/** Authorization header for a signed-in request. */
export function bearer(token) {
  return { Authorization: `Bearer ${token}` };
}

/** Signs a new user in with the required consents; returns the access token. */
export function signIn(baseUrl) {
  const phone = `+919${String(Math.floor(Math.random() * 1e8)).padStart(8, "0")}`;
  const challengeBody = JSON.stringify({ phone, purpose: "LOGIN", locale: "en" });
  const challenge = expectStatus(
    http.post(`${baseUrl}/v1/auth/otp/challenges`, challengeBody, json),
    202,
    "OTP challenge",
  ).json();
  const code = expectStatus(http.get(`${baseUrl}/dev/otp-inbox`), 200, "OTP inbox").json()[phone];
  const verifyBody = JSON.stringify({
    challengeId: challenge.challengeId,
    code,
    deviceId: "perf-k6",
    clientType: "ANDROID",
  });
  const token = expectStatus(http.post(`${baseUrl}/v1/auth/otp/verify`, verifyBody, json), 200, "OTP verify")
    .json().accessToken;
  const signedIn = { headers: { ...json.headers, ...bearer(token) } };
  const versions = expectStatus(http.get(`${baseUrl}/v1/me/consents`, signedIn), 200, "Consents").json()
    .currentVersions;
  const consents = ["TERMS", "PRIVACY", "AGE_18_PLUS"].map((type) => ({
    type,
    granted: true,
    policyVersion: versions[type],
  }));
  expectStatus(http.put(`${baseUrl}/v1/me/consents`, JSON.stringify({ consents }), signedIn), 200, "Consent");
  return token;
}
