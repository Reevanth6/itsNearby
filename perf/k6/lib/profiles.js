// Load profiles (developer performance-testing reference). Pick one with PERF_PROFILE.
// peak and soak are added with the search scenarios (ST-034), once NFR-13 peak RPS is fixed.
import { p95TargetFor } from "../../lib/gate.mjs";

/** 07 SR-3: the profile of run.sh's plan pass, and how many requests it sends. */
export const planPassProfileName = "plans";
export const planPassIterations = 24;

const profiles = {
  // Every PR touching search or hot paths: 5 VUs for 1 minute.
  smoke: { vus: 5, duration: "1m" },
  // run.sh runs this before each measured run and records nothing from it: after an image rebuild the first
  // requests pay for JIT, the connection pool and caches, which made the first scenario of a run slower.
  warmup: { vus: 2, duration: "15s" },
  // 07 SR-3: run.sh's plan pass after a phase's measured runs, with auto_explain on: one
  // virtual user goes through the scenario's requests (search's mix in order; search-mix.js
  // refuses a mix longer than the pass), recording nothing.
  [planPassProfileName]: { vus: 1, iterations: planPassIterations },
  // Nightly: ramp to 50 requests/s and hold for 10 minutes.
  baseline: {
    scenarios: {
      baseline: {
        executor: "ramping-arrival-rate",
        startRate: 5,
        timeUnit: "1s",
        preAllocatedVUs: 20,
        maxVUs: 100,
        stages: [
          { target: 50, duration: "2m" },
          { target: 50, duration: "10m" },
        ],
      },
    },
  },
};

/**
 * The most virtual users the profile runs at once, so a signed-in scenario can sign in one user per virtual user
 * in setup() (ST-033): users who share one account would queue on its history lock, a load production never sees.
 */
export function maxVusOf(profileName) {
  const profile = profiles[profileName];
  if (!profile) throw new Error(`Unknown PERF_PROFILE "${profileName}"`);
  if (profile.vus !== undefined) return profile.vus;
  return Math.max(...Object.values(profile.scenarios).map((scenario) => scenario.maxVUs));
}

/**
 * k6 options for the profile: p50/p95/p99 in the summary, and thresholds from perf/gate.json
 * (the same file the gate uses, so the provisional values live in one place).
 * `gate` is read by the scenario script with open(), which k6 allows only in the init context.
 */
export function optionsFor(profileName, gate, scenario, queryKinds) {
  const profile = profiles[profileName];
  if (!profile)
    throw new Error(`Unknown PERF_PROFILE "${profileName}"; use one of: ${Object.keys(profiles)}`);
  const p95TargetMs = p95TargetFor(scenario, gate);
  const thresholds = {
    http_req_duration: [`p(95)<${p95TargetMs}`],
    http_req_failed: [`rate<${gate.errorRateFail}`],
  };
  for (const kind of queryKinds)
    thresholds[`http_req_duration{kind:${kind}}`] = [`p(95)<${p95TargetMs}`];
  return {
    ...profile,
    thresholds,
    summaryTrendStats: ["avg", "min", "p(50)", "p(95)", "p(99)", "max"],
  };
}
