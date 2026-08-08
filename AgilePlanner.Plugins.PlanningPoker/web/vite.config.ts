import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";
// The SDK's build-time half. Becomes "@agileplanner/plugin-sdk/build" once it is a package;
// a relative path is acceptable here because a build config is not shipped code.
import { agilePlannerPlugin } from "../../AgilePlanner.WebReact/src/plugin-sdk/build";

/**
 * Builds this plugin into a single ES module the host loads at runtime.
 *
 * Almost everything lives in agilePlannerPlugin: lib mode, the shared modules to leave external,
 * output naming, and the manifest. Those are a contract with the host rather than choices this
 * plugin gets to make, and spelling them out per plugin meant four copies that had already begun
 * to drift. What is left here is what is genuinely this plugin's own.
 */
export default defineConfig({
  plugins: [react(), agilePlannerPlugin({ id: "planningpoker", backendPlugin: "Planning poker", sdk: "^1" })],
  resolve: {
    // While the SDK is core source rather than a package. It is external, so this only matters
    // for type-aware tooling; the emitted bundle keeps the bare specifier either way.
    alias: {
      "@agileplanner/plugin-sdk": fileURLToPath(
        new URL("../../AgilePlanner.WebReact/src/plugin-sdk/index.ts", import.meta.url),
      ),
    },
  },
});
