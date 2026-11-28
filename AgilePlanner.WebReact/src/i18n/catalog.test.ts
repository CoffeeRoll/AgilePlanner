import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { enUS } from "./locales/en-US";

/**
 * The en-US catalog carries no key the source never uses (Specs/Internationalization.md 8.1).
 *
 * The other direction, a key used but missing, is a type error through i18next.d.ts, so the build
 * fails before a test would. This half matters because every unused key is a string a translator
 * will be paid to translate.
 */

/** Every string in a catalog with its dotted key: ["settings.language.title", "Language"]. */
function catalogEntries(node: unknown, prefix = ""): [string, string][] {
  if (typeof node === "string") return [[prefix, node]];
  return Object.entries(node as Record<string, unknown>).flatMap(([key, value]) =>
    catalogEntries(value, prefix ? `${prefix}.${key}` : key),
  );
}

/** "settings.language.title" for every string in a catalog. */
const catalogKeys = (node: unknown) => catalogEntries(node).map(([key]) => key);

/**
 * The key the source writes. A plural is stored as `tasks_one` and `tasks_other`, but called as
 * `t("tasks", { count })`, and i18next picks the form.
 */
export const sourceKey = (key: string) => key.replace(/_(?:ordinal_)?(?:zero|one|two|few|many|other)$/, "");

const SRC = join(import.meta.dirname, "..");
const CATALOG = join(import.meta.dirname, "locales", "en-US");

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
    // written down literally. Except the keys looked up by a name the server sends, which no source
    // names: errors.* by a response's code, which the server's ApiErrorTests checks against its
    // codes, the search builder's labels for the fields, operators, keywords and values the
    // server lists, which its SearchFieldRegistryTests checks against its registry, and the names of
    // the seeded card types and levels, sent as each one's nameKey and a level's pluralNameKey,
    // which its SeedNameKeyTests checks against the seed.
    const serverNamed = [
      "errors.", "search.fields.", "search.operators.", "search.keywords.", "search.values.",
      "cards.types.", "cards.levels.", "cards.levelPlurals.",
    ];
    const unused = keys.filter((key) => {
      if (serverNamed.some((prefix) => key.startsWith(prefix))) return false;
      const k = sourceKey(key);
      return ![`"${k}"`, `'${k}'`, `\`${k}\``].some((q) => source.includes(q));
    });

    expect(unused, `Keys in the en-US catalog that no source file uses:\n${unused.join("\n")}`).toEqual([]);
  });

  /**
   * English needs both forms. With only one of them, i18next finds nothing for the count the other
   * covers and shows the raw key: "epics.items" for exactly one item. Most plurals are only shown
   * by components no test renders, so this is the test that sees them.
   */
  it("gives every plural both English forms", () => {
    const keys = new Set(catalogKeys(enUS));
    const plurals = new Set(
      [...keys].filter((k) => /_(?:zero|one|two|few|many|other)$/.test(k) && !k.includes("_ordinal_")).map(sourceKey),
    );
    const incomplete = [...plurals].filter((k) => !keys.has(`${k}_one`) || !keys.has(`${k}_other`));
    expect(plurals.size).toBeGreaterThan(0);
    expect(incomplete, `Plurals missing their _one or _other form:\n${incomplete.join("\n")}`).toEqual([]);
  });

  /**
   * <Trans> parses tags the way HTML does, and in HTML a void element such as <link> or <img> holds
   * nothing. It closes on the spot, so the words meant to go inside land after it, outside the link.
   * A tag that wraps words needs another name; a self-closing <br/> is fine.
   */
  it("wraps no words in a tag that HTML keeps empty", () => {
    const voidTag = /<(?:area|base|br|col|embed|hr|img|input|link|meta|param|source|track|wbr)>/;
    const wrapping = catalogEntries(enUS)
      .filter(([, text]) => voidTag.test(text))
      .map(([key]) => key);
    expect(wrapping, `These wrap words in a void element's tag; rename the tag:\n${wrapping.join("\n")}`).toEqual([]);
  });

  /** A feature file that is not in index.ts is never loaded, and its strings never shown. */
  it("loads every feature file", () => {
    const files = readdirSync(CATALOG)
      .filter((f) => f.endsWith(".json"))
      .map((f) => f.replace(/\.json$/, ""))
      .sort();
    expect(Object.keys(enUS).sort()).toEqual(files);
  });

  it("names nested keys with dots", () => {
    expect(catalogKeys({ a: { b: "x", c: { d: "y" } } })).toEqual(["a.b", "a.c.d"]);
  });

  it("reads a plural as the key the source calls", () => {
    expect(sourceKey("sprints.count_one")).toBe("sprints.count");
    expect(sourceKey("sprints.count_other")).toBe("sprints.count");
    expect(sourceKey("place_ordinal_two")).toBe("place");
    // Not a plural: the suffix has to be one of the plural categories.
    expect(sourceKey("settings.save_button")).toBe("settings.save_button");
  });
});
