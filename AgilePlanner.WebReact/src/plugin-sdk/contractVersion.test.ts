import { readFileSync } from "node:fs";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { SDK_MAJOR } from "./contract";

/**
 * SDK_MAJOR and the npm package's version are the same contract, stated twice.
 *
 * They have to agree. SDK_MAJOR is what the HOST reports and what plugin-loader.ts gates every
 * plugin on; the package version is what a plugin author installs and what the build writes into
 * each plugin.json as "^<major>". When they disagree the app refuses every plugin, with a console
 * message naming both numbers and nothing naming the cause.
 *
 * That is not hypothetical. The contract moved to 3.0.0 across the NuGet packages and the npm
 * package, and this constant stayed at 2, so every plugin frontend was skipped and the application
 * simply had no plugin navigation - while the backend half loaded all five cleanly, which made it
 * look like a frontend bug in the plugins rather than a version the host had not been told about.
 */
describe("the frontend contract version", () => {
  const packageJson = JSON.parse(
    readFileSync(
      fileURLToPath(new URL("../../../packages/plugin-sdk/package.json", import.meta.url)),
      "utf8",
    ),
  ) as { version: string };

  it("matches the major of the published npm package", () => {
    const major = Number(packageJson.version.split(".")[0]);

    expect(Number.isInteger(major)).toBe(true);
    expect(SDK_MAJOR).toBe(major);
  });
});
