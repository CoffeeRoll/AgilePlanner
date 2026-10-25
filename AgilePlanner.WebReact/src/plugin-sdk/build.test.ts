import { describe, expect, it, vi } from "vitest";
import { enforceSharedModuleBoundary } from "./build";

/**
 * The shared-module boundary every plugin build runs (build.ts). Its hooks are called directly:
 * what matters is what each import resolves to and what the build is told, not a whole build.
 */
type Hook = (this: unknown, ...args: unknown[]) => unknown;

function hooks() {
  const plugin = enforceSharedModuleBoundary();
  const call = (hook: unknown, context: unknown, ...args: unknown[]) =>
    (typeof hook === "function" ? (hook as Hook) : (hook as { handler: Hook }).handler).call(context, ...args);
  const context = { warn: vi.fn(), error: vi.fn() };
  return {
    resolve: (source: string, importer?: string) => call(plugin.resolveId, context, source, importer, {}),
    load: (id: string) => call(plugin.load, context, id),
    end: () => call(plugin.buildEnd, context),
    context,
  };
}

/** Where @mui/icons-material builds every icon. */
const ICONS = "C:/plugins/node_modules/@mui/icons-material/utils/createSvgIcon.mjs";

describe("the shared-module boundary", () => {
  /**
   * The icons' one deep import compiled a second SvgIcon, and its styling engine, into every plugin
   * with an icon: 77 kB of an 84 kB bundle. MUI's root re-exports it, and the root is shared.
   */
  it("answers a dependency's SvgIcon import from the shared root", () => {
    const boundary = hooks();

    const id = boundary.resolve("@mui/material/SvgIcon", ICONS) as string;
    const code = boundary.load(id) as string;
    boundary.end();

    expect(code).toContain('from "@mui/material";');
    expect(code).toMatch(/\bcreateSvgIcon\b/);
    expect(code).toMatch(/\bSvgIcon as default\b/);
    // Answered, so not reported as a second copy.
    expect(boundary.context.warn).not.toHaveBeenCalled();
  });

  it("still reports a dependency's deep import the root does not answer", () => {
    const boundary = hooks();

    expect(boundary.resolve("@mui/material/Button", ICONS)).toBeNull();
    boundary.end();

    expect(boundary.context.warn).toHaveBeenCalledWith(expect.stringContaining("@mui/material/Button"));
  });

  /** A plugin's own code can import from the root, so it is told to rather than rewritten. */
  it("still fails a plugin's own deep import, SvgIcon included", () => {
    const boundary = hooks();

    expect(boundary.resolve("@mui/material/SvgIcon", "C:/plugins/gitea/web/src/index.tsx")).toBeNull();
    boundary.end();

    expect(boundary.context.error).toHaveBeenCalledWith(expect.stringContaining("@mui/material/SvgIcon"));
  });

  it("loads nothing it did not resolve", () => {
    expect(hooks().load("C:/plugins/gitea/web/src/index.tsx")).toBeNull();
  });
});
