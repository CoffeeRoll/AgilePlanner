import { afterEach, describe, expect, it, vi } from "vitest";
import { fetchPastRateLimit, isRateLimited, retryDelayMs, sendPastRateLimit, type RateLimitRefusal } from "./rateLimit";

const limiterRefusal = { status: 429, data: { code: "requests.tooMany", detail: "Too many requests." } };
// A plugin that did too much in one request: also a 429, but its work ran, so it is never sent again.
const pluginQuota = { status: 429, data: { code: "plugins.quotaExceeded", detail: "Plugin 'Poker' exceeded..." } };

describe("isRateLimited", () => {
  it("is the limiter's refusal, and nothing else that answers 429", () => {
    expect(isRateLimited(limiterRefusal.status, limiterRefusal.data)).toBe(true);
    expect(isRateLimited(pluginQuota.status, pluginQuota.data)).toBe(false);
    expect(isRateLimited(429, "Too many requests.")).toBe(false);
    expect(isRateLimited(403, limiterRefusal.data)).toBe(false);
  });
});

describe("retryDelayMs", () => {
  it("waits as long as Retry-After says, plus up to half a second", () => {
    expect(retryDelayMs("1", () => 0)).toBe(1000);
    expect(retryDelayMs("6", () => 1)).toBe(6500);
  });

  it("waits a second when there is no Retry-After the app can read", () => {
    // A cross-origin response hides the header unless the API exposes it.
    expect(retryDelayMs(null, () => 0)).toBe(1000);
    expect(retryDelayMs("", () => 0)).toBe(1000);
    expect(retryDelayMs("Wed, 09 Dec 2026 12:00:00 GMT", () => 0)).toBe(1000);
  });
});

describe("sendPastRateLimit", () => {
  afterEach(() => {
    vi.useRealTimers();
  });

  type Answer = { status: number; data: unknown };

  /** Answers with each of `responses` in turn, counting the sends. */
  function server(...responses: Answer[]) {
    const sent = { count: 0 };
    const send = () => Promise.resolve(responses[Math.min(sent.count++, responses.length - 1)]);
    return { send, sent };
  }

  const refusalOf = (response: Answer): Promise<RateLimitRefusal | null> =>
    Promise.resolve(isRateLimited(response.status, response.data) ? { retryAfter: "1" } : null);

  it("sends a refused request again once the wait is over, and answers with what got through", async () => {
    vi.useFakeTimers();
    const ok = { status: 200, data: { id: 7 } };
    const { send, sent } = server(limiterRefusal, ok);

    const answer = sendPastRateLimit(send, refusalOf);
    await vi.advanceTimersByTimeAsync(1500);

    await expect(answer).resolves.toBe(ok);
    expect(sent.count).toBe(2);
  });

  it("never sends a plugin's quota refusal again", async () => {
    const { send, sent } = server(pluginQuota);

    await expect(sendPastRateLimit(send, refusalOf)).resolves.toBe(pluginQuota);
    expect(sent.count).toBe(1);
  });

  it("gives up with the refusal once waiting again would pass ten seconds", async () => {
    vi.useFakeTimers();
    const { send, sent } = server(limiterRefusal);

    const answer = sendPastRateLimit(send, refusalOf);
    await vi.advanceTimersByTimeAsync(20_000);

    await expect(answer).resolves.toBe(limiterRefusal);
    // Waits of 1 to 1.5 seconds: at least six fit in ten seconds, and no more than ten.
    expect(sent.count).toBeGreaterThanOrEqual(7);
    expect(sent.count).toBeLessThanOrEqual(11);
  });

  it("stops waiting when the caller does: a page that was left", async () => {
    vi.useFakeTimers();
    const { send, sent } = server(limiterRefusal, { status: 200, data: {} });
    const left = new AbortController();

    const answer = sendPastRateLimit(send, refusalOf, left.signal);
    await vi.advanceTimersByTimeAsync(200);
    left.abort();

    await expect(answer).resolves.toBe(limiterRefusal);
    expect(sent.count).toBe(1);
  });
});

describe("fetchPastRateLimit", () => {
  afterEach(() => {
    vi.unstubAllGlobals();
    vi.useRealTimers();
  });

  const refused = (retryAfter: string) =>
    new Response(JSON.stringify(limiterRefusal.data), {
      status: 429,
      headers: { "Content-Type": "application/problem+json", "Retry-After": retryAfter },
    });

  it("waits as long as the refusal's Retry-After says before asking again", async () => {
    vi.useFakeTimers();
    const fetch = vi.fn().mockResolvedValueOnce(refused("2")).mockResolvedValueOnce(new Response("[]"));
    vi.stubGlobal("fetch", fetch);

    const answer = fetchPastRateLimit("/api/v1/plugins/frontend");
    await vi.advanceTimersByTimeAsync(1900);
    expect(fetch).toHaveBeenCalledTimes(1);
    await vi.advanceTimersByTimeAsync(700);

    expect((await answer).status).toBe(200);
    expect(fetch).toHaveBeenCalledTimes(2);
  });

  it("leaves the last refusal's body for the caller to read", async () => {
    vi.useFakeTimers();
    vi.stubGlobal("fetch", vi.fn().mockImplementation(() => Promise.resolve(refused("1"))));

    const answer = fetchPastRateLimit("/api/v1/projects/1/tasks/export");
    await vi.advanceTimersByTimeAsync(20_000);
    const response = await answer;

    expect(response.status).toBe(429);
    expect(await response.json()).toMatchObject({ code: "requests.tooMany" });
  });
});
