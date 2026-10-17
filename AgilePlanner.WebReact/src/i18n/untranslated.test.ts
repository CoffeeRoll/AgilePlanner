import { existsSync, readFileSync, readdirSync, statSync } from "node:fs";
import { join } from "node:path";
import ts from "typescript";
import { describe, expect, it } from "vitest";
import { enUS } from "./locales/en-US";

/**
 * Text a user reads goes through `t` (Specs/Internationalization.md 8.1).
 *
 * Every source file is held to that except the ones in WAITING, which are the phase 4 work still
 * to do. The list only shrinks. A file whose text has all moved fails here until it comes off, and
 * a NEW file is held to the rule from its first line, so the backlog cannot grow while it is being
 * worked through.
 *
 * Read with the TypeScript parser rather than a line at a time. The spelling guard can live with
 * an approximation, because a miss there costs one misspelling. A false alarm here costs more: a
 * file whose text has all moved would need excuses to pass, and excuses are how a guard gets
 * ignored.
 *
 * Text a user reads, as far as a parser can tell:
 *
 * - JSX text: `<Button>Save</Button>`.
 * - A string in an attribute or property that holds display text: `label="Name"`, `title: "Done"`.
 * - A string rendered directly: `{saving ? "Saving..." : "Save"}`.
 * - A sentence anywhere: `setError("Could not save.")`, which is how messages reach the screen.
 *
 * It cannot see everything; a word in an array of options, for one. The en-XA pseudo-locale is the
 * check for what it misses (pseudo.ts). A literal that has to stay is marked `i18n-exempt:` with a
 * reason, on its own line or the line above.
 */

/** Files whose text has not moved to the catalog yet. Phase 4 takes them off a feature at a time. */
const WAITING = new Set<string>([
  "cardSort.ts",
  "ciStatus.ts",
  "components/ArchivedCardDialog.tsx",
  "components/AssignEpicsDialog.tsx",
  "components/BannerSettings.tsx",
  "components/CardEditorDialog.tsx",
  "components/CardSubtasks.tsx",
  "components/CardTypesSettings.tsx",
  "components/CloneCardButton.tsx",
  "components/CompleteSprintDialog.tsx",
  "components/ConfirmCloseDialog.tsx",
  "components/EditSprintDialog.tsx",
  "components/LinkTypesSettings.tsx",
  "components/MeasureToggle.tsx",
  "components/PartnerAppsSettings.tsx",
  "components/PluginInstallSection.tsx",
  "components/PluginSettingsDialog.tsx",
  "components/PluginSettingsForm.tsx",
  "components/ProgramChildrenManager.tsx",
  "components/ReferencesPanel.tsx",
  "components/RequirementEditor.tsx",
  "components/StepSetsLibrary.tsx",
  "components/StepsGrid.tsx",
  "components/SystemHealthSettings.tsx",
  "components/TestPlanEditor.tsx",
  "components/TimelineItemDialog.tsx",
  "components/WorkItemBrowser.tsx",
  "components/planning/BacklogBucket.tsx",
  "components/planning/BucketShell.tsx",
  "components/planning/EpicBucket.tsx",
  "components/planning/RemoveFromEpicStrip.tsx",
  "components/planning/SprintBucket.tsx",
  "components/timeline/TimelineChart.tsx",
  "components/transfer/ExportBucketMenu.tsx",
  "components/transfer/ExportTasksDialog.tsx",
  "components/transfer/ImportTasksDialog.tsx",
  "format.ts",
  "images.ts",
  "pages/ArchivePage.tsx",
  "pages/CardDetailPage.tsx",
  "pages/EpicDetailPage.tsx",
  "pages/EpicsPage.tsx",
  "pages/PluginBrowsePage.tsx",
  "pages/ProgramDashboardPage.tsx",
  "pages/ProgramReportsPage.tsx",
  "pages/ProjectDetailPage.tsx",
  "pages/ProjectSettingsPage.tsx",
  "pages/ReportsPage.tsx",
  "pages/RequirementEditorPage.tsx",
  "pages/RequirementsPage.tsx",
  "pages/SearchPage.tsx",
  "pages/SprintDetailPage.tsx",
  "pages/SprintsPage.tsx",
  "pages/SystemSettingsPage.tsx",
  "pages/TestPlanEditorPage.tsx",
  "pages/TestPlanRunsPage.tsx",
  "pages/TestPlansPage.tsx",
  "pages/TestRunPage.tsx",
  "pages/TimelinePage.tsx",
  "pluginRows.ts",
  "requirementStatus.ts",
  "sprintBrowse.ts",
  "taskTransfer.ts",
  "testPlanStatus.ts",
  "testRunStatus.ts",
  "workItemBrowse.ts",
]);

