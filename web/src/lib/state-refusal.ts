const listeners = new Set<(path: string) => void>();

/**
 * Told, with its path, when a signed-in change is refused for the state of what it is about, which
 * someone changed since the page was read: staff suspended a business (ST-081 security review).
 */
export function onStateRefusal(listener: (path: string) => void): () => void {
  listeners.add(listener);
  return () => listeners.delete(listener);
}

export function tellStateRefusal(path: string): void {
  for (const listener of listeners) listener(path);
}
