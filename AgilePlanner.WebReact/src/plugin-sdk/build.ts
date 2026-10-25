import { createHash } from "node:crypto";
import { existsSync, readFileSync, writeFileSync } from "node:fs";
import { join, resolve } from "node:path";
import type { Plugin } from "vite";

/**
 * Build-time half of the SDK: what a plugin's vite.config.ts needs to produce a bundle this
 * host can load. Becomes `@agileplanner/plugin-sdk/build` when the SDK is packaged; until then
 * plugin configs reach it by relative path, which is the one place they are allowed to, because
 * a build config is not shipped code.
 */

/**
 * Modules the HOST provides at runtime, resolved through the import map in its index.html.
 *
 * The rule is identity, not size: share anything carrying React context or that must be a
 * singleton, bundle everything else. Two copies of MUI means a plugin that silently ignores the
 * app's theme; two copies of React means no hooks at all.
 *
 * @mui/icons-material is pointedly absent. Its icons are leaf components with no context, and
 * sharing them would need an import-map entry per icon - so plugins bundle the handful each
 * one uses, built on the host's SvgIcon (ROOT_REEXPORTS).
 */
export const SHARED_MODULES = [
  "react",
  "react-dom",
  "react/jsx-runtime",
  "react-router-dom",
  "react-redux",
  "@mui/material",
  "@emotion/react",
  "@emotion/styled",
  "@agileplanner/plugin-sdk",
];

export interface PluginManifestOptions {
  /** The plugin's directory name, lowercased - the id the host scopes it by. */
  id: string;
  /** The backend plugin's IAgilePlannerPlugin.Name, which the enable switches key on. */
  backendPlugin: string;
  /** Major of @agileplanner/plugin-sdk this was built against, e.g. "^1". */
  sdk: string;
}

export interface AgilePlannerPluginOptions extends PluginManifestOptions {
  /** The plugin's entry module, relative to its root. */
  entry?: string;
}

/**
 * Everything a plugin's build needs, as one plugin to add to vite.config.ts.
 *
 * The alternative - each plugin spelling out lib mode, externals, output naming and defines -
 * was what this repo did first, and the fourth copy was already drifting. Worse, the pieces are
 * not independent: `external` has to be exactly the set the host serves, the entry has to be
 * named so the manifest can find it, and getting either subtly wrong produces a plugin that
 * builds and then fails in a browser. That is a contract, not configuration, so the SDK owns it.
 *
 * What stays in the plugin's own config is what is genuinely its own: the React plugin, and (for
 * now) the alias that points @agileplanner/plugin-sdk at core's source until it is a real package.
 */
export function agilePlannerPlugin(options: AgilePlannerPluginOptions): Plugin[] {
  return [pluginBuildConfig(options), enforceSharedModuleBoundary(), pluginManifest(options)];
}

/** The build settings half of {@link agilePlannerPlugin}. */
function pluginBuildConfig(options: AgilePlannerPluginOptions): Plugin {
  return {
    name: "agileplanner:plugin-build",
    apply: "build",
    config(userConfig, env) {
      const root = userConfig.root ?? process.cwd();
      return {
        define: {
          // Vite substitutes this for an APP build but not for a library one, so a dependency
          // guarding its development warnings with `process.env.NODE_ENV !== "production"` -
          // prop-types, which React ecosystem packages still pull in - reaches the browser
          // intact and throws `process is not defined` on import. The plugin then does not load
          // at all, and nothing in the build hints at why. Substituting it here also lets the
          // minifier drop those branches.
          "process.env.NODE_ENV": JSON.stringify(
            env.mode === "development" ? "development" : "production",
          ),
        },
        build: {
          outDir: "dist",
          emptyOutDir: true,
          lib: { entry: resolve(root, options.entry ?? "src/index.tsx"), formats: ["es"] },
          rollupOptions: {
            // Anything carrying React context, or that must be a singleton, comes FROM THE HOST
            // at runtime through its import map. Everything else - notably @mui/icons-material,
            // whose icons are leaf components with no context - is bundled here. Two copies of
            // MUI would mean a plugin that ignores the app's theme; two copies of React would
            // mean no hooks at all. See Specs/FrontendPlugins.md, "Sharing rules".
            external: SHARED_MODULES,
            output: {
              // Content-hashed, so a new version of a plugin is a new URL that no cache can
              // serve stale. plugin.json is what tells the host which name to load.
              entryFileNames: "plugin-[hash].js",
              chunkFileNames: "[name]-[hash].js",
              assetFileNames: "[name]-[hash][extname]",
            },
          },
        },
      };
    },
  };
}

/**
 * Writes plugin.json beside the bundle once the build knows its hashed filename.
 *
 * Generated rather than checked in, because `entry` and `integrity` both depend on the output:
 * a hand-maintained manifest is two values that change every release, and getting them wrong
 * means a host fetching a file that is not there.
 */
