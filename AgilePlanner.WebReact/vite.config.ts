import { fileURLToPath } from "node:url";
// vitest/config rather than vite: same defineConfig, plus the types for the `test` block
// below. Importing from "vite" type-errors on it, which a `vitest run` will not tell you -
// only `tsc -b`, i.e. the production build, will.
import { defineConfig } from "vitest/config";
import react from "@vitejs/plugin-react";
import { VitePWA } from "vite-plugin-pwa";
import { SHARED_MODULES } from "./src/plugin-sdk/build";
import { precacheStaticShell, shareModulesWithPlugins } from "./src/plugin-sdk/host-build";

// Aspire injects PORT; fall back to 5173 for standalone `npm run dev`.
const port = process.env.PORT ? Number(process.env.PORT) : 5173;

// One idea, two plugins: the walk needs Rollup's import graph, the answer is needed by Workbox.
const shell = precacheStaticShell();

export default defineConfig({
  // Mirrors the tsconfig path. Vitest reads this config too, so tests resolve it as well.
  resolve: {
    alias: { "@agileplanner/plugin-sdk": fileURLToPath(new URL("./src/plugin-sdk/index.ts", import.meta.url)) },
    // One copy of each module the app shares with plugins, wherever the importer sits. `npm run
    // dev` compiles plugin sources from the sibling AgilePlanner.Plugins checkout (plugin-loader.ts),
    // and that repository has node_modules of its own, so without this a plugin's `react` is a
    // second React: "Invalid hook call", then a blank page once signed in. Production needs no
    // such rule, since plugins leave these modules external and get the app's through the import
    // map; this makes development resolve the same list the same way. Vite matches by package
    // name, so `react` also covers `react/jsx-runtime`, and `@mui/material` its subpaths, which
    // is how the plugins' own @mui/icons-material ends up on the app's MUI and React.
    dedupe: SHARED_MODULES,
  },
  plugins: [
    react(),
    shareModulesWithPlugins(),
    shell.plugin,
    VitePWA({
      // "prompt", not "autoUpdate": an auto-reload would discard whatever the user has
      // half-typed in a card editor. AppLayout surfaces a "Reload" toast instead.
      registerType: "prompt",
      manifest: {
        name: "AgilePlanner",
        short_name: "AgilePlanner",
        description: "Project planning: boards, sprints, epics, timelines, and reports.",
        start_url: "/",
        scope: "/",
        display: "standalone",
        orientation: "any",
        // Matches theme.ts palette.primary.main and the light background.
        theme_color: "#1b6ec2",
        background_color: "#f4f6f8",
        icons: [
          { src: "/pwa-192x192.png", sizes: "192x192", type: "image/png" },
          { src: "/pwa-512x512.png", sizes: "512x512", type: "image/png" },
          { src: "/pwa-maskable-512x512.png", sizes: "512x512", type: "image/png", purpose: "maskable" },
        ],
      },
      workbox: {
        // Precache the shell only - the entry bundle, styles, icons, and the woff2 faces.
        // The 100+ lazy route chunks (mermaid, cytoscape, katex... ~4.7 MB) are deliberately
        // left out so a first install stays near 1 MB instead of pulling the whole app;
        // runtimeCaching below picks each one up the first time its page is opened.
        // shared/*.js is part of the shell, not an extra: React itself now lives there, because
        // the same files plugins import through the import map are the ones the app runs on.
        // Their names are unhashed, which Workbox handles by putting a revision in the precache
        // manifest - the reason they can be precached at all.
        globPatterns: ["index.html", "assets/index-*.js", "assets/*.css", "assets/*.woff2", "*.png", "shared/*.js"],
        // The globs above cannot name the rest of the shell - Rollup splits it into
        // content-hashed chunks with arbitrary names - so this adds whatever the entry
        // statically imports. shared/*.js is globbed as well as walked, because plugins need
        // those files even when the app itself does not import them.
        manifestTransforms: [shell.manifestTransform],
        // config.js is rewritten by the container at startup (docker/40-render-config.sh).
        // Precaching it would pin the Keycloak URL from build time and break sign-in.
        globIgnores: ["**/config.js"],
        navigateFallback: "/index.html",
        // Paths on this origin that are NOT the SPA. Without them the navigation fallback
        // answers every same-origin navigation out of the cache, so the request never reaches
        // the server and the address bar changes while the app stays on screen.
        //
        //  /api  - nginx proxies it to the API; the SW would answer with the SPA shell
        //          instead of letting it 404/401 honestly.
        //  /auth - the deployment puts Keycloak here (the bundle's Caddyfile), so this swallowed
        //          the admin console AND the whole sign-in redirect. Invisible in
        //          development, where Keycloak is a separate origin, and invisible over a
        //          self-signed certificate, which is not a secure context so no service
        //          worker registers at all - it only appears on a real deployment with a
        //          real certificate. Matches the bare path too, which is what people type.
        navigateFallbackDenylist: [/^\/api\//, /^\/auth(\/|$)/],
        cleanupOutdatedCaches: true,
        runtimeCaching: [
          {
            // Plugin bundles. They sit under /api/ because a plugin is one install unit and the
            // API serves it from the plugin's own directory - but they are code, not data:
            // content-hashed, identical for every user, and needed before the app can render.
            // Must come BEFORE the /api/ rule below, which Workbox would otherwise match first
            // and make every plugin an online-only feature.
            urlPattern: ({ url }) => /^\/api\/v1\/plugins\/[^/]+\/web\//.test(url.pathname),
            handler: "CacheFirst",
            options: {
              cacheName: "plugin-bundles",
              expiration: { maxEntries: 200, maxAgeSeconds: 60 * 60 * 24 * 30 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
          {
            // Never cache the API: responses are per-user and authenticated, so a cached
            // entry could outlive a sign-out or surface one user's data to the next.
            urlPattern: ({ url }) => url.pathname.startsWith("/api/"),
            handler: "NetworkOnly",
          },
          {
            // Runtime config, re-rendered per container start - always from the network.
            urlPattern: ({ url }) => url.pathname === "/config.js",
            handler: "NetworkOnly",
          },
          {
            // Lazy route chunks. Filenames are content-hashed, so a cache hit can never be
            // stale - a changed chunk is a different URL. Matched by path rather than
            // request.destination, which varies between module imports and plain fetches
            // (destination-based matching silently missed these).
            urlPattern: ({ url }) => url.pathname.startsWith("/assets/") && url.pathname.endsWith(".js"),
            handler: "CacheFirst",
            options: {
              cacheName: "app-chunks",
              expiration: { maxEntries: 200, maxAgeSeconds: 60 * 60 * 24 * 30 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
          {
            // KaTeX ships ttf/woff alongside woff2; only woff2 is precached, so catch the
            // legacy formats here for the rare browser that asks for them.
            urlPattern: ({ url }) => /\.(?:woff2?|ttf|otf|eot)$/i.test(url.pathname),
            handler: "CacheFirst",
            options: {
              cacheName: "app-fonts",
              expiration: { maxEntries: 60, maxAgeSeconds: 60 * 60 * 24 * 365 },
              cacheableResponse: { statuses: [0, 200] },
            },
          },
        ],
      },
      // Leave `npm run dev` free of a service worker - stale caches during development
      // cause more confusion than the parity is worth.
      devOptions: { enabled: false },
    }),
  ],
  test: {
    // Core's own tests only. Plugin tests live with their plugins, in the plugins repository.
    include: ["src/**/*.{test,spec}.{ts,tsx}"],
  },
  server: {
    port,
    strictPort: false,
    fs: {
      // Plugin sources live in a sibling REPOSITORY, which the dev-only globs in
      // workspace-plugins.ts compile when it is checked out. The dev server refuses to serve files
      // from outside its root unless told, and the failure looks like a module that will not load.
      allow: ["../.."],
    },
  },
});
