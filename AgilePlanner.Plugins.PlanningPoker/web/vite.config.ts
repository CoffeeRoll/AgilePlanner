import { fileURLToPath } from "node:url";
import react from "@vitejs/plugin-react";
import { defineConfig } from "vite";
// The SDK's build-time half. Becomes "@agileplanner/plugin-sdk/build" once it is a package;
// a relative path is acceptable here because a build config is not shipped code.
import { enforceSharedModuleBoundary, pluginManifest, SHARED_MODULES } from "../../AgilePlanner.WebReact/src/plugin-sdk/build";

/**
 * Builds this plugin into a single ES module the host loads at runtime.
 *
 * Deliberately self-contained rather than importing a shared factory from core: a plugin in
 * its own repository owns its build, and a config that reaches back into this repo is the
 * exact coupling the whole exercise removes. The four first-party plugins therefore carry
 * near-identical configs, which is the right kind of duplication — it is what the template
 * repo will show, and what a third-party author copies.
 */
export default defineConfig({
  plugins: [
    react(),
    enforceSharedModuleBoundary(),
    pluginManifest({ id: "planningpoker", backendPlugin: "Planning poker", sdk: "^1" }),
  ],
  resolve: {
    // While the SDK is core source rather than a package. It is `external` below, so this only
    // matters for the type-aware tooling; the emitted bundle keeps the bare specifier either way.
    alias: {
      "@agileplanner/plugin-sdk": fileURLToPath(
        new URL("../../AgilePlanner.WebReact/src/plugin-sdk/index.ts", import.meta.url),
      ),
    },
  },
  build: {
    outDir: "dist",
    emptyOutDir: true,
    lib: {
      entry: fileURLToPath(new URL("./src/index.tsx", import.meta.url)),
      formats: ["es"],
    },
    rollupOptions: {
      // Anything carrying React context, or that must be a singleton, comes FROM THE HOST at
      // runtime through the import map. Everything else — notably @mui/icons-material, whose
      // icons are leaf components with no context — is bundled here. Two copies of MUI would
      // mean a plugin that ignores the app's theme; two copies of React would mean no hooks
      // at all. See Specs/FrontendPlugins.md, "Sharing rules".
      external: SHARED_MODULES,
      output: {
        // Content-hashed, so a new version of this plugin is a new URL and no cache can serve
        // the old one. The manifest below is what tells the host which name to load.
        entryFileNames: "plugin-[hash].js",
        chunkFileNames: "[name]-[hash].js",
        assetFileNames: "[name]-[hash][extname]",
      },
    },
  },
});
