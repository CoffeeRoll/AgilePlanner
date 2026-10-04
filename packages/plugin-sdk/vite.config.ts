import { readdirSync, readFileSync, rmSync, writeFileSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { defineConfig, type Plugin } from "vite";
import dts from "vite-plugin-dts";

/**
 * Builds the publishable `@agileplanner/plugin-sdk` from core's own SDK source.
 *
 * The package is **types plus build tooling**, not a library. Its two entry points have genuinely
 * different natures:
 *
 * - `.` — the contract. What a plugin consumes is `index.d.ts`; the JavaScript is a stub that
 *   throws, because the real module comes from the host at runtime through the import map.
 * - `./build` — real, executed code: `agilePlannerPlugin()`, `SHARED_MODULES` and the boundary
 *   checks a plugin's own vite.config.ts runs.
 *
 * Built from `src/plugin-sdk/` rather than duplicating it, so the published types cannot drift
 * from what the host serves. There is one definition of the contract; this packages it.
 */
const web = fileURLToPath(new URL("../../AgilePlanner.WebReact/", import.meta.url));
const here = fileURLToPath(new URL(".", import.meta.url));
const outDir = join(here, "dist");

/**
 * Replaces the emitted `index.js` with the stub.
 *
 * The vite entry has to be the REAL barrel, because vite-plugin-dts derives declarations from the
 * entry — pointing it at the stub produced a correct-looking build with an empty `index.d.ts`,
 * which would have failed every plugin at type-check with no obvious cause. So the barrel is
 * compiled for its types, and the JavaScript that falls out is discarded here: shipping it would
 * put a second copy of core's components and `api` slice one bundler mistake away.
 */
function shipTheStubNotTheBundle(): Plugin {
  return {
    name: "agileplanner:sdk-runtime-stub",
    closeBundle() {
      writeFileSync(join(outDir, "index.js"), readFileSync(join(here, "runtime-stub.js")));

      // Everything else Rollup emitted is a chunk of the app that got dragged in by compiling
      // the barrel — mermaid, cytoscape, katex, the lot. None of it belongs in a package whose
      // JavaScript is a single stub, and `files: ["dist"]` would publish all of it.
      const keep = new Set(["index.js", "build.js"]);
      for (const name of readdirSync(outDir)) {
        if (name.endsWith(".js") && !keep.has(name)) rmSync(join(outDir, name));
        // style.css is 1.4 MB of katex and mermaid styling, pulled in by compiling components
        // the barrel re-exports. The host already serves those styles; a plugin importing them
        // would ship a second copy.
        if (name.endsWith(".css")) rmSync(join(outDir, name));
      }

      // Tests are in src and so get declarations too. They are noise in a published package and
      // reference vitest, which a consumer has no reason to have installed.
      for (const file of readdirSync(join(outDir, "plugin-sdk"))) {
        if (file.includes(".test.")) rmSync(join(outDir, "plugin-sdk", file));
      }
    },
  };
}

export default defineConfig({
  plugins: [
    dts({
      tsconfigPath: `${web}tsconfig.json`,
      // The whole of src, because the barrel re-exports from it: `export type * from "../types"`
      // and the shared components. Narrowing this to src/plugin-sdk emitted declarations whose
      // references dangled, which type-checks here and fails in the consumer.
      //
      // rollupTypes would collapse this to one file and is deliberately NOT used: it needs
      // api-extractor and did not produce an entry for this graph. The tree is types-only — no
      // implementation ships — and the `exports` map in package.json is what stops a plugin
      // importing into it, so the boundary is enforced by resolution rather than by absence.
      include: [`${web}src/**/*.ts`, `${web}src/**/*.tsx`],
      // The app's build injects these ambient types; a standalone declaration program does
      // not, so import.meta.env and import.meta.glob fail to type-check without them.
      compilerOptions: { types: ["vite/client", "vite-plugin-pwa/client"] },
    }),
    shipTheStubNotTheBundle(),
  ],
  resolve: {
    alias: { "@agileplanner/plugin-sdk": `${web}src/plugin-sdk/index.ts` },
  },
  build: {
    outDir,
    emptyOutDir: true,
    lib: {
      entry: {
        index: `${web}src/plugin-sdk/index.ts`,
        build: `${web}src/plugin-sdk/build.ts`,
      },
      formats: ["es"],
    },
    rollupOptions: {
      // build.ts runs in Node inside a plugin's Vite process, so Vite and the Node builtins stay
      // external. The app's own dependencies are external too — nothing here is meant to ship.
      external: [/^node:/, "vite", "rollup", /^react/, /^@mui/, /^@emotion/, /^@reduxjs/],
      output: { entryFileNames: "[name].js" },
    },
  },
});
