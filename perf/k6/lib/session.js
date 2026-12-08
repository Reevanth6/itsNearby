// Signed-in callers for the signed-in scenarios (ST-033), made in setup(): one per virtual user, each an OTP sign-in
// read from the Development inbox (the perf stack runs the API in Development with the fake OTP sender), then the
// three consents the gate needs (DEC-006) at the versions the API asks for. Phones are in the test range
// +9199999xxxxx (as AuthTestHost.NewPhone), so a stack with a real SMS sender never texts a real number, and each
// user gets their own. Later runs reuse phones from earlier ones (the perf database is kept), so
// perf/compose.perf.yml raises the per-phone OTP limits as well as the per-IP one. These requests count in the run's
// metrics: next to the thousands a profile sends, they don't move p95. Tokens are not refreshed: perf/compose.perf.yml
// makes an access token last 30 minutes, which covers setup (at most signInSetupTimeout, 5 min) and the longest
// profile (baseline, 12 min). A token that expired mid-run would not fail anything: search and suggestions answer it
// as a guest, so the run would quietly measure cheaper guest requests. signIn therefore refuses a token with less than
// MIN_TOKEN_MINUTES_LEFT to go, which also catches an override that doesn't bind.
import http from "k6/http";

const json = { headers: { "Content-Type": "application/json" } };

function expectStatus(response, status, step) {
  if (response.status !== status)
    throw new Error(`${step} answered ${response.status}: ${response.body}`);
  return response;
}

/**
 * setup()'s time limit for the signed-in scenarios. Users are prepared one at a time: a sign-in and the consents are
 * 5 requests, and suggestions-signed-in adds a history clear, five searches and a history read per user, so the
 * baseline's 100 users send about 1,200 requests in a row, past k6's default 60 s. The tokens outlast setup and the
 * run (above).
 */
export const signInSetupTimeout = "5m";

/** Authorization header for a signed-in request. */
export function bearer(token) {
  return { Authorization: `Bearer ${token}` };
}

/** Setup (at most 5 minutes) plus the longest profile (baseline, 12 minutes), with room to spare. */
const MIN_TOKEN_MINUTES_LEFT = 25;
const MILLISECONDS_PER_MINUTE = 60_000;

const TEST_PHONE_PREFIX = "+9199999";
const TEST_PHONE_COUNT = 100000; // the 5 digits after the prefix

/** Signs in `count` users with the required consents, each with their own test phone; returns their tokens. */
export function signInUsers(baseUrl, count) {
  const first = Math.floor(Math.random() * TEST_PHONE_COUNT);
  return Array.from({ length: count }, (_, index) => {
    const number = String((first + index) % TEST_PHONE_COUNT).padStart(5, "0");
    return signIn(baseUrl, `${TEST_PHONE_PREFIX}${number}`);
  });
}

/** The token of this virtual user's own signed-in user. */
export function tokenOfThisUser(tokens) {
  return tokens[(__VU - 1) % tokens.length];
}

function signIn(baseUrl, phone) {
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
  const verifyAnswer = expectStatus(
    http.post(`${baseUrl}/v1/auth/otp/verify`, verifyBody, json),
    200,
    "OTP verify",
  ).json();
  expectToOutlastTheRun(verifyAnswer.accessExpiresAt);
  const token = verifyAnswer.accessToken;
  const signedIn = { headers: { ...json.headers, ...bearer(token) } };
  const versions = expectStatus(
    http.get(`${baseUrl}/v1/me/consents`, signedIn),
    200,
    "Consents",
  ).json().currentVersions;
  const consents = ["TERMS", "PRIVACY", "AGE_18_PLUS"].map((type) => ({
    type,
    granted: true,
    policyVersion: versions[type],
  }));
  expectStatus(
    http.put(`${baseUrl}/v1/me/consents`, JSON.stringify({ consents }), signedIn),
    200,
    "Consent",
  );
  return token;
}

function expectToOutlastTheRun(accessExpiresAt) {
  // The API writes 0 to 7 decimal places of a second (trailing zeros dropped); Date.parse is only sure to read
  // exactly 3.
  const expiresAt = Date.parse(
    String(accessExpiresAt).replace(
      /\.(\d+)/,
      (_, digits) => `.${digits.slice(0, 3).padEnd(3, "0")}`,
    ),
  );
  if (Number.isNaN(expiresAt))
    throw new Error(`OTP verify answered an unreadable accessExpiresAt: ${accessExpiresAt}`);
  const minutesLeft = (expiresAt - Date.now()) / MILLISECONDS_PER_MINUTE;
  if (minutesLeft < MIN_TOKEN_MINUTES_LEFT)
    throw new Error(
      `An access token lasts ${Math.round(minutesLeft)} minutes; the run needs ${MIN_TOKEN_MINUTES_LEFT}. ` +
        "Is Identity__Sessions__AccessTokenMinutes set in perf/compose.perf.yml?",
    );
}