/** Attribute and property names whose string value is shown to a user. */
const DISPLAY =
  /^(?:label|title|placeholder|alt|primary|secondary|tooltip|description|subheader|header|heading|subtitle|text|message|caption|note|hint|notice|warning|aria-label|aria-description)$|(?:Label|Text|Title|Message|Description|Placeholder|Note|Hint|Notice)$/;

/**
 * Functions whose return value is display text: projectTypeLabel(), daysLeftLabel(),
 * takenKeyNotice(). Narrower than DISPLAY, because "Text" in a function name as often means a
 * color: readableText() returns "#fff".
 */
const DISPLAY_FUNCTION = /(?:Label|Title|Message|Caption|Description|Notice)$/;

/** Properties whose strings are never prose, though they can look like it: "Roboto, Arial". */
const NEVER_DISPLAY = /^(?:fontFamily|className|href|src|d|viewBox|path|url|method|key|id|type|variant|role)$/;

const hasWords = (s: string) => /[A-Za-z]{2,}/.test(s.replace(/&\w+;/g, ""));

/** Two or more words, the first capitalized: "Could not save." Not "Saving..." or "Content-Type". */
const isSentence = (s: string) => /^[A-Z][a-z]*\b.*\s+\S*[A-Za-z]{2,}/.test(s.trim());

const EXEMPT = /i18n-exempt:/;

/**
 * Every key the catalog defines, as the source writes it (a plural's `_one` and `_other` dropped).
 * A key held as data, as in `{ title: "projects.types.scrum.title" }`, is translated where it is
 * rendered, so it is not text. Only REAL keys pass: a dotted string the catalog lacks still counts.
 */
const CATALOG_KEYS = new Set(
  (function keys(node: unknown, prefix: string): string[] {
    if (typeof node === "string") return [prefix.replace(/_(?:ordinal_)?(?:zero|one|two|few|many|other)$/, "")];
    return Object.entries(node as Record<string, unknown>).flatMap(([k, v]) => keys(v, prefix ? `${prefix}.${k}` : k));
  })(enUS, ""),
);

export interface Finding {
  line: number;
  text: string;
}

/** The text in a string or template, with each `${...}` reduced to a space. */
function literalText(node: ts.Node): string | null {
  if (ts.isStringLiteral(node) || ts.isNoSubstitutionTemplateLiteral(node)) return node.text;
  if (ts.isTemplateExpression(node)) return [node.head.text, ...node.templateSpans.map((s) => s.literal.text)].join(" ");
  return null;
}

/** The name of the attribute or property a value is written to, if it is one. */
function targetName(node: ts.Node): string | null {
  const parent = node.parent;
  if (ts.isPropertyAssignment(parent) && parent.initializer === node) return parent.name.getText();
  if (ts.isJsxAttribute(parent)) return parent.name.getText();
  if (ts.isJsxExpression(parent) && ts.isJsxAttribute(parent.parent)) return parent.parent.name.getText();
  return null;
}

/** The name a function goes by: its own, or that of the variable or property holding it. */
function functionName(node: ts.Node): string | null {
  let fn: ts.Node | undefined = node;
  while (fn && !ts.isFunctionLike(fn)) fn = fn.parent;
  if (!fn) return null;
  if ((ts.isFunctionDeclaration(fn) || ts.isMethodDeclaration(fn)) && fn.name) return fn.name.getText();
  const owner = fn.parent;
  return ts.isVariableDeclaration(owner) || ts.isPropertyAssignment(owner) ? owner.name.getText() : null;
}