export function pluginManifest(options: PluginManifestOptions): Plugin {
  let entry: string | undefined;
  return {
    name: "agileplanner:manifest",
    // Two hooks, because the two facts arrive at different times: the entry's hashed NAME is
    // only known once chunks are rendered, and its CONTENT is only on disk after they are
    // written.
    generateBundle(_options, bundle) {
      const chunk = Object.values(bundle).find((c) => c.type === "chunk" && c.isEntry);
      if (!chunk) {
        this.error("no entry chunk was emitted, so plugin.json would describe nothing");
        return;
      }
      entry = chunk.fileName;
    },
    closeBundle() {
      // Undefined means generateBundle never completed - another plugin failed the build, and
      // its error is the one worth reading. Staying quiet here keeps it visible.
      if (!entry) return;
      const outDir = "dist";
      const manifest = {
        ...options,
        version: pluginVersion(),
        entry,
        // Subresource integrity, checked by the host before it executes anything.
        integrity: `sha384-${createHash("sha384").update(readFileSync(join(outDir, entry))).digest("base64")}`,
      };
      writeFileSync(join(outDir, "plugin.json"), `${JSON.stringify(manifest, null, 2)}\n`);
    },
  };
}

/**
 * The version this plugin ships as.
 *
 * Read from `Directory.Build.props` in the plugins repository - the same `PluginVersion` the NuGet
 * package is stamped with - rather than from the web half's `package.json`.
 *
 * Those two numbers had drifted completely apart: every plugin's `package.json` still said
 * `0.1.0` while its package was published as `2.3.4`, so the host's own refusal message read
 * `Plugin "jenkins" 0.1.0 was built for plugin-sdk ^1` to an administrator who had just installed
 * 2.3.4. A version in a diagnostic that does not match the version anyone can see is worse than no
 * version at all: it sends the reader looking for a release that does not exist.
 *
 * Falls back to the web package's own version when the props file cannot be found, so a plugin
 * built outside this repository still produces a manifest.
 */
function pluginVersion(): string {
  let dir = process.cwd();
  for (let up = 0; up < 5; up += 1) {
    const props = join(dir, "Directory.Build.props");
    if (existsSync(props)) {
      const match = /<PluginVersion>([^<]+)<\/PluginVersion>/.exec(readFileSync(props, "utf-8"));
      if (match) return match[1].trim();
    }
    dir = join(dir, "..");
  }
  return (JSON.parse(readFileSync("package.json", "utf-8")) as { version: string }).version;
}

/**
 * Subpaths of shared packages that are safe to compile in: plain values with no React context
 * and no singleton requirement, so a second copy is only bytes. `@mui/material/colors` is a
 * table of hex strings; there is nothing for a second copy of it to disagree with.
 */
const SAFE_SUBPATHS = [/^@mui\/material\/colors(\/|$)/];

/**
 * Deep imports a DEPENDENCY makes into a shared package whose root re-exports them, answered from
 * that root - which the host serves - instead of compiling a second copy in.
 *
 * @mui/icons-material builds every icon with `createSvgIcon` from "@mui/material/SvgIcon". Only the
 * root is shared, so that one import put a second SvgIcon, and the styling engine beneath it, into
 * every plugin with an icon: 77 kB of Gitea's 84 kB bundle, loaded at start for each plugin. MUI's
 * root re-exports all of that subpath (`export * from "./SvgIcon"`), so the icons take the host's
 * SvgIcon instead: one copy, themed by the app, for an import from a module the host already serves.
 *
 * Only for dependencies. A plugin's own deep import still fails the build below, because its author
 * can write the root import, and that is clearer than a rewrite nobody can see.
 */
const ROOT_REEXPORTS = new Map([
  [
    "@mui/material/SvgIcon",
    'export { SvgIcon as default, createSvgIcon, svgIconClasses, getSvgIconUtilityClass } from "@mui/material";',
  ],
]);

/** The module id a ROOT_REEXPORTS entry is served under. The NUL keeps other plugins off it. */
const ROOT_REEXPORT_ID = "\0agileplanner-root-reexport:";

/**
 * Enforces that SHARED_MODULES, and only SHARED_MODULES, crosses the boundary between plugin and
 * host. Both directions fail quietly without it, one at build time and one at runtime.
 *
 * TOO LITTLE EXTERNAL. `external: ["@mui/material"]` matches that specifier and nothing beneath
 * it, so `@mui/material/Button` is not external - Rollup simply bundles it, and the plugin ships
 * a second MUI that renders outside the app's theme. A second React would be worse and just as
 * quiet: nothing fails at build time and nothing looks obviously wrong at runtime.
 *
 * This half hooks RESOLUTION rather than inspecting the finished bundle, for two reasons. The
 * specifier is still the text the author wrote - by the time it is a module id it has become
 * `.../node_modules/@mui/material/Button/Button.js`, and nested installs make even the package name
 * ambiguous. And the importer is right there, so the error can name the file to edit. (Two
 * earlier attempts are worth not repeating: `chunk.imports` never sees it, because a non-external
 * import is bundled rather than imported; and walking module ids reports paths like
 * `@mui/material/node_modules/@mui/system/...`, a nested install of a package that is not shared.)
 *
 * TOO MUCH EXTERNAL. A bare specifier left in the output is a promise the host's import map can
 * keep. Emit one it has no entry for and the browser cannot resolve the module, so the plugin
 * does not load at all - and the build says nothing, because from Rollup's side an external
 * import is exactly what was asked for. That half is checked on the emitted chunks, which is the
 * one question `chunk.imports` genuinely answers.
 */
