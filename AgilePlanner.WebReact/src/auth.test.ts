import { describe, expect, it } from "vitest";
import { refreshDelayMs } from "./auth";

// The proactive refresh timer aims to renew the access token ~1 minute before it expires,
// floored at 5s so an already-expired (or near-expired) token never schedules a busy loop.
describe("refreshDelayMs", () => {
  const now = 1_000_000;

  it("schedules a minute before expiry for a fresh 5-minute token", () => {
    // 5 min out -> refresh in 4 min.
    expect(refreshDelayMs(now + 5 * 60_000, now)).toBe(4 * 60_000);
  });

  it("floors to the minimum when the token is within a minute of expiry", () => {
    expect(refreshDelayMs(now + 30_000, now)).toBe(5_000); // 30s left -> lead would be negative
    expect(refreshDelayMs(now + 60_000, now)).toBe(5_000); // exactly at the lead -> floored
  });

  it("floors to the minimum for an already-expired token instead of going negative", () => {
    expect(refreshDelayMs(now - 120_000, now)).toBe(5_000);
  });

  it("never returns below the 5s floor", () => {
    for (const secondsOut of [0, 1, 10, 55, 59, 61]) {
      expect(refreshDelayMs(now + secondsOut * 1000, now)).toBeGreaterThanOrEqual(5_000);
    }
  });
});
