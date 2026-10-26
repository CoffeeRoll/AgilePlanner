import { readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import { describe, expect, it } from "vitest";
import { cardColor, readableText } from "./cardColors";

describe("a card's color", () => {
  it("is its own when it has one", () => {
    expect(cardColor({ color: "#C62828", typeColor: "#7E57C2" })).toBe("#C62828");
  });

  /** An empty color counts as none, whether it arrives as null, "" or not at all. */
  it("is its type's when it has none", () => {
    expect(cardColor({ color: null, typeColor: "#7E57C2" })).toBe("#7E57C2");
    expect(cardColor({ color: "", typeColor: "#7E57C2" })).toBe("#7E57C2");
    expect(cardColor({ typeColor: "#7E57C2" })).toBe("#7E57C2");
  });
});

describe("text over a color", () => {
  it("is white over a dark color and dark over a light one", () => {
    expect(readableText("#5E35B1")).toBe("#fff");
    expect(readableText("#FFEB3B")).toBe("rgba(0,0,0,0.87)");
  });

  it("is white when the color is not a hex value", () => {
    expect(readableText("")).toBe("#fff");
    expect(readableText("purple")).toBe("#fff");
  });
});

/**
 * No page picks a color of its own for a card.
 *
 * The server sends each card its type's color, and every page shows that when the card has none.
 * A page with a default of its own drifts from the rest, until the same epic is one color on the
 * planning page and another on the timeline. These catch such a default.
 */
const SRC = import.meta.dirname;

/** Comments removed and line numbers kept, so prose may quote a default. */
const stripComments = (src: string) =>
  src.replace(/\/\*[\s\S]*?\*\//g, (block) => block.replace(/[^\n]/g, "")).replace(/\/\/[^\n]*/g, "");

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    return /\.tsx?$/.test(entry) && !/\.(test|d)\.tsx?$/.test(entry) ? [full] : [];
  });
}

const RULES: { why: string; pattern: RegExp }[] = [
  {
    // `color ?? "#7E57C2"`, `m.color ?? MILESTONE_COLOR`, `item.color ?? (isEpic ? ... : ...)`.
    // Falling back to another color the server sent (`card.color || card.typeColor`) is the
    // rule itself; falling back to nothing ("", null, undefined) leaves the choice to the caller.
    why: "a missing color falls back to a default of the page's own",
    pattern: /\b\w*[cC]olor\s*(?:\?\?|\|\|)(?!\s*(?:""|''|null\b|undefined\b|[\w?.!]*[cC]olor\b))/,
  },
  {
    // `c.epicColor ? undefined : "primary"`.
    why: "a missing color is swapped for a theme color",
    pattern: /\b\w*[cC]olor\s*\?\s*[^:?]*:\s*["'][^"']+["']/,
  },
  {
    // `item.type === CardType.Epic ? "#7E57C2" : ...`.
    why: "a type is given a color by hand",
    pattern: /CardType\.\w+\s*\?\s*["']#/,
  },
  {
    // `borderLeft: epic.color ? `4px solid ${epic.color}` : undefined`. A card with no color of
    // its own then loses the element, where it should show its type's color.
    why: "a card's own color decides whether something is drawn",
    pattern: /\b\w+\.\w*[cC]olor\s*(?:\?(?![?.])|&&)/,
  },
];

describe("the app's card colors", () => {
  const files = sourceFiles(SRC);

  it("come from the server, with no page defaulting one of its own", () => {
    // A scan that reads nothing passes; this says it read the pages.
    expect(files.length).toBeGreaterThan(100);

    const found = files.flatMap((file) =>
      stripComments(readFileSync(file, "utf8"))
        .split(/\r?\n/)
        .flatMap((line, i) =>
          RULES.filter((r) => r.pattern.test(line)).map(
            (r) => `${file.slice(SRC.length + 1)}:${i + 1}  ${r.why}: ${line.trim()}`,
          ),
        ),
    );
    expect(found, `Use cardColor(card) from cardColors.ts:\n${found.join("\n")}`).toEqual([]);
  });

  /** The rules themselves, against an example of each kind of default, so a loosened pattern shows up here. */
  it("catch each kind of default", () => {
    const defaults = [
      'item.color ?? (item.type === CardType.ProgramEpic ? "#5E35B1" : "#1b6ec2");',
      "bgcolor: m.closed ? DONE_COLOR : m.color ?? MILESTONE_COLOR,",
      'value={color || "#7E57C2"}',
      '? { bgcolor: currentType?.color ?? "#757575", color: "#fff" }',
      '<FlagIcon fontSize="small" sx={{ color: m.color ?? "text.secondary" }} />',
      'color={c.epicColor ? undefined : "primary"}',
      'barColor = item.type === CardType.Epic ? "#7E57C2" : base;',
      "borderLeft: epic.color ? `4px solid ${epic.color}` : undefined,",
      "{c.epicColor && <Chip label={c.epicTitle} />}",
    ];
    expect(defaults.filter((line) => !RULES.some((r) => r.pattern.test(line)))).toEqual([]);

    const fine = [
      "card.color || card.typeColor;",
      "value={color || typeColor}",
      'const typeColor = currentType?.color ?? active?.typeColor ?? "";',
      'setColor(active.color ?? "");',
      "color: card!.color ?? null,",
      "borderColor: c.epicColor ?? undefined,",
      "bgcolor: m.closed ? DONE_COLOR : cardColor(m),",
      "const colorable = isColorable(type);",
      "borderLeft: `4px solid ${cardColor(epic)}`,",
      "const isCustom = !!color && !EPIC_COLORS.includes(color);",
      'value={segment.color ?? ""}',
      "const tint = card?.color?.toLowerCase();",
    ];
    expect(fine.filter((line) => RULES.some((r) => r.pattern.test(line)))).toEqual([]);
  });
});