export function enforceSharedModuleBoundary(): Plugin {
  // Package roots only, dropping the subpath entries: "react/jsx-runtime" is a shared MODULE but
  // not a package. A scope counts as part of the name, so "@mui/material" is a root and
  // "@mui/material/Button" is not - the distinction this whole rule turns on. (Treating the "/"
  // in "@mui/material" as a subpath separator was a bug that quietly disabled the rule for every
  // scoped package, which is all of them worth checking.)
  const roots = SHARED_MODULES.filter((m) =>
    m.startsWith("@") ? m.split("/").length === 2 : !m.includes("/"),
  );
  const authored = new Map<string, Set<string>>();
  const dependencies = new Map<string, Set<string>>();

  return {
    name: "agileplanner:shared-module-boundary",
    // Before vite:resolve, which otherwise answers first and ends the chain - leaving this hook
    // never called and the rule silently inert.
    enforce: "pre",
    resolveId(source, importer) {
      // Exactly a shared module: external, so it comes from the host. That is the good case.
      if (SHARED_MODULES.includes(source)) return null;
      if (!roots.some((root) => source.startsWith(`${root}/`))) return null;
      if (SAFE_SUBPATHS.some((safe) => safe.test(source))) return null;

      const from = importer ?? "the entry point";
      const fromDependency = /[/\\]node_modules[/\\]/.test(from);
      // A dependency's deep import that the root answers: taken from the host, like the root.
      if (fromDependency && ROOT_REEXPORTS.has(source)) return `${ROOT_REEXPORT_ID}${source}`;
      // Who wrote the import decides what can be done about it, so they are counted separately.
      const bucket = fromDependency ? dependencies : authored;
      bucket.set(source, (bucket.get(source) ?? new Set()).add(from));
      return null; // Let resolution proceed; buildEnd reports everything at once.
    },
    load(id) {
      return id.startsWith(ROOT_REEXPORT_ID) ? ROOT_REEXPORTS.get(id.slice(ROOT_REEXPORT_ID.length)) : null;
    },
    buildEnd() {
      const detail = (found: Map<string, Set<string>>) =>
        [...found]
          .map(([s, importers]) => `  ${s}\n${[...importers].map((i) => `    imported by ${i}`).join("\n")}`)
          .join("\n");

      // A dependency's internals are not the plugin author's to change - the only fixes are
      // dropping the dependency or shipping the second copy, and that is a judgement call. So
      // it is reported and left to the author. (@mui/icons-material reached @mui/material/SvgIcon
      // this way until ROOT_REEXPORTS answered it from the root; an entry there is the fix for
      // any other deep import the root re-exports.) The eventual
      // fix is a trailing-slash import-map entry mapping the whole "@mui/material/" prefix to
      // the host, which needs the host to serve MUI unbundled - see Specs/FrontendPlugins.md.
      if (dependencies.size > 0) {
        this.warn(
          `A dependency deep-imports a shared package, so a second copy of it is bundled here:\n` +
            `${detail(dependencies)}`,
        );
      }

      if (authored.size > 0) {
        this.error(
          `A shared package is being compiled into this plugin instead of taken from the host:\n` +
            `${detail(authored)}\n` +
            `Only the package ROOT is shared, so a deep import ships a second copy - a second ` +
            `MUI renders without the app's theme, a second React has no hooks. Import from the ` +
            `root instead: import { Button } from "@mui/material".`,
        );
      }
    },
    generateBundle(_options, bundle) {
      // Whatever survives as a bare import has to be resolvable by the host's import map, and the
      // import map has exactly SHARED_MODULES in it. `chunk.imports` lists both emitted chunks and
      // externals, so anything not itself in the bundle is an external this plugin is asking the
      // host for.
      const emitted = new Set(Object.keys(bundle));
      const unresolvable = new Set<string>();
      for (const chunk of Object.values(bundle)) {
        if (chunk.type !== "chunk") continue;
        for (const imported of [...chunk.imports, ...chunk.dynamicImports]) {
          if (!emitted.has(imported) && !SHARED_MODULES.includes(imported)) {
            unresolvable.add(imported);
          }
        }
      }
      if (unresolvable.size > 0) {
        this.error(
          `This plugin emits bare imports the host cannot resolve:\n  ` +
            `${[...unresolvable].join("\n  ")}\n` +
            `The host's import map covers SHARED_MODULES and nothing else, so the browser would ` +
            `fail to resolve these and the plugin would not load at all. Either bundle them ` +
            `(remove them from \`external\`) or add them to the shared set on BOTH sides.`,
        );
      }
    },
  };
}