/**
 * Whether a string ends up on screen as it is: as a JSX child, or as the value of a display
 * attribute or property. It is followed through what passes a value along unchanged:
 * parentheses, the branches of a condition, `name || "Untitled"`, `"a" + b`. Not through a call,
 * so `{t("settings.title")}` is a key and not text.
 */
function shownAsIs(node: ts.Node): boolean {
  let child: ts.Node = node;
  let current = node.parent;
  for (;;) {
    if (ts.isParenthesizedExpression(current)) {
      // Keep climbing.
    } else if (ts.isConditionalExpression(current)) {
      if (current.condition === child) return false;
    } else if (ts.isBinaryExpression(current)) {
      const op = current.operatorToken.kind;
      const passes =
        op === ts.SyntaxKind.AmpersandAmpersandToken ||
        op === ts.SyntaxKind.BarBarToken ||
        op === ts.SyntaxKind.QuestionQuestionToken ||
        op === ts.SyntaxKind.PlusToken;
      if (!passes || (op !== ts.SyntaxKind.PlusToken && current.left === child)) return false;
    } else if (ts.isJsxExpression(current)) {
      const owner = current.parent;
      if (ts.isJsxElement(owner) || ts.isJsxFragment(owner)) return true;
      return ts.isJsxAttribute(owner) && DISPLAY.test(owner.name.getText());
    } else if (ts.isJsxAttribute(current)) {
      return DISPLAY.test(current.name.getText());
    } else if (ts.isTemplateSpan(current) || ts.isTemplateExpression(current)) {
      // Interpolated into a template, which carries it on: `${type}${ro ? " - read-only" : ""}`.
    } else if (
      (ts.isPropertyAssignment(current) || ts.isVariableDeclaration(current)) &&
      current.initializer === child
    ) {
      // `title: "Done"`, and `const label = ...`. A property called `name` too, as in a board's
      // `{ name: "Unassigned" }` lane. Not a JSX attribute called name, which names a form field.
      const name = current.name.getText();
      return DISPLAY.test(name) || (ts.isPropertyAssignment(current) && name === "name");
    } else if ((ts.isBindingElement(current) || ts.isParameter(current)) && current.initializer === child) {
      // A default, as in `{ confirmLabel = "Delete" }`: shown whenever the caller passes nothing.
      return DISPLAY.test(current.name.getText());
    } else if (ts.isReturnStatement(current) || (ts.isArrowFunction(current) && current.body === child)) {
      // Returned by a function whose name says it makes display text: `return "Scrum"` in
      // projectTypeLabel(). One word, so the sentence rule would never see it.
      return DISPLAY_FUNCTION.test(functionName(current) ?? "");
    } else {
      return false;
    }
    child = current;
    current = current.parent;
  }
}

/** Every piece of literal text a user would read in a source file. */
export function findText(source: string, fileName: string): Finding[] {
  // TS for .ts files, not TSX for everything: in TSX, `<T>(items: T[]) =>` reads as a JSX tag and
  // the rest of the file as text.
  const kind = fileName.endsWith(".tsx") ? ts.ScriptKind.TSX : ts.ScriptKind.TS;
  const sf = ts.createSourceFile(fileName, source, ts.ScriptTarget.Latest, true, kind);
  const lines = source.split(/\r?\n/);
  const exempt = (line: number) => EXEMPT.test(lines[line] ?? "") || EXEMPT.test(lines[line - 1] ?? "");
  const found: Finding[] = [];

  const report = (node: ts.Node, text: string) => {
    const line = sf.getLineAndCharacterOfPosition(node.getStart(sf)).line;
    if (!exempt(line)) found.push({ line: line + 1, text: text.replace(/\s+/g, " ").trim() });
  };

  const visit = (node: ts.Node) => {
    // Logging is for whoever reads the console, not for the user.
    if (ts.isCallExpression(node) && /^console\./.test(node.expression.getText(sf))) return;

    if (ts.isJsxText(node)) {
      if (hasWords(node.text)) report(node, node.text);
      return;
    }

    const text = literalText(node);
    if (text !== null && hasWords(text)) {
      if (CATALOG_KEYS.has(text)) return;
      const name = targetName(node);
      if (name && NEVER_DISPLAY.test(name)) return;
      if (shownAsIs(node) || isSentence(text)) report(node, text);
      return;
    }

    ts.forEachChild(node, visit);
  };
  visit(sf);
  return found;
}

