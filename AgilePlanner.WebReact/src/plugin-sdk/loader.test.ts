import { describe, expect, it } from "vitest";
import { SDK_MAJOR } from "./contract";
import { sdkIsCompatible } from "../plugin-loader";

/**
 * The SDK compatibility gate.
 *
 * Every plugin passes through this before its bundle is imported, and both ways of getting it
 * wrong are quiet: too strict and the app silently loads no plugins at all, too loose and a
 * plugin built against a contract this app no longer honours runs anyway and fails somewhere
 * inside its own render.
 */
describe("sdkIsCompatible", () => {
  it("accepts the range this app's SDK satisfies", () => {
    expect(sdkIsCompatible(`^${SDK_MAJOR}`)).toBe(true);
    // Not what the build writes, but what someone writes by hand, and the same major either way.
    expect(sdkIsCompatible(String(SDK_MAJOR))).toBe(true);
    expect(sdkIsCompatible(`~${SDK_MAJOR}`)).toBe(true);
    expect(sdkIsCompatible(` ^${SDK_MAJOR} `)).toBe(true);
  });

  it("refuses other majors", () => {
    expect(sdkIsCompatible(`^${SDK_MAJOR + 1}`)).toBe(false);
    expect(sdkIsCompatible(`^${SDK_MAJOR + 10}`)).toBe(false);
    // Not a prefix match: ^1 must not accept a plugin built for ^11.
    expect(sdkIsCompatible(`^${SDK_MAJOR}${SDK_MAJOR}`)).toBe(false);
  });

  it("refuses what it cannot read, rather than assuming the best", () => {
    for (const range of ["", "   ", "latest", "^", "v1", "1.x", ">=1"]) {
      expect(sdkIsCompatible(range), `"${range}" should not be accepted`).toBe(false);
    }
  });
});
