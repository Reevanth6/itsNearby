// Where the browser tests find the site and the stub API. A run takes a server that already answers
// on its port, so two sessions on one computer would test each other's build: give a run ports of
// its own with E2E_PORT and E2E_STUB_API_PORT, and it starts its own servers or fails.
export const SITE_PORT = Number(process.env.E2E_PORT ?? 3100);
export const STUB_API_PORT = Number(process.env.E2E_STUB_API_PORT ?? 5999);
export const HAS_OWN_PORTS =
  process.env.E2E_PORT !== undefined || process.env.E2E_STUB_API_PORT !== undefined;

export const SITE = `http://localhost:${SITE_PORT}`;
export const STUB_API = `http://127.0.0.1:${STUB_API_PORT}`;
