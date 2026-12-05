import type { FrontendPluginFactory } from "@agileplanner/plugin-sdk";

/**
 * The plugins in a sibling AgilePlanner.Plugins checkout, as Vite sees them: the one place core
 * reaches outside its own repository. Development only. `loadFromWorkspace` in plugin-loader.ts
 * imports this module dynamically, and nothing imports it any other way.
 *
 * It is a module of its own because of what the first glob compiles to. An eager glob is a list of
 * static imports, and a plugin's entry does work at its top level (a call to `injectEndpoints`, for
 * one), so dead-code elimination cannot drop those imports even where nothing reads them. Written
 * inside plugin-loader.ts, the glob put every checked-out plugin into the production entry chunk,
 * although the function holding it was never called there.
 *
 * Behind the dynamic import, a production build replaces `import.meta.env.DEV` with `false`, drops
 * the branch that calls `loadFromWorkspace`, and the import goes with it: nothing from this module is
 * emitted, whether the sibling checkout is present or not. A static import of this module, from any
 * file, brings every plugin back into the build.
 */

/** Each plugin's frontend entry, `<directory>/web/src/index.tsx`, compiled with hot reload. */
export const entries = import.meta.glob<{ default: FrontendPluginFactory }>(
  "../../../AgilePlanner.Plugins/*/web/src/index.tsx",
  { eager: true },
);

/**
 * The paths of the plugins' project files. A plugin's package id is its project file's name
 * (AgilePlanner.Plugins.Gitea.csproj). Only the names are read: the projects are never imported.
 */
export const projectFiles = Object.keys(import.meta.glob("../../../AgilePlanner.Plugins/*/*.csproj", { query: "?raw" }));

/** Each plugin's translations, `<directory>/locales/<locale>.json`, each loaded when asked for. */
export const localeFiles = import.meta.glob<unknown>("../../../AgilePlanner.Plugins/*/locales/*.json", {
  import: "default",
});