const SRC = join(import.meta.dirname, "..");

/**
 * Vite plugins that run in node while an app or plugin is BUILT. Their messages are for the
 * developer running the build, and never reach a browser.
 */
const BUILD_TIME = new Set(["plugin-sdk/build.ts", "plugin-sdk/host-build.ts"]);

const relative = (file: string) => file.slice(SRC.length + 1).replace(/\\/g, "/");

function sourceFiles(dir: string): string[] {
  return readdirSync(dir).flatMap((entry) => {
    const full = join(dir, entry);
    if (statSync(full).isDirectory()) return sourceFiles(full);
    const shipped = /\.tsx?$/.test(entry) && !/\.(test|d)\.tsx?$/.test(entry) && !BUILD_TIME.has(relative(full));
    return shipped ? [full] : [];
  });
}

describe("user-visible text is in the catalog", () => {
  const files = sourceFiles(SRC);
  const findings = new Map(files.map((f) => [relative(f), findText(readFileSync(f, "utf8"), f)]));

  it("leaves no literal text outside the files still waiting", () => {
    // A scan of nothing finds nothing, so prove it is looking.
    expect(files.length).toBeGreaterThan(50);

    const offences = [...findings]
      .filter(([file]) => !WAITING.has(file))
      .flatMap(([file, found]) => found.map((f) => `${file}:${f.line}  "${f.text}"`));

    expect(
      offences,
      "Text a user reads, written in the source instead of the catalog. Move it to " +
        "i18n/locales/en-US and call t(), or mark it i18n-exempt: with the reason it stays:\n" +
        offences.join("\n"),
    ).toEqual([]);
  });

  /** Keeps the list honest, so it always says how much of phase 4 is left. */
  it("lists only files that still have text to move", () => {
    const stale = [...WAITING].filter((file) => !existsSync(join(SRC, file)) || !findings.get(file)?.length);
    expect(stale, `Take these off WAITING; they have no literal text left:\n${stale.join("\n")}`).toEqual([]);
  });

  it("gives every exemption its reason", () => {
    const bare = files.flatMap((f) =>
      readFileSync(f, "utf8")
        .split(/\r?\n/)
        .flatMap((line, i) =>
          EXEMPT.test(line) && !/i18n-exempt:\s*\S+\s+\S+/.test(line) ? [`${relative(f)}:${i + 1}`] : [],
        ),
    );
    expect(bare, `i18n-exempt needs a reason after the colon:\n${bare.join("\n")}`).toEqual([]);
  });
});

