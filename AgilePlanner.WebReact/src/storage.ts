/**
 * Guarded access to `localStorage`, and the only place in the app that touches it.
 *
 * `localStorage` is not always there and not always willing. It is absent outside a browser (a
 * test running in node, or anything server-rendered); the property getter itself throws when a
 * browser is configured to block site data; `setItem` throws when the origin is over quota; and
 * Safari's private mode has historically done both. Every one of those is a normal thing for a
 * user's browser to do, and none of them is a reason for the app to stop working.
 *
 * Every access goes through here (Specs/CodeQualityReview.md D1), because one unguarded call is a
 * crash waiting for one of those. The worst place for it is `ThemeModeProvider`, which reads a
 * preference in a `useState` initializer and wraps the entire application, so a throw there is not
 * a lost preference - it is a blank page with no route to recovery, for a user whose only mistake
 * was browsing privately.
 *
 * The rule this module exists to make checkable: a preference is a convenience, so losing one is
 * always preferable to failing. Every function here degrades to "as if nothing was stored" and
 * none of them throw. `StorageGuardTests` in `storage.test.ts` pins that no other file reaches
 * around this one.
 */

/**
 * Runs `access` against the backing store, returning `fallback` if anything at all goes wrong.
 *
 * One try/catch rather than one per function, and it deliberately covers BOTH failure modes,
 * which happen at different moments:
 *
 * - Reading the `localStorage` global. When site data is blocked the throw comes from the
 *   property access itself, before any method is called, so a `typeof` check alone is not enough.
 * - Calling the method. `setItem` throws when the origin is over quota even though the store was
 *   perfectly readable a line earlier.
 *
 * An earlier draft guarded both places separately. That was one layer too many to be testable:
 * deleting either one left the other covering it, so no test could show the inner guard mattering,
 * and an untestable guard is indistinguishable from a decorative one.
 */
function withStore<T>(access: (store: Storage) => T, fallback: T): T {
  try {
    if (typeof localStorage === "undefined") {
      return fallback;
    }
    return access(localStorage);
  } catch {
    // Unavailable, blocked, or over quota. The caller's in-memory state is already correct; only
    // the memory of it across reloads is lost, which is not worth interrupting the user for.
    return fallback;
  }
}

/** The stored string for a key, or null when absent or unreadable. */
export function readPref(key: string): string | null {
  return withStore((s) => s.getItem(key), null);
}

/** Persists a preference. Silently does nothing when storage is unavailable. */
export function writePref(key: string, value: string): void {
  withStore((s) => s.setItem(key, value), undefined);
}

/** Forgets a preference. Silently does nothing when storage is unavailable. */
export function removePref(key: string): void {
  withStore((s) => s.removeItem(key), undefined);
}

/**
 * A JSON-encoded preference, falling back when it is absent, unreadable, or not valid JSON.
 *
 * The last case is the one worth having: stored JSON is parsed at startup by whoever wrote it, and
 * a half-written or hand-edited value would otherwise throw from a render path. Callers had been
 * writing `JSON.parse(localStorage.getItem(k) ?? "[]")`, which handles the missing key and none of
 * the rest.
 */
export function readJsonPref<T>(key: string, fallback: T): T {
  const raw = readPref(key);
  if (raw === null) {
    return fallback;
  }
  try {
    return JSON.parse(raw) as T;
  } catch {
    return fallback;
  }
}

/** Persists a JSON-encoded preference. Silently does nothing when storage is unavailable. */
export function writeJsonPref(key: string, value: unknown): void {
  try {
    writePref(key, JSON.stringify(value));
  } catch {
    /* JSON.stringify throws on a circular value; writePref itself never does. */
  }
}
