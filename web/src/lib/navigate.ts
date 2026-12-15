// Leaves the page for another app's link (the dialer, maps): one place, so tests can watch it
// (jsdom can't).
export function openExternal(href: string): void {
  window.location.assign(href);
}
