import js from "@eslint/js";
import globals from "globals";
import reactHooks from "eslint-plugin-react-hooks";
import reactRefresh from "eslint-plugin-react-refresh";
import tseslint from "typescript-eslint";

/**
 * Lint rules for the web client.
 *
 * A note on what is NOT here: the plugin boundary - "a plugin may import the SDK and its own
 * folder, nothing else" - lives in `src/plugin-sdk/plugin-boundary.test.ts` instead. It wants to
 * know whether an import RESOLVES outside the plugin's directory, which is a path question, and
 * the rule that answers it (`import/no-restricted-paths`) comes from eslint-plugin-import, which
 * supports ESLint 9 at most. Expressing it here with the built-in `no-restricted-imports` would
 * mean matching specifier text, and `../x` means "still inside my plugin" from a nested file and
 * "core" from a top-level one - the same string, two answers. So it stays a test, where it can
 * compare real paths, and it runs in the same `npm test` everything else does.
 */
export default tseslint.config(
  { ignores: ["dist", "dev-dist", "coverage", "node_modules"] },
  js.configs.recommended,
  ...tseslint.configs.recommended,
  {
    files: ["**/*.{ts,tsx}"],
    languageOptions: {
      ecmaVersion: 2021,
      globals: globals.browser,
    },
    plugins: { "react-hooks": reactHooks, "react-refresh": reactRefresh },
    rules: {
      ...reactHooks.configs.recommended.rules,

      // The codebase leans on inference and deliberately unused destructured rest siblings;
      // match the tsconfig's own noUnusedLocals rather than duplicating a stricter opinion.
      "@typescript-eslint/no-unused-vars": [
        "error",
        { argsIgnorePattern: "^_", varsIgnorePattern: "^_", ignoreRestSiblings: true },
      ],

      // ---- Warnings, not errors, and deliberately so -----------------------------------
      // These are the React-Compiler-era rules, and the codebase predates them: 32 effects
      // that setState synchronously, plus a handful of ref and memoization findings. Every
      // one is a real observation and several are worth acting on - an effect that setStates
      // on mount is a cascading render, and TimelinePage and ProjectDetailPage both do it to
      // hydrate from localStorage.
      //
      // They are warnings because turning them into errors on the commit that introduces the
      // linter means either a large unrelated refactor bundled into a plugin change, or a
      // `lint` script that fails from the day it is added and is therefore ignored. Neither
      // teaches anyone anything. Warnings keep them visible and stop new ones being written
      // blind. Promote each to error as its backlog is cleared.
      "react-hooks/set-state-in-effect": "warn",
      "react-hooks/refs": "warn",
      "react-hooks/purity": "warn",
      "react-hooks/preserve-manual-memoization": "warn",
      // Fast-refresh correctness: a module exporting both components and non-components
      // loses HMR state. One existing file already carries a disable for it.
      "react-refresh/only-export-components": ["warn", { allowConstantExport: true }],
    },
  },
  {
    // Node context, not browser.
    files: ["vite.config.ts", "scripts/**/*.{ts,js,mjs}", "**/*.test.{ts,tsx}"],
    languageOptions: { globals: { ...globals.node, ...globals.browser } },
  },
  {
    // Rendered by the container entrypoint at startup (docker/40-render-config.sh) and served
    // as-is, so it is a browser script that never goes through the bundler.
    files: ["public/*.js"],
    languageOptions: { globals: globals.browser },
  },
);
