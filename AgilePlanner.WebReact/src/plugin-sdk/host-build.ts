import { resolve } from "node:path";
import type { Plugin } from "vite";
import type { ManifestTransform } from "workbox-build";
import { SHARED_MODULES } from "./build";

/**
 * The HOST half of the shared-module contract. Not part of `@agileplanner/plugin-sdk` - plugins
 * never import this - but it reads the same SHARED_MODULES list their builds do, which is the
 * point: the set a plugin marks external and the set the host actually serves cannot drift,
 * because there is only one of them.
 */

/**
 * `@mui/material` -> `mui-material`. Derived rather than a lookup table, so adding a shared module
 * is adding one entry to SHARED_MODULES and nothing else. The names only ever appear in the
 * generated import map, so they need to be unique and stable, not pretty.
 */
export const sharedModuleSlug = (specifier: string) =>
  specifier.replace(/^@/, "").replace(/\//g, "-");

/**
 * Shared modules that are CommonJS, and so need a shim rather than being their own entry.
 *
 * An ES package used directly as an entry exports exactly what it declares. A CommonJS one does
 * not: the interop gives Rollup a module whose only real export is `default`, and named imports
 * elsewhere in the build are compiled into property reads on it. That is invisible inside the
 * app and fatal across the boundary, where a plugin's `import { useState } from "react"` is a
 * genuine ESM named import the browser checks against the module's declared exports.
 *
 * The React packages are the CommonJS ones today. The assertion in generateBundle is what makes
 * this list safe to be wrong: a shared module that needs shimming and is not listed here fails
 * the build with the names it is missing.
 */
const NEEDS_CJS_SHIM = new Set(["react", "react-dom", "react/jsx-runtime"]);

const VIRTUAL = "\0agp-shared:";

/**
 * What the package really exports, according to Node.
 *
 * Node applies the same cjs-module-lexer detection to CommonJS that it uses for `import { x }`
 * in a .mjs file, so this reports React's actual 36 exports where Rollup's interop reports five
 * internals. Returns null when the package cannot be imported here - `@agileplanner/plugin-sdk`
 * is TypeScript source resolved through an alias, and has no Node-importable form.
 */
async function namedExportsAccordingToNode(specifier: string): Promise<string[] | null> {
  try {
    const ns: object = await import(specifier);
    return Object.keys(ns).filter(
      // `__esModule` is the interop marker rather than an export anyone imports, and Rollup does
      // not re-emit it. Anything not a plain identifier could not be written as a named export.
      (k) => k !== "default" && k !== "__esModule" && /^[A-Za-z_$][\w$]*$/.test(k),
    );
  } catch {
    return null;
  }
}

/**
 * Serves the shared modules at fixed URLs and tells the browser where they are.
 *
 * Each shared module becomes an extra Rollup entry that re-exports the real one. Because it is
 * the SAME build as the app, each package is one module in one graph: the entry and the app's own
 * code end up pointing at the same emitted chunk, so `useState` inside a plugin is the app's
 * `useState`. Building them separately would produce two Reacts that look identical and share no
 * hooks.
 *
 * The filenames are deliberately NOT content-hashed. index.html carries the import map and is
 * precached by the service worker, so a stale index.html is a real state - and a stale map that
 * names `/shared/react-a1b2c3.js` points at a file the new release no longer has. Stable names
 * survive that; the cost is that `/shared/*` must be served with a short max-age and revalidated,
 * rather than cached forever like the hashed chunks.
 */
export function shareModulesWithPlugins(): Plugin {
  return {
    name: "agileplanner:share-modules-with-plugins",
    // Build only. In dev, Vite rewrites bare specifiers itself and plugins are compiled from
    // source, so an import map here would name files that do not exist yet.
    apply: "build",

    config(userConfig) {
      const root = userConfig.root ?? process.cwd();
      return {
        build: {
          rollupOptions: {
            // Vite sets this to false for app builds, where entries exist to be *run* and their
            // exports are dead weight. These entries exist to be *imported*, so without this
            // Rollup drops their signatures: shared/mui-material.js came out with zero exports
            // and shared/react.js exported five minified internals. The build succeeds, the app
            // is unaffected, and every plugin would fail on its first import.
            //
            // "allow-extension" rather than "strict" because these double as the shared chunks
            // the app's own code imports from, so they legitimately export more than they declare.
            preserveEntrySignatures: "allow-extension",
            input: {
              // Named explicitly because declaring any input replaces Vite's implicit one, and
              // losing index.html turns the app build into a silent no-op.
              index: resolve(root, "index.html"),
              // The package ITSELF is the entry, rather than a module that re-exports it.
              // `export * from "react"` looks equivalent and is not: React is CommonJS, and the
              // interop gives the re-exporting module a default export and nothing else, so
              // shared/react.js came out exporting `R c default g r` - five minified internals,
              // no `useState`. The app never noticed, because Rollup compiles its named imports
              // into property reads on that default. A separately built plugin cannot: its
              // `import { useState } from "react"` is a real ESM named import, and the browser
              // rejects it against a module that does not declare one.
              ...Object.fromEntries(
                SHARED_MODULES.map((m) => [
                  `shared/${sharedModuleSlug(m)}`,
                  NEEDS_CJS_SHIM.has(m) ? `${VIRTUAL}${m}` : m,
                ]),
              ),
            },
            output: {
              entryFileNames: (chunk) =>
                chunk.name.startsWith("shared/") ? "[name].js" : "assets/[name]-[hash].js",
            },
          },
        },
      };
    },

    resolveId(id) {
      return id.startsWith(VIRTUAL) ? id : null;
    },

    async load(id) {
      if (!id.startsWith(VIRTUAL)) return null;
      const specifier = id.slice(VIRTUAL.length);
      const names = await namedExportsAccordingToNode(specifier);
      if (!names) {
        this.error(`${specifier} needs a CommonJS shim but cannot be imported to enumerate it`);
        return null;
      }
      // Destructuring an import IS a declaration of named exports, which is the whole point:
      // these have to be exports the browser can see, not property reads a bundler resolves.
      return [
        `import ns from ${JSON.stringify(specifier)};`,
        `export default ns;`,
        `export const { ${names.join(", ")} } = ns;`,
      ].join("\n");
    },

    async generateBundle(_options, bundle) {
      const shared = Object.values(bundle).filter(
        (c) => c.type === "chunk" && c.name.startsWith("shared/"),
      );
      const problems: string[] = [];

      for (const chunk of shared) {
        if (chunk.type !== "chunk") continue;
        const specifier = SHARED_MODULES.find(
          (m) => `shared/${sharedModuleSlug(m)}` === chunk.name,
        );
        if (!specifier) continue;

        // Every name Node can see must be a name the browser can see. This is the check that
        // caught React shipping `R c default g r` instead of its API - a build that succeeded,
        // deployed, and would have failed every plugin on its first import.
        const expected = await namedExportsAccordingToNode(specifier);
        if (!expected) continue; // not Node-importable; nothing to compare against
        const missing = expected.filter((n) => !chunk.exports.includes(n));
        if (missing.length > 0) {
          problems.push(
            `  ${chunk.fileName} is missing ${missing.length} of ${specifier}'s exports: ` +
              `${missing.slice(0, 8).join(", ")}${missing.length > 8 ? ", ..." : ""}`,
          );
        }
      }

      if (problems.length > 0) {
        this.error(
          `Shared entries do not export what plugins will import:\n${problems.join("\n")}\n` +
            `A CommonJS package cannot be its own entry here - add it to NEEDS_CJS_SHIM in ` +
            `host-build.ts.`,
        );
      }
    },


    transformIndexHtml() {
      const imports = Object.fromEntries(
        SHARED_MODULES.map((m) => [m, `/shared/${sharedModuleSlug(m)}.js`]),
      );
      return [
        {
          tag: "script",
          attrs: { type: "importmap" },
          children: JSON.stringify({ imports }, null, 2),
          // Must precede every module script: the browser locks the import map in as soon as the
          // first module loads, and a map added after that is ignored outright.
          injectTo: "head-prepend",
        },
      ];
    },
  };
}

/**
 * Precaches everything the app entry STATICALLY imports, however Rollup happened to split it.
 *
 * The shell used to be a single `assets/index-*.js`, so one glob covered it. Adding the shared
 * entries changed the chunking - Rollup groups modules by which entries reach them, and MUI is
 * now reached by two - so the shell became five files with names like `CardTypeChip-*.js`, of
 * which the glob still matched one. Nothing failed: the service worker installed a shell missing
 * 870 KB of itself, and the runtime cache quietly filled the gap on first load. Only an install
 * followed by going offline would have shown it.
 *
 * Globs cannot express this, since the names are content-hashed and arbitrary. Rollup's own
 * import graph can, so this walks it: static imports only, which is exactly the shell/lazy-route
 * line the precache is drawn along.
 *
 * Returns both halves because they belong to different plugins - the walk needs Rollup's bundle,
 * the result is needed by Workbox - but they are one idea and neither works alone.
 */
export function precacheStaticShell(): { plugin: Plugin; manifestTransform: ManifestTransform } {
  const shell = new Map<string, number>();

  return {
    plugin: {
      name: "agileplanner:precache-static-shell",
      apply: "build",
      generateBundle(_options, bundle) {
        const entry = Object.values(bundle).find(
          (c) => c.type === "chunk" && c.isEntry && c.name === "index",
        );
        if (!entry || entry.type !== "chunk") {
          this.error("no index entry chunk, so the service worker shell cannot be determined");
          return;
        }
        // Breadth-first over `imports` only. `dynamicImports` is deliberately not followed: those
        // are the lazy route chunks (mermaid, cytoscape, katex - some 4.7 MB) that runtimeCaching
        // picks up the first time a page needs one.
        const queue = [entry.fileName];
        while (queue.length > 0) {
          const fileName = queue.pop()!;
          if (shell.has(fileName)) continue;
          const chunk = bundle[fileName];
          if (chunk?.type !== "chunk") continue;
          shell.set(fileName, Buffer.byteLength(chunk.code));
          queue.push(...chunk.imports);
        }
      },
    },

    manifestTransform: (entries) => {
      const already = new Set(entries.map((e) => e.url.replace(/^\//, "")));
      const missing = [...shell]
        .filter(([url]) => !already.has(url))
        // Content-hashed, so no revision is needed - a changed file is a different URL.
        .map(([url, size]) => ({ url, revision: null, size }));
      return { manifest: [...entries, ...missing] };
    },
  };
}
