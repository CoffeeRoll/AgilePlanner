import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { fileURLToPath } from "node:url";
import { describe, expect, it } from "vitest";
import { enUS } from "./i18n/locales/en-US";

/**
 * The UI is written in en-US (Specs/CodeStandards.md 4.4, Specs/Internationalization.md).
 *
 * This exists because the rule cannot be enforced by reading. Four British spellings reached the
 * product through a review that was looking at the code, and the one in the ticket was a form
 * label - the single most visible kind of string there is.
 *
 * Scoped to text a USER sees: string literals and JSX text. Deliberately not comments, not
 * identifiers and not log messages, which is both what was asked for and what keeps this from
 * becoming the kind of check people disable. `let cancelled = false` is a fine variable name; a
 * button reading "Cancelled" is not.
 *
 * And the en-US catalog, which is where that text goes as it moves behind `t`
 * (Specs/Internationalization.md 8). A guard that read only source files would check less with
 * every string translated, and nothing at all by the end.
 */

/** British form -> the en-US spelling to use instead. */
const FORMS: Record<string, string> = {
  colour: "color",
  colours: "colors",
  coloured: "colored",
  behaviour: "behavior",
  behaviours: "behaviors",
  licence: "license",
  organisation: "organization",
  organisations: "organizations",
  catalogue: "catalog",
  catalogues: "catalogs",
  centre: "center",
  centred: "centered",
  favourite: "favorite",
  favourites: "favorites",
  customise: "customize",
  customised: "customized",
  initialise: "initialize",
  synchronise: "synchronize",
  authorise: "authorize",
  recognise: "recognize",
  prioritise: "prioritize",
  summarise: "summarize",
  analyse: "analyze",
  cancelled: "canceled",
  labelled: "labeled",
  dialogue: "dialog",
  acknowledgement: "acknowledgment",
  whilst: "while",
  grey: "gray",
};

const WORDS = new RegExp(`\\b(${Object.keys(FORMS).join("|")})\\b`, "gi");

const SRC = fileURLToPath(new URL(".", import.meta.url));

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.test\.tsx?$/.test(entry) ? [full] : [];
  });
}

/**
 * The quoted strings and JSX text on a line, with everything else dropped.
 *
 * A line-at-a-time approximation rather than a parser, and the trade is deliberate: it cannot see
 * a template literal spanning lines, and it does not need to. What it must get right is excluding
 * identifiers, because `cancelled` as a cleanup flag is idiomatic React and flagging it would make
 * this test an obstacle rather than a guard.
 */
export function userVisibleText(line: string): string {
  // Trailing comments first, or the prose rule below swallows them: `"#757575", // grey` is a
  // colour table with a note, not a sentence a user reads. Not `://`, so URLs survive.
  const trimmed = line.replace(/(^|[^:])\/\/.*$/, "$1").trim();
  // Comment lines carry no user-visible text, and the ASCII sweep already established that
  // sweeping comments is its own exercise with its own noise.
  if (trimmed.startsWith("//") || trimmed.startsWith("*") || trimmed.startsWith("/*")) return "";
  // Log and diagnostic calls are explicitly out of scope.
  if (/\bconsole\.\w+\(/.test(line)) return "";

  const parts: string[] = [];
  // Quoted strings, in all three quote styles.
  for (const match of line.matchAll(/"([^"]*)"|'([^']*)'|`([^`]*)`/g)) {
    parts.push(match[1] ?? match[2] ?? match[3] ?? "");
  }
  // JSX text: what sits between a tag close and the next tag open, e.g. `<Typography>Colour</p>`.
  for (const match of line.matchAll(/>([^<>{}]+)</g)) {
    parts.push(match[1]);
  }
  // JSX prose on a line of its own, which is how most copy longer than a label is written and
  // which the two rules above both miss. Recognised by the ABSENCE of code: no assignment, call,
  // brace, bracket or tag anywhere on the line. `let cancelled = false;` is excluded by the `=`
  // and the `;`; a sentence of prose has neither.
  if (/\s/.test(trimmed) && !/[=;(){}<>[\]`]/.test(trimmed)) {
    parts.push(trimmed);
  }
  return parts.join(" ");
}

/** Every string in a catalog, with the dotted key that names it. */
function catalogEntries(node: unknown, prefix = ""): [string, string][] {
  if (typeof node === "string") return [[prefix, node]];
  return Object.entries(node as Record<string, unknown>).flatMap(([key, value]) =>
    catalogEntries(value, prefix ? `${prefix}.${key}` : key),
  );
}

describe("UI text is en-US", () => {
  it("uses no British spellings in strings or JSX text", () => {
    const offences: string[] = [];

    for (const file of sourceFiles(SRC)) {
      const lines = readFileSync(file, "utf8").split(/\r?\n/);
      lines.forEach((line, i) => {
        const text = userVisibleText(line);
        for (const match of text.matchAll(WORDS)) {
          const found = match[0];
          const want = FORMS[found.toLowerCase()];
          offences.push(
            `${file.slice(SRC.length).replace(/\\/g, "/")}:${i + 1}  "${found}" -> "${want}"`,
          );
        }
      });
    }

    expect(offences, `British spellings in user-visible text:\n${offences.join("\n")}`).toEqual([]);
  });

  it("uses no British spellings in the en-US catalog", () => {
    const entries = catalogEntries(enUS);
    expect(entries.length).toBeGreaterThan(0);

    const offences = entries.flatMap(([key, text]) =>
      [...text.matchAll(WORDS)].map(
        // The first part of a key names its feature file: settings.profile.title is in settings.json.
        (match) =>
          `i18n/locales/en-US/${key.split(".")[0]}.json  ${key}  "${match[0]}" -> "${FORMS[match[0].toLowerCase()]}"`,
      ),
    );

    expect(offences, `British spellings in the en-US catalog:\n${offences.join("\n")}`).toEqual([]);
  });

  it("reads every string in a nested catalog", () => {
    expect(catalogEntries({ banner: { label: "Colour", error: { hex: "Not a colour" } } })).toEqual([
      ["banner.label", "Colour"],
      ["banner.error.hex", "Not a colour"],
    ]);
  });

  /** The scoping above is the whole design, so it is pinned rather than left to inspection. */
  it("ignores identifiers, comments and logs", () => {
    expect(userVisibleText("  let cancelled = false;")).toBe("");
    expect(userVisibleText('  "#757575", // grey')).not.toContain("grey");
    expect(userVisibleText('  const docs = "https://example.test/colour";')).toContain("colour");
    expect(userVisibleText("  // names the offending colour")).toBe("");
    expect(userVisibleText("   * the error colour, deliberately")).toBe("");
    expect(userVisibleText('  console.warn("bad colour");')).toBe("");
  });

  it("sees labels, prose and template strings", () => {
    expect(userVisibleText('<TextField label="Colour" />')).toContain("Colour");
    expect(userVisibleText("<Typography>mix colours and links</Typography>")).toContain("colours");
    expect(userVisibleText("  const msg = `a colour like ${hex}`;")).toContain("colour");
  });

  /**
   * Bare JSX prose, which the first version of this test missed and then pinned the miss as
   * expected. It is how every sentence of copy longer than a label is written, so missing it
   * would have left the guard checking labels only.
   */
  it("sees prose written on its own line", () => {
    expect(userVisibleText("          one notice can mix colours and links. Colours are hex")).toContain("colours");
    expect(userVisibleText("  let cancelled = false;")).toBe("");
    expect(userVisibleText("      const centre = bounds.width / 2;")).toBe("");
  });
});
