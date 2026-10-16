import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import enUS from "./locales/en-US.json";

/**
 * The en-US catalog carries no key the source never uses (Specs/Internationalization.md 8.1).
 *
 * The other direction, a key used but missing, is a type error through i18next.d.ts, so the build
 * fails before a test would. This half matters because every unused key is a string a translator
 * will be paid to translate.
 */

/** "settings.language.title" for every string in a catalog. */
function catalogKeys(node: unknown, prefix = ""): string[] {
  if (typeof node === "string") return [prefix];
  return Object.entries(node as Record<string, unknown>).flatMap(([key, value]) =>
    catalogKeys(value, prefix ? `${prefix}.${key}` : key),
  );
}

const SRC = join(import.meta.dirname, "..");

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}

describe("the en-US catalog", () => {
  it("has no key the source never uses", () => {
    const files = sourceFiles(SRC);
    // A scan of nothing finds every key unused, which fails loudly; this says why.
    expect(files.length).toBeGreaterThan(50);
    const source = files.map((f) => readFileSync(f, "utf8")).join("\n");

    const keys = catalogKeys(enUS);
    expect(keys.length).toBeGreaterThan(0);

    // A key is used when it appears quoted. That covers t("..."), and any other way a key is
    // written down literally.
    const unused = keys.filter((key) => ![`"${key}"`, `'${key}'`, `\`${key}\``].some((q) => source.includes(q)));

    expect(unused, `Keys in en-US.json that no source file uses:\n${unused.join("\n")}`).toEqual([]);
  });

  it("names nested keys with dots", () => {
    expect(catalogKeys({ a: { b: "x", c: { d: "y" } } })).toEqual(["a.b", "a.c.d"]);
  });
});