/** What the guard sees and ignores is the whole design, so it is pinned. */
describe("findText", () => {
  const texts = (source: string) => findText(source, "x.tsx").map((f) => f.text);

  it("sees JSX text, display attributes and display properties", () => {
    expect(texts("<Button>Save changes</Button>")).toEqual(["Save changes"]);
    expect(texts('<TextField label="First name" />')).toEqual(["First name"]);
    expect(texts('<Dialog confirmLabel="Delete" />')).toEqual(["Delete"]);
    expect(texts('const s = { label: "Done" };')).toEqual(["Done"]);
  });

  /** One word in a branch is not a sentence, so only following the branch finds it. */
  it("sees a display attribute or property through a condition", () => {
    expect(texts('<Tooltip title={displayName || "Account"} />')).toEqual(["Account"]);
    expect(texts('<NavRow label={collapsed ? "Expand" : "Collapse"} />')).toEqual(["Expand", "Collapse"]);
    expect(texts('const row = { label: open ? "Hide" : "Show" };')).toEqual(["Hide", "Show"]);
    expect(texts('<div className={wide ? "wide panel" : "panel"} />')).toEqual([]);
  });

  it("lets a real catalog key through as data, and nothing that only looks like one", () => {
    expect(texts('const info = { title: "settings.profile.title" };')).toEqual([]);
    expect(texts('const info = { title: "settings.profile.nothing" };')).toEqual(["settings.profile.nothing"]);
  });

  it("sees text inside a template, and in a variable named for display", () => {
    expect(texts('<ListItemText secondary={`${type}${ro ? " - read-only" : ""}`} />')).toEqual(["- read-only"]);
    expect(texts("const label = fav ? `Unfavorite ${name}` : `Favorite ${name}`;")).toEqual(["Unfavorite", "Favorite"]);
    expect(texts('const url = `${base}/projects/${id}`;')).toEqual([]);
  });

  it("sees a name property, and not a form field's name", () => {
    expect(texts('const lane = { key: "general", name: "General" };')).toEqual(["General"]);
    expect(texts('<input name="email" />')).toEqual([]);
  });

  /** quickAdd.ts returned its explanations as `note`, starting with a value: invisible before. */
  it("sees a note, even one that starts with a value", () => {
    expect(texts("const r = { note: `${type.name}s live on the timeline.` };")).toEqual(["s live on the timeline."]);
  });

  it("sees what a label function returns", () => {
    const labels = 'function projectTypeLabel(t) { switch (t) { case 1: return "Scrum"; default: return "Kanban"; } }';
    expect(findText(labels, "x.ts").map((f) => f.text)).toEqual(["Scrum", "Kanban"]);
    expect(findText('const statusLabel = (s) => "Open";', "x.ts").map((f) => f.text)).toEqual(["Open"]);
    // Not a label function, and not a label function's callback either.
    expect(findText('function slug(s) { return "item"; }', "x.ts")).toEqual([]);
    expect(findText('function readableText(hex) { return "#fff"; }', "x.ts")).toEqual([]);
    expect(findText('function rowLabel(r) { return r.items.map((i) => { return "x-y"; }); }', "x.ts")).toEqual([]);
  });

  it("sees the default of a display prop", () => {
    expect(texts('function Dialog({ confirmLabel = "Delete" }: Props) {}')).toEqual(["Delete"]);
    expect(texts('function Row(title = "Untitled") {}')).toEqual(["Untitled"]);
    expect(texts('function Grid({ density = "compact" }: Props) {}')).toEqual([]);
  });

  it("sees strings rendered directly, through a condition", () => {
    expect(texts('<b>{saving ? "Saving..." : "Save"}</b>')).toEqual(["Saving...", "Save"]);
    expect(texts('<b>{name ?? "Unassigned"}</b>')).toEqual(["Unassigned"]);
    expect(texts("<b>{`Created ${when}`}</b>")).toEqual(["Created"]);
  });

  it("sees a sentence anywhere", () => {
    expect(texts('setError("Could not save.");')).toEqual(["Could not save."]);
    expect(texts('reject(new Error("Could not read file"));')).toEqual(["Could not read file"]);
  });

  it("ignores keys, code-shaped strings, logs and fonts", () => {
    expect(texts('<b>{t("settings.profile.title")}</b>')).toEqual([]);
    expect(texts('<Button variant="outlined" color="inherit">{t("a.b")}</Button>')).toEqual([]);
    expect(texts('const t = useState<string | null>(null) && useRef<Foo>(x);')).toEqual([]);
    expect(texts('canvas.toDataURL("image/jpeg", 0.85); headers.set("Content-Type", "x");')).toEqual([]);
    expect(texts('console.warn("Could not load the plugin");')).toEqual([]);
    expect(texts('const theme = { fontFamily: "Roboto, Helvetica, Arial, sans-serif" };')).toEqual([]);
    expect(texts("<b>{me?.username} - {me?.email}</b>")).toEqual([]);
    expect(texts('<b>{ready && "x"}</b>')).toEqual([]);
  });

  it("honors an exemption on the line or the line above", () => {
    expect(texts('const brand = "Agile Planner"; // i18n-exempt: the product name')).toEqual([]);
    expect(texts('// i18n-exempt: the product name\nconst brand = "Agile Planner";')).toEqual([]);
  });

  it("reads a .ts file as TypeScript, so a generic is not a tag", () => {
    expect(findText("const fill = <T>(target: T[], items: T[]) => { target.push(...items); };", "x.ts")).toEqual([]);
  });

  it("reports the line", () => {
    expect(findText('const a = 1;\nsetError("Could not save.");', "x.ts")).toEqual([{ line: 2, text: "Could not save." }]);
  });
});
