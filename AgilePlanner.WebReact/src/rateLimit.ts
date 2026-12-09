/**
 * Refusals from the API's rate limiter, and waiting them out.
 *
 * The limiter refuses a request before any endpoint sees it, so sending the same request again
 * once the wait is over is safe, a save included. Only its refusal is sent again: a plugin that
 * did too much in one request also answers 429 (`plugins.quotaExceeded`), but after its work ran,
 * and sending that again would do the work again.
 *
 * The limiter refills a little every second and says how long until it has room
 * (Specs/CodeQualityReview.md A4), so a refused request usually goes through on the next try,
 * about a second later, and a person sees a page that took a moment longer rather than one that
 * failed.
 */

/** The limiter's refusal code: RequestErrors.TooMany on the server. */
export const RATE_LIMITED = "requests.tooMany";

/**
 * The longest a request waits, in all, for the limiter to let it through. Past this it fails with
 * the refusal, which says to slow down: a person waiting longer than this for a page is better
 * told why.
 */
export const RATE_LIMIT_PATIENCE_MS = 10_000;

/** Whether a response is the rate limiter's refusal, and so safe to send again. */
export function isRateLimited(status: unknown, body: unknown): boolean {
  return (
    status === 429 && !!body && typeof body === "object" && (body as { code?: unknown }).code === RATE_LIMITED
  );
}

/**
 * How long to wait before sending a refused request again, from its Retry-After: the seconds it
 * gives, or one second when there is none the app can read. Up to half a second more is added at
 * random, so the requests a page sent together and had refused together do not all come back in
 * the same instant and meet the same refusal.
 */
export function retryDelayMs(retryAfter: string | null | undefined, random: () => number = Math.random): number {
  const seconds = Number(retryAfter);
  const base = retryAfter && Number.isFinite(seconds) && seconds > 0 ? seconds * 1000 : 1000;
  return base + Math.round(random() * 500);
}

/** A refusal's Retry-After, as the response gave it: null when there was none. */
export type RateLimitRefusal = { retryAfter: string | null };

/**
 * Sends a request until the rate limiter lets it through, and answers with the last response:
 * the one it let through, or the last refusal once waiting again would take the request past
 * RATE_LIMIT_PATIENCE_MS, or once the caller stops waiting (the signal).
 *
 * `refusal` says whether a response is the limiter's refusal, and its Retry-After if so.
 */
export async function sendPastRateLimit<T>(
  send: () => Promise<T>,
  refusal: (response: T) => Promise<RateLimitRefusal | null>,
  signal?: AbortSignal,
  now: () => number = Date.now,
): Promise<T> {
  const deadline = now() + RATE_LIMIT_PATIENCE_MS;
  for (;;) {
    const response = await send();
    const refused = await refusal(response);
    if (!refused) return response;
    const wait = retryDelayMs(refused.retryAfter);
    if (now() + wait > deadline || !(await pause(wait, signal))) return response;
  }
}

/**
 * `fetch`, past the rate limiter: for the few API calls the app makes without the store, such as
 * the plugin list it asks for while starting and a task export's download.
 */
export function fetchPastRateLimit(url: string, init?: RequestInit): Promise<Response> {
  return sendPastRateLimit(
    () => fetch(url, init),
    async (response) => {
      if (response.status !== 429) return null;
      // A clone, so the caller can still read the refusal's body when it is the last response.
      const body: unknown = await response
        .clone()
        .json()
        .catch(() => null);
      return isRateLimited(response.status, body) ? { retryAfter: response.headers.get("Retry-After") } : null;
    },
    init?.signal ?? undefined,
  );
}

/** Waits, and says whether it waited the whole time rather than being stopped by the signal. */
function pause(ms: number, signal?: AbortSignal): Promise<boolean> {
  return new Promise((resolve) => {
    if (signal?.aborted) {
      resolve(false);
      return;
    }
    const stop = () => {
      clearTimeout(timer);
      resolve(false);
    };
    const timer = setTimeout(() => {
      signal?.removeEventListener("abort", stop);
      resolve(true);
    }, ms);
    signal?.addEventListener("abort", stop, { once: true });
  });
}
